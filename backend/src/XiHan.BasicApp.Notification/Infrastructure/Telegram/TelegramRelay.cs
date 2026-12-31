// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.Framework.Caching.Abstractions.Stores;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 群与群之间的消息中转（单例）
/// </summary>
/// <remarks>
/// 按 <see cref="SysTelegramRelayRule"/> 把来源群里指定的人或机器人说的话转到目标群，等那边指定的人或机器人回复，再引用原消息带回来；对方改了已经带回的回复，来源群里跟着改
/// 问与答靠引用对应：对方引用了转过去的哪一条，就回到哪个提问；同时转好几条也不会串
/// 防循环：本平台自己的机器人说的话一律不转；别的机器人引用我们说的话不算新的提问；一条规则一分钟最多转 <see cref="TelegramRelayRecords.MaxAsksPerMinute"/> 条；成环的规则保存时就拦下
/// </remarks>
/// <param name="rules">启用的规则</param>
/// <param name="records">中转记录</param>
/// <param name="runtime">运行中的机器人</param>
/// <param name="notifier">出站</param>
/// <param name="languages">会话语言</param>
/// <param name="scopes">作用域工厂（渲染提示用的模板）</param>
/// <param name="store">共享缓存的存储（去重）</param>
/// <param name="telegram">Telegram 选项</param>
/// <param name="options">通知选项（多久看一次有没有没等到的）</param>
/// <param name="clock">时钟</param>
/// <param name="logger">日志</param>
public sealed partial class TelegramRelay(TelegramRelayRules rules, TelegramRelayRecords records, TelegramRuntime runtime, TelegramNotifier notifier, TelegramChatLanguages languages, IServiceScopeFactory scopes, ICacheStore store, TelegramOptions telegram, NotificationOptions options, TimeProvider clock, ILogger<TelegramRelay> logger)
{
    /// <summary>
    /// 「只转哪些」的匹配方式
    /// </summary>
    public const RegexOptions PatternOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // Bot API 的上限：正文 4096 个字符，说明 1024 个
    private const int MaxTextLength = 4096;
    private const int MaxCaptionLength = 1024;

    // 等记录写完：最多看 10 次，每次隔 300 毫秒
    private const int MaxLooks = 10;
    private static readonly TimeSpan _look = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan _patternTimeout = TimeSpan.FromMilliseconds(100);
    private static readonly byte[] _marker = "1"u8.ToArray();

    // 正在带回的回复；值是处理期间又到的最新一版，没有为空
    private readonly Dictionary<(Guid BotId, long ChatId, long MessageId), TelegramUpdate?> _answering = [];
    private readonly Lock _gate = new();

    /// <summary>
    /// 看一条 Update 要不要中转，要就转
    /// </summary>
    /// <param name="bot">收到它的机器人</param>
    /// <param name="update">Update</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>由中转处理了为真；与中转无关为假</returns>
    public async Task<bool> TakeAsync(TelegramBot bot, TelegramUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bot);
        ArgumentNullException.ThrowIfNull(update);
        // 只看群里有内容的消息；本平台自己的机器人说的不看，带回去的内容就不会再触发别的规则
        if (update is not { Kind: TelegramUpdateKind.Message or TelegramUpdateKind.EditedMessage, IsGroupOrChannel: true, HasContent: true, UserId: > 0 } || runtime.Bots.Any(b => b.BotUserId == update.UserId))
        {
            return false;
        }

        // 同一条消息可能是在等的回复，也可能是要转的提问；两样都不沾边的不用往下看
        var mine = (await rules.EnabledAsync(cancellationToken).ConfigureAwait(false)).Where(r => r.BotId == bot.Id).ToList();
        var answers = mine.Where(r => r.TargetChatId == update.ChatId && IsFrom(r.TargetSenders, update)).ToList();
        var asks = CanAsk(bot, update) ? mine.Where(r => r.SourceChatId == update.ChatId && IsFrom(r.SourceSenders, update)).ToList() : [];
        if (answers.Count == 0 && asks.Count == 0)
        {
            return false;
        }

        // 去重：Telegram 没收到应答会重发，处理过的不再转
        var key = new CacheKey($"notification:telegram:relay-dedup:{bot.Name.ToLowerInvariant()}:{update.UpdateId}");
        if (!await store.TryAddAsync(key, _marker, CacheEntryOptions.Expires(telegram.DedupLifetime), cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        try
        {
            // 先当回复看，再当提问看，一条消息只算一次
            if (await AnswerAsync(bot, update, answers, cancellationToken).ConfigureAwait(false) || await AskAsync(bot, update, asks, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }

            // 不归中转管的交给后面的命令等流程，由它们自己去重；标记留着的话，那边被停机打断后重发的会在这里被当成处理过
            await store.RemoveAsync(key, CancellationToken.None).ConfigureAwait(false);
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 停机打断的不算处理过：撤掉去重标记，同一条再来时还能处理
            await store.RemoveAsync(key, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // 出错只记日志，不在群里说话：两边都可能是机器人
            LogFailed(logger, exception, bot.Name, update.UpdateId);
            return true;
        }
    }

    /// <summary>
    /// 循环提示没等到回复的提问，直到停止
    /// </summary>
    /// <param name="stopping">停止信号</param>
    /// <returns>循环</returns>
    public async Task RunAsync(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await NotifyExpiredAsync(stopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // 一轮出错（数据库暂时连不上等）不结束循环，下一轮再来
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogRoundFailed(logger, exception);
            }

            await Task.Delay(options.DispatchInterval, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    /// <summary>
    /// 能不能当提问转过去
    /// </summary>
    /// <remarks>
    /// 只转新消息里的文字与能带说明的图片、文件；改过的不再转一次。别的机器人引用我们说的话是在接我们的话，当提问转就会一来一回停不下来
    /// </remarks>
    /// <param name="bot">机器人</param>
    /// <param name="update">Update</param>
    /// <returns>能为真</returns>
    private static bool CanAsk(TelegramBot bot, TelegramUpdate update)
        => update.Kind == TelegramUpdateKind.Message && (update.HasMedia || !string.IsNullOrWhiteSpace(update.Text)) && !(update.IsFromBot && update.ReplyToUserId == bot.BotUserId);

    /// <summary>
    /// 发送人在不在名单里
    /// </summary>
    /// <param name="senders">名单（小写用户名或用户 ID）</param>
    /// <param name="update">Update</param>
    /// <returns>在为真</returns>
    private static bool IsFrom(IReadOnlyList<string> senders, TelegramUpdate update)
        => senders.Contains(update.UserId.ToString(CultureInfo.InvariantCulture), StringComparer.Ordinal) || (update.UserHandle is { Length: > 0 } username && senders.Contains(username, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// 当提问转过去
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="update">收到的消息</param>
    /// <param name="candidates">群与发送人都对得上的规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>有规则要转它为真</returns>
    private async Task<bool> AskAsync(TelegramBot bot, TelegramUpdate update, List<TelegramRelayRule> candidates, CancellationToken cancellationToken)
    {
        var taken = false;
        foreach (var rule in candidates.Where(r => Matches(r, update.Text)))
        {
            taken = true;
            // 写法渲染不出来，或文字消息渲染出来是空的，没什么可转
            var text = Render(rule, update);
            if (text is null || (text.Length == 0 && !update.HasMedia))
            {
                continue;
            }

            // 先占行再发：转得太密的丢掉，免得两边机器人互相触发时刷屏
            if (await records.AddAskAsync(rule, update, cancellationToken).ConfigureAwait(false) is not { } id)
            {
                LogLimited(logger, bot.Name, rule.Id, TelegramRelayRecords.MaxAsksPerMinute);
                continue;
            }

            // 图片与文件复制过去、换上按写法拼的说明；都是机器人自己的名义
            var sent = update.HasMedia
                ? await notifier.CopyMessageAsync(bot, rule.TargetChatId, update.ChatId, update.MessageId, Texts.Clip(text, MaxCaptionLength), cancellationToken: cancellationToken).ConfigureAwait(false)
                : await notifier.SendTextAsync(bot, rule.TargetChatId, Texts.Clip(text, MaxTextLength), cancellationToken: cancellationToken).ConfigureAwait(false);
            if (sent.MessageId is { } messageId)
            {
                await records.SentAsync(id, messageId).ConfigureAwait(false);
            }
        }

        return taken;
    }

    /// <summary>
    /// 当回复带回来，同一条回复一次只处理一版
    /// </summary>
    /// <remarks>
    /// 对方常常边想边改同一条回复，前一版还没带完就来了下一版：中间的跳过，只留最新的，由正在处理的接着做
    /// </remarks>
    /// <param name="bot">机器人</param>
    /// <param name="update">收到的回复，或对它的修改</param>
    /// <param name="candidates">群与发送人都对得上的规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是在等的回复为真</returns>
    private async Task<bool> AnswerAsync(TelegramBot bot, TelegramUpdate update, List<TelegramRelayRule> candidates, CancellationToken cancellationToken)
    {
        if (candidates.Count == 0)
        {
            return false;
        }

        var key = (bot.Id, update.ChatId, update.MessageId);
        lock (_gate)
        {
            // 有人在处理这条：留下更新的一版就走
            if (_answering.TryGetValue(key, out var waiting))
            {
                if (waiting is null || waiting.UpdateId < update.UpdateId)
                {
                    _answering[key] = update;
                }

                return true;
            }

            _answering[key] = null;
        }

        try
        {
            var taken = false;
            var current = update;
            while (true)
            {
                taken |= await BringBackAsync(bot, current, candidates, cancellationToken).ConfigureAwait(false);
                lock (_gate)
                {
                    // 处理期间又来了新的一版就接着做，没有就让出来
                    if (_answering[key] is not { } newer)
                    {
                        _answering.Remove(key);
                        return taken;
                    }

                    _answering[key] = null;
                    current = newer;
                }
            }
        }
        catch
        {
            lock (_gate)
            {
                _answering.Remove(key);
            }

            throw;
        }
    }

    /// <summary>
    /// 把一条回复带回来，或把已经带回的跟着改
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="update">收到的回复，或对它的修改</param>
    /// <param name="candidates">群与发送人都对得上的规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是在等的回复为真</returns>
    private async Task<bool> BringBackAsync(TelegramBot bot, TelegramUpdate update, List<TelegramRelayRule> candidates, CancellationToken cancellationToken)
    {
        // 1. 带回过的：改了就跟着改，等待时间过了也照样改
        var ruleIds = candidates.Select(static r => r.Id).ToList();
        if (await records.AnswerOfAsync(ruleIds, update.ChatId, update.MessageId, cancellationToken).ConfigureAwait(false) is { } brought)
        {
            if (update.Kind == TelegramUpdateKind.EditedMessage)
            {
                await ReviseAsync(bot, update, brought, cancellationToken).ConfigureAwait(false);
            }

            return true;
        }

        // 2. 找对应的提问：引用了就按引用找；没引用的，规则开了「没引用也算」才算给最近一条在等的
        SysTelegramRelayMessage? ask;
        var unquoted = update.ReplyToMessageId is null;
        if (update.ReplyToMessageId is { } quoted)
        {
            ask = await QuotedAskAsync(bot, update, quoted, ruleIds, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            var loose = update.Kind == TelegramUpdateKind.Message ? candidates.Where(static r => r.AcceptUnquoted).Select(static r => r.Id).ToList() : [];
            ask = loose.Count == 0 ? null : await records.LatestWaitingAsync(loose, cancellationToken).ConfigureAwait(false);
        }

        // 3. 记下来再带回去
        if (ask is null || await records.AddAnswerAsync(ask, update, unquoted, cancellationToken).ConfigureAwait(false) is not { } answer)
        {
            return false;
        }

        await CopyBackAsync(bot, answer, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// 按引用找对应的提问
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="update">收到的回复</param>
    /// <param name="quoted">被引用的消息 ID</param>
    /// <param name="ruleIds">可能的规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>提问的记录；引用的不是转过去的，或过了等待时间为空</returns>
    private async Task<SysTelegramRelayMessage?> QuotedAskAsync(TelegramBot bot, TelegramUpdate update, long quoted, List<Guid> ruleIds, CancellationToken cancellationToken)
    {
        for (var look = 1; ; look++)
        {
            // 对方回得很快时，转过去的那条可能还没记完；先看有没有在发的再找，中间记完的才不会漏
            var sending = update.ReplyToUserId == bot.BotUserId && await records.IsSendingAsync(ruleIds, cancellationToken).ConfigureAwait(false);
            var ask = await records.AskOfAsync(ruleIds, bot.Id, update.ChatId, quoted, cancellationToken).ConfigureAwait(false);
            if (ask is not null || !sending || look >= MaxLooks)
            {
                return ask;
            }

            await Task.Delay(_look, clock, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 把一条回复复制回来源群，引用原来的提问
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="answer">回复的记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>发出去了为真</returns>
    private async Task<bool> CopyBackAsync(TelegramBot bot, SysTelegramRelayMessage answer, CancellationToken cancellationToken)
    {
        var sent = await notifier.CopyMessageAsync(bot, answer.SentChatId, answer.ChatId, answer.MessageId, replyToMessageId: answer.QuotedMessageId, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (sent.MessageId is not { } messageId)
        {
            return false;
        }

        await records.SentAsync(answer.Id, messageId).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// 对方改了回复，来源群里跟着改
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="update">改过的回复</param>
    /// <param name="brought">带回时的记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task ReviseAsync(TelegramBot bot, TelegramUpdate update, SysTelegramRelayMessage brought, CancellationToken cancellationToken)
    {
        // 更新的一版已经带回过，晚到的旧内容不要
        if (!await records.ClaimRevisionAsync(brought.Id, update.UpdateId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        // 还没有编号：别的实例正在带回第一版，稍等；一直没有就是第一版没发出去
        var current = brought;
        for (var look = 1; current?.SentMessageId is null && look <= MaxLooks; look++)
        {
            await Task.Delay(_look, clock, cancellationToken).ConfigureAwait(false);
            current = await records.FindAsync(brought.Id, cancellationToken).ConfigureAwait(false);
        }

        // 文字就地改
        if (update.IsText && current?.SentMessageId is { } messageId)
        {
            await notifier.EditMessageEntitiesAsync(bot, brought.SentChatId, messageId, update.Text!, update.Entities, cancellationToken).ConfigureAwait(false);
            return;
        }

        // 图片、文件这些没法照着改：重新带一份，成了再删掉旧的
        if (await CopyBackAsync(bot, brought, cancellationToken).ConfigureAwait(false) && current?.SentMessageId is { } old)
        {
            await notifier.DeleteMessageAsync(bot, brought.SentChatId, old, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 给过了等待时间还没等到回复的提问，在来源群里各回一句
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task NotifyExpiredAsync(CancellationToken cancellationToken)
    {
        // 只管在本实例运行的机器人；没有机器人或没有要提示的规则就不查库
        var bots = runtime.Bots.ToDictionary(static b => b.Id);
        if (bots.Count == 0)
        {
            return;
        }

        var watched = (await rules.EnabledAsync(cancellationToken).ConfigureAwait(false)).Where(r => r.NotifyOnTimeout && bots.ContainsKey(r.BotId)).ToDictionary(static r => r.Id);
        if (watched.Count == 0)
        {
            return;
        }

        foreach (var ask in await records.ExpiredAsync([.. watched.Keys], cancellationToken).ConfigureAwait(false))
        {
            // 认领到了才提示，几个实例同时看到也只提示一次
            if (!bots.TryGetValue(ask.BotId, out var bot) || !await records.ClaimExpiredAsync(ask.Id, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var language = await languages.OfAsync(bot.Id, ask.ChatId, cancellationToken).ConfigureAwait(false) ?? bot.Language;
            await using var scope = scopes.CreateAsyncScope();
            var values = new Dictionary<string, object?> { ["minutes"] = watched[ask.RuleId].WaitMinutes };
            var text = await scope.ServiceProvider.GetRequiredService<BotTemplates>().RenderAsync(TenantIds.Platform, language, NotificationBotTemplates.RelayTimeout, values, cancellationToken).ConfigureAwait(false);
            if (text.TryGetValue(out var body))
            {
                await notifier.SendTextAsync(bot, ask.ChatId, body, ask.MessageId, TelegramNotifier.Markdown, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 一条消息是不是这条规则要转的
    /// </summary>
    /// <param name="rule">规则</param>
    /// <param name="text">正文或说明</param>
    /// <returns>没写「只转哪些」一律为真；匹配太慢算不是</returns>
    private bool Matches(TelegramRelayRule rule, string? text)
    {
        if (rule.Pattern is null)
        {
            return true;
        }

        try
        {
            return Regex.IsMatch(text ?? string.Empty, rule.Pattern, PatternOptions, _patternTimeout);
        }
        catch (RegexMatchTimeoutException exception)
        {
            LogPatternTooSlow(logger, exception, rule.Id);
            return false;
        }
    }

    /// <summary>
    /// 按规则的写法拼出要发的文字
    /// </summary>
    /// <param name="rule">规则</param>
    /// <param name="update">收到的消息</param>
    /// <returns>去掉首尾空白的文字；渲染失败为空</returns>
    private string? Render(TelegramRelayRule rule, TelegramUpdate update)
    {
        // 没有的变量给空值，模板里才能用「if 变量」判断
        KeyValuePair<string, string?>[] values = [new("text", Texts.Trimmed(update.Text)), new("name", Texts.Trimmed(update.UserName)), new("username", Texts.Trimmed(update.UserHandle))];
        if (TemplateRenderer.TryRender(rule.Template, values, html: false, out var output, out var error))
        {
            return output.Trim();
        }

        LogTemplateFailed(logger, rule.Id, error);
        return null;
    }

    /// <summary>
    /// 记下中转一条 Update 出错
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">抛出的异常</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="updateId">Update ID</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram bot {Bot} failed to relay update {UpdateId}.")]
    private static partial void LogFailed(ILogger logger, Exception exception, string bot, long updateId);

    /// <summary>
    /// 记下一轮超时提示出错
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">抛出的异常</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A round of Telegram relay timeout notices failed.")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);

    /// <summary>
    /// 记下一条消息因为转得太密被丢掉
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="ruleId">规则 ID</param>
    /// <param name="limit">每分钟的上限</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram bot {Bot} dropped a message: relay rule {RuleId} already relayed {Limit} within a minute.")]
    private static partial void LogLimited(ILogger logger, string bot, Guid ruleId, int limit);

    /// <summary>
    /// 记下「只转哪些」匹配太慢
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">匹配超时的异常</param>
    /// <param name="ruleId">规则 ID</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The pattern of Telegram relay rule {RuleId} took too long to match, the message is not relayed.")]
    private static partial void LogPatternTooSlow(ILogger logger, Exception exception, Guid ruleId);

    /// <summary>
    /// 记下发过去的写法渲染失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="ruleId">规则 ID</param>
    /// <param name="error">失败原因</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The template of Telegram relay rule {RuleId} failed to render: {Error}")]
    private static partial void LogTemplateFailed(ILogger logger, Guid ruleId, string? error);
}
