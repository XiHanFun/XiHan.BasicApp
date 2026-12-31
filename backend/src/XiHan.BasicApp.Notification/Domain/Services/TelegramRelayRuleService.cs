// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.RegularExpressions;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Domain.Services;

/// <summary>
/// 中转规则的内容
/// </summary>
/// <param name="BotId">机器人 ID</param>
/// <param name="SourceChatId">来源群</param>
/// <param name="SourceSenders">来源群里听谁的（逗号分隔的用户名或用户 ID）</param>
/// <param name="Pattern">只转哪些（关键词或正则），为空即全转</param>
/// <param name="TargetChatId">目标群</param>
/// <param name="TargetSenders">目标群里等谁回（逗号分隔的用户名或用户 ID）</param>
/// <param name="Template">发过去的写法</param>
/// <param name="WaitMinutes">等回复的分钟数</param>
/// <param name="NotifyOnTimeout">没等到时是否在来源群里回一句</param>
/// <param name="AcceptUnquoted">没引用的回复是否也算</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="Remark">备注</param>
public sealed record TelegramRelayRuleDraft(Guid BotId, long SourceChatId, string SourceSenders, string? Pattern, long TargetChatId, string TargetSenders, string Template, int WaitMinutes, bool NotifyOnTimeout, bool AcceptUnquoted, bool IsEnabled, string? Remark);

/// <summary>
/// Telegram 中转规则的规则（平台托管）
/// </summary>
/// <remarks>
/// 机器人要存在；两边的群是不同的两个群，听谁的、等谁回都必填；「只转哪些」是能编译的正则，写法是没有语法错误的模板
/// 启用的规则不能首尾相接成环，否则两边的机器人会互相触发、停不下来
/// </remarks>
/// <param name="rules">规则仓储</param>
/// <param name="bots">机器人服务</param>
/// <param name="cache">启用规则的缓存</param>
/// <param name="ids">标识生成器</param>
public sealed partial class TelegramRelayRuleService(IRepository<SysTelegramRelayRule, Guid> rules, TelegramBotService bots, TelegramRelayRules cache, IIdGenerator<Guid> ids)
{
    /// <summary>
    /// 取一条规则
    /// </summary>
    /// <param name="id">规则 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>规则；不存在即 <c>NOTIFICATION_NOTFOUND_013</c></returns>
    public async Task<Result<SysTelegramRelayRule>> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await rules.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var rule)
            ? rule
            : Error.NotFound(NotificationErrors.TelegramRelayRuleNotFound, NotificationMessages.TelegramRelayRuleNotFound, MessageArguments.Of(("id", id)));
    }

    /// <summary>
    /// 新建
    /// </summary>
    /// <param name="draft">内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新规则</returns>
    public async Task<Result<SysTelegramRelayRule>> CreateAsync(TelegramRelayRuleDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var rule = new SysTelegramRelayRule { Id = ids.NewId() };
        var applied = await ApplyAsync(rule, draft, cancellationToken).ConfigureAwait(false);
        if (applied.IsFailure)
        {
            return applied.Error!;
        }

        var added = await rules.AddAsync(rule, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        await cache.InvalidateAsync(cancellationToken).ConfigureAwait(false);
        return rule;
    }

    /// <summary>
    /// 修改
    /// </summary>
    /// <param name="rule">规则</param>
    /// <param name="draft">内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public async Task<Result> UpdateAsync(SysTelegramRelayRule rule, TelegramRelayRuleDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(draft);
        var applied = await ApplyAsync(rule, draft, cancellationToken).ConfigureAwait(false);
        if (applied.IsFailure)
        {
            return applied;
        }

        var updated = await rules.UpdateAsync(rule, cancellationToken).ConfigureAwait(false);
        if (updated.IsSuccess)
        {
            await cache.InvalidateAsync(cancellationToken).ConfigureAwait(false);
        }

        return updated;
    }

    /// <summary>
    /// 批量删除
    /// </summary>
    /// <param name="ruleIds">规则 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>批量结果</returns>
    public async Task<BatchResult> DeleteAsync(IReadOnlyList<Guid> ruleIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ruleIds);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in ruleIds.Distinct())
        {
            // 逐项处理、各自记结果，一条失败不影响别的
            var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var rule))
            {
                failed.Add(new BatchFailure(id, NotificationErrors.TelegramRelayRuleNotFound, NotificationMessages.TelegramRelayRuleNotFound.L(("id", id))));
            }
            else if ((await rules.RemoveAsync(rule, cancellationToken).ConfigureAwait(false)) is { IsFailure: true } removed)
            {
                failed.Add(BatchFailure.From(id, removed.Error!));
            }
            else
            {
                succeeded.Add(id);
            }
        }

        await cache.InvalidateAsync(cancellationToken).ConfigureAwait(false);
        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 用户名（不带 @）或用户 ID 的写法
    /// </summary>
    /// <remarks>
    /// 用户名以字母开头，由字母、数字与下划线组成，4 到 32 个；用户 ID 是正整数
    /// </remarks>
    /// <returns>正则</returns>
    [GeneratedRegex("^(?:[a-z][a-z0-9_]{3,31}|[1-9][0-9]{0,18})$", RegexOptions.CultureInvariant)]
    private static partial Regex SenderPattern();

    /// <summary>
    /// 名单：去掉 @、转小写、去重，有一项不是用户名或用户 ID、或一项也没有即错误
    /// </summary>
    /// <param name="value">原文</param>
    /// <param name="field">字段名，写进错误里</param>
    /// <returns>规整后的值，或指出那一项的错误</returns>
    private static (string Value, Error? Error) NormalizeSenders(string value, string field)
    {
        var items = TelegramBotService.Split(value).Select(static s => s.TrimStart('@').ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();
        var invalid = items.Count == 0 ? value : items.FirstOrDefault(static s => !SenderPattern().IsMatch(s));
        return (string.Join(',', items), invalid is null ? null : Error.Validation(NotificationErrors.TelegramRelaySendersInvalid, NotificationMessages.TelegramRelaySendersInvalid, MessageArguments.Of(("field", field), ("item", invalid))));
    }

    /// <summary>
    /// 「只转哪些」写得对不对
    /// </summary>
    /// <param name="pattern">关键词或正则</param>
    /// <returns>错误说明；没写或写对了为空</returns>
    private static string? PatternError(string? pattern)
    {
        try
        {
            _ = pattern is null ? null : new Regex(pattern, TelegramRelay.PatternOptions);
            return null;
        }
        catch (ArgumentException exception)
        {
            return exception.Message;
        }
    }

    /// <summary>
    /// 前一条规则带来的回复会不会触发后一条
    /// </summary>
    /// <param name="first">前一条</param>
    /// <param name="next">后一条</param>
    /// <returns>前一条的目标群正是后一条的来源群，且等的人正好也被听着，为真</returns>
    private static bool LeadsTo(SysTelegramRelayRule first, SysTelegramRelayRule next)
        => first.TargetChatId == next.SourceChatId && TelegramBotService.Split(first.TargetSenders).Intersect(TelegramBotService.Split(next.SourceSenders), StringComparer.Ordinal).Any();

    /// <summary>
    /// 启用这条规则后会不会成环
    /// </summary>
    /// <remarks>
    /// 从这条出发，沿着「回复会触发的下一条」一路走，能走回自己就是环
    /// </remarks>
    /// <param name="rule">要保存的规则</param>
    /// <param name="others">其余启用的规则</param>
    /// <returns>成环为真</returns>
    private static bool IsLoop(SysTelegramRelayRule rule, IReadOnlyList<SysTelegramRelayRule> others)
    {
        var visited = new HashSet<Guid>();
        var queue = new Queue<SysTelegramRelayRule>([rule]);
        while (queue.TryDequeue(out var current))
        {
            if (LeadsTo(current, rule))
            {
                return true;
            }

            foreach (var next in others.Where(o => LeadsTo(current, o) && visited.Add(o.Id)))
            {
                queue.Enqueue(next);
            }
        }

        return false;
    }

    /// <summary>
    /// 核对草稿并写到规则上
    /// </summary>
    /// <remarks>
    /// 有一项不合格即失败，规则不会被保存
    /// </remarks>
    /// <param name="rule">规则，内容会被改写</param>
    /// <param name="draft">内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一项不对的错误，或成功</returns>
    private async Task<Result> ApplyAsync(SysTelegramRelayRule rule, TelegramRelayRuleDraft draft, CancellationToken cancellationToken)
    {
        var bot = await bots.FindAsync(draft.BotId, cancellationToken).ConfigureAwait(false);
        if (bot.IsFailure)
        {
            return bot.Error!;
        }

        // 群的 chat ID 都是负数；同一个群里转来转去没有意义
        if (draft.SourceChatId >= 0 || draft.TargetChatId >= 0 || draft.SourceChatId == draft.TargetChatId)
        {
            return Error.Validation(NotificationErrors.TelegramRelayChatsInvalid, NotificationMessages.TelegramRelayChatsInvalid);
        }

        var sources = NormalizeSenders(draft.SourceSenders, "sourceSenders");
        var targets = NormalizeSenders(draft.TargetSenders, "targetSenders");
        if ((sources.Error ?? targets.Error) is { } invalid)
        {
            return invalid;
        }

        var pattern = Texts.Trimmed(draft.Pattern);
        if (PatternError(pattern) is { } badPattern)
        {
            return Error.Validation(NotificationErrors.TelegramRelayPatternInvalid, NotificationMessages.TelegramRelayPatternInvalid, MessageArguments.Of(("detail", badPattern)));
        }

        if (TemplateRenderer.SyntaxError(draft.Template) is { } badTemplate)
        {
            return Error.Validation(NotificationErrors.TemplateInvalid, NotificationMessages.TemplateInvalid, MessageArguments.Of(("detail", badTemplate)));
        }

        rule.BotId = draft.BotId;
        rule.SourceChatId = draft.SourceChatId;
        rule.SourceSenders = sources.Value;
        rule.Pattern = pattern;
        rule.TargetChatId = draft.TargetChatId;
        rule.TargetSenders = targets.Value;
        rule.Template = draft.Template.Trim();
        rule.WaitMinutes = draft.WaitMinutes;
        rule.NotifyOnTimeout = draft.NotifyOnTimeout;
        rule.AcceptUnquoted = draft.AcceptUnquoted;
        rule.IsEnabled = draft.IsEnabled;
        rule.Remark = Texts.Trimmed(draft.Remark);

        // 停用的规则不会触发，启用时再查有没有成环
        if (rule.IsEnabled)
        {
            var id = rule.Id;
            var others = await rules.ListAllAsync(r => r.IsEnabled && r.Id != id, cancellationToken).ConfigureAwait(false);
            if (IsLoop(rule, others))
            {
                return Error.Conflict(NotificationErrors.TelegramRelayLoop, NotificationMessages.TelegramRelayLoop);
            }
        }

        return Result.Success();
    }
}
