// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Domain.Services;

/// <summary>
/// 生成绑定码的内容
/// </summary>
/// <param name="BotId">机器人 ID</param>
/// <param name="OwnerKind">主体类型</param>
/// <param name="OwnerKey">主体键</param>
/// <param name="ValidMinutes">绑定码的有效分钟数</param>
/// <param name="Remark">备注</param>
public sealed record TelegramChatBindingDraft(Guid BotId, string OwnerKind, string OwnerKey, int ValidMinutes, string? Remark);

/// <summary>
/// 群里发 <c>/bind</c> 的结果
/// </summary>
public enum TelegramBindRequestOutcome
{
    /// <summary>
    /// 已记下，等管理员确认
    /// </summary>
    Requested = 1,

    /// <summary>
    /// 绑定码不对、用过或过期
    /// </summary>
    CodeInvalid = 2,

    /// <summary>
    /// 这个群在这个机器人里已有待确认或已生效的绑定
    /// </summary>
    ChatTaken = 3,
}

/// <summary>
/// Telegram 群绑定的规则
/// </summary>
/// <remarks>
/// 管理员给本侧的一个主体生成一次性绑定码，群里发 <c>/bind 绑定码</c> 转为待确认，管理员确认后生效；确认与解绑都在群里回一句；绑定码只存散列，用过即清掉、过期不认
/// 同一个机器人里一个群只能有一条待确认或已生效的绑定；各侧只看得到、只确认与解绑自己的
/// </remarks>
/// <param name="bindings">绑定仓储</param>
/// <param name="bots">机器人仓储</param>
/// <param name="owners">登记了的绑定主体</param>
/// <param name="cache">生效绑定的缓存</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时钟</param>
/// <param name="messages">机器人消息的发件箱</param>
/// <param name="languages">Telegram 会话的语言</param>
/// <param name="templates">机器人模板</param>
/// <param name="options">选项</param>
/// <param name="signal">唤醒发送循环的信号</param>
public sealed class TelegramChatBindingService(
    IRepository<SysTelegramChatBinding, Guid> bindings,
    IRepository<SysTelegramBot, Guid> bots,
    IEnumerable<ITelegramBindingOwner> owners,
    TelegramChatBindingCache cache,
    IIdGenerator<Guid> ids,
    TimeProvider clock,
    IRepository<SysBotMessage, Guid> messages,
    TelegramChatLanguages languages,
    BotTemplates templates,
    NotificationOptions options,
    MessageDispatchSignal signal)
{
    /// <summary>
    /// 绑定码的字符数（不含分隔的连字符）
    /// </summary>
    public const int CodeLength = 12;

    // 去掉了易混的 0、O、1、I：12 位约 60 比特
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>
    /// 核对登记了的绑定主体
    /// </summary>
    /// <remarks>
    /// 类型不合法或重复即抛出（启动时调用）
    /// </remarks>
    /// <param name="registered">登记了的绑定主体</param>
    public static void EnsureValid(IEnumerable<ITelegramBindingOwner> registered)
    {
        ArgumentNullException.ThrowIfNull(registered);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var owner in registered)
        {
            if (!TelegramBindingOwnerServiceCollectionExtensions.IsValidKind(owner.Kind) || !seen.Add(owner.Kind))
            {
                throw new InvalidOperationException($"Telegram binding owner kind '{owner.Kind}' of {owner.GetType().Name} is invalid or registered twice.");
            }
        }
    }

    /// <summary>
    /// 按类型找登记了的绑定主体
    /// </summary>
    /// <param name="kind">主体类型</param>
    /// <returns>主体；没登记为 <see langword="null"/></returns>
    public ITelegramBindingOwner? OwnerOf(string? kind) => owners.FirstOrDefault(o => string.Equals(o.Kind, kind, StringComparison.Ordinal));

    /// <summary>
    /// 登记了的绑定主体（按类型排序）
    /// </summary>
    /// <returns>主体</returns>
    public IReadOnlyList<ITelegramBindingOwner> Owners() => owners.OrderBy(static o => o.Kind, StringComparer.Ordinal).ToList();

    /// <summary>
    /// 给本侧的一个主体生成绑定码
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="draft">内容</param>
    /// <param name="context">当前调用（交给主体核对键）</param>
    /// <returns>新绑定与绑定码明文（只这一次）</returns>
    public async Task<Result<(SysTelegramChatBinding Binding, string Code)>> IssueAsync(string side, TelegramChatBindingDraft draft, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        // 机器人要存在；主体由登记它的业务包按键核对，并给出显示名
        var bot = await bots.FindAsync(draft.BotId, cancellationToken).ConfigureAwait(false);
        if (!bot.HasValue)
        {
            return Error.NotFound(NotificationErrors.TelegramBotNotFound, NotificationMessages.TelegramBotNotFound, MessageArguments.Of(("id", draft.BotId)));
        }

        var described = await DescribeAsync(draft.OwnerKind, draft.OwnerKey.Trim(), context).ConfigureAwait(false);
        if (!described.TryGetValue(out var option))
        {
            return described.Error!;
        }

        // 建一行「已发码」：库里只存码的散列与过期时间，明文只在这次返回
        var code = RandomNumberGenerator.GetString(CodeAlphabet, CodeLength);
        var binding = new SysTelegramChatBinding
        {
            Id = ids.NewId(),
            OwnerTenantId = side,
            BotId = draft.BotId,
            OwnerKind = draft.OwnerKind,
            OwnerKey = option.Key,
            OwnerName = Texts.Clip(option.Label, 256) ?? option.Key,
            Status = TelegramChatBindingStatus.CodeIssued,
            CodeHash = HashOf(code),
            CodeExpiresAt = clock.GetUtcNow().AddMinutes(draft.ValidMinutes),
            Remark = Texts.Trimmed(draft.Remark),
        };
        var added = await bindings.AddAsync(binding, cancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : (binding, Format(code));
    }

    /// <summary>
    /// 群里发了 <c>/bind 绑定码</c>
    /// </summary>
    /// <remarks>
    /// 码对、没用过、没过期且这个群还空着即记下群、群名与发起人，转为待确认并清掉码；同时用一个码的，并发戳挡住后一个
    /// </remarks>
    /// <param name="bot">机器人</param>
    /// <param name="update">那条消息</param>
    /// <param name="code">绑定码（不分大小写，连字符与空格可有可无）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public async Task<Result<TelegramBindRequestOutcome>> RequestAsync(TelegramBot bot, TelegramUpdate update, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bot);
        ArgumentNullException.ThrowIfNull(update);
        var normalized = Normalize(code);
        // 长度不对就不可能是发出去的码，不用查库
        if (normalized.Length != CodeLength)
        {
            return TelegramBindRequestOutcome.CodeInvalid;
        }

        var botId = bot.Id;
        var hash = HashOf(normalized);
        // 按散列找还没用掉的码；找不到、用过与过期一律回「码不对」，不说是哪一种
        var issued = await bindings.ListAsync(EntityQuery.All<SysTelegramChatBinding>().Where(new Specification<SysTelegramChatBinding>(b => b.BotId == botId && b.CodeHash == hash && b.Status == TelegramChatBindingStatus.CodeIssued)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        if (issued.Count == 0 || issued[0].CodeExpiresAt <= now)
        {
            return TelegramBindRequestOutcome.CodeInvalid;
        }

        // 这个群已有待确认或已生效的绑定，先处理那一条
        if (await TakenAsync(botId, update.ChatId, activeOnly: false, cancellationToken).ConfigureAwait(false))
        {
            return TelegramBindRequestOutcome.ChatTaken;
        }

        // 已发码转待确认：记下是哪个群、谁发起的，清掉码使它只能用一次，等管理员确认
        var binding = issued[0];
        binding.ChatId = update.ChatId;
        binding.ChatTitle = Texts.Clip(update.ChatTitle, 256);
        binding.RequestedBy = update.UserId == 0 ? null : update.UserId;
        binding.RequestedAt = now;
        binding.Status = TelegramChatBindingStatus.AwaitingConfirmation;
        binding.CodeHash = null;
        var updated = await bindings.UpdateAsync(binding, cancellationToken).ConfigureAwait(false);
        // 两个群同时用同一个码时，后写的撞上并发戳，按码已用掉回复
        if (updated.IsFailure)
        {
            return string.Equals(updated.Error!.Code, PersistenceErrors.Concurrency, StringComparison.Ordinal) ? TelegramBindRequestOutcome.CodeInvalid : updated.Error!;
        }

        return TelegramBindRequestOutcome.Requested;
    }

    /// <summary>
    /// 批量确认本侧待确认的绑定，并在各自的群里回一句「绑定成功」
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="bindingIds">绑定 ID</param>
    /// <param name="context">当前调用</param>
    /// <returns>批量结果；群里那句排不进发件箱即失败，整批回滚</returns>
    public async Task<Result<BatchResult>> ConfirmAsync(string side, IReadOnlyList<Guid> bindingIds, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(bindingIds);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in bindingIds.Distinct())
        {
            var found = await FindOwnedAsync(side, id, cancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var binding))
            {
                failed.Add(BatchFailure.From(id, found.Error!));
                continue;
            }

            // 只有待确认的能确认：码还没人用的没有群，已生效的不用再确认
            if (binding.Status != TelegramChatBindingStatus.AwaitingConfirmation || binding.ChatId is not { } chatId)
            {
                failed.Add(BatchFailure.From(id, Error.Conflict(NotificationErrors.TelegramChatBindingNotAwaiting, NotificationMessages.TelegramChatBindingNotAwaiting, MessageArguments.Of(("name", binding.OwnerName)))));
                continue;
            }

            // 写之前再查一次，同一个群不能有两条生效的绑定
            if (await TakenAsync(binding.BotId, chatId, activeOnly: true, cancellationToken).ConfigureAwait(false))
            {
                failed.Add(BatchFailure.From(id, Error.Conflict(NotificationErrors.TelegramChatAlreadyBound, NotificationMessages.TelegramChatAlreadyBound, MessageArguments.Of(("chat", binding.ChatTitle ?? chatId.ToString(CultureInfo.InvariantCulture))))));
                continue;
            }

            // 待确认转为生效
            binding.Status = TelegramChatBindingStatus.Active;
            binding.ConfirmedAt = clock.GetUtcNow();
            var updated = await bindings.UpdateAsync(binding, cancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                failed.Add(BatchFailure.From(id, updated.Error!));
                continue;
            }

            // 与生效同一个事务：没提交成功，群里也不会收到
            var announced = await AnnounceAsync(binding, chatId, NotificationBotTemplates.BindConfirmed, context).ConfigureAwait(false);
            if (announced.IsFailure)
            {
                return announced.Error!;
            }

            // 处理群消息时读的是缓存，失效后才认得这条绑定
            await cache.InvalidateAsync(binding.BotId, chatId, cancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        // 提前唤醒发送循环；这时可能还没提交，取不到的留到下一轮
        if (succeeded.Count > 0)
        {
            signal.Pulse();
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 批量解绑（含没用掉的绑定码），并在各自的群里回一句
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="bindingIds">绑定 ID</param>
    /// <param name="context">当前调用</param>
    /// <returns>批量结果；群里那句排不进发件箱即失败，整批回滚</returns>
    public async Task<Result<BatchResult>> DeleteAsync(string side, IReadOnlyList<Guid> bindingIds, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(bindingIds);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in bindingIds.Distinct())
        {
            var found = await FindOwnedAsync(side, id, cancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var binding))
            {
                failed.Add(BatchFailure.From(id, found.Error!));
                continue;
            }

            var removed = await bindings.RemoveAsync(binding, cancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                failed.Add(BatchFailure.From(id, removed.Error!));
                continue;
            }

            // 没用掉的码没有群，不用通知，也不在缓存里
            if (binding.ChatId is { } chatId)
            {
                // 与解绑同一个事务；已生效的说解除了绑定，还在等确认的说请求被取消
                var templateCode = binding.Status == TelegramChatBindingStatus.Active ? NotificationBotTemplates.BindRemoved : NotificationBotTemplates.BindCancelled;
                var announced = await AnnounceAsync(binding, chatId, templateCode, context).ConfigureAwait(false);
                if (announced.IsFailure)
                {
                    return announced.Error!;
                }

                await cache.InvalidateAsync(binding.BotId, chatId, cancellationToken).ConfigureAwait(false);
            }

            succeeded.Add(id);
        }

        // 提前唤醒发送循环；这时可能还没提交，取不到的留到下一轮
        if (succeeded.Count > 0)
        {
            signal.Pulse();
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 按键核对一个主体并取显示名
    /// </summary>
    /// <param name="kind">主体类型</param>
    /// <param name="key">主体键</param>
    /// <param name="context">当前调用</param>
    /// <returns>主体；类型没登记或这一侧没有这个键即失败</returns>
    public async Task<Result<TelegramBindingOwnerOption>> DescribeAsync(string kind, string key, InvocationContext context)
    {
        // 类型由业务包登记，认不出多半是那个包没装
        if (OwnerOf(kind) is not { } owner)
        {
            return Error.NotFound(NotificationErrors.TelegramBindingOwnerKindNotFound, NotificationMessages.TelegramBindingOwnerKindNotFound, MessageArguments.Of(("kind", kind)));
        }

        // 让业务包只查这一个键，结果再精确比对一遍
        var found = await owner.SearchAsync(new TelegramBindingOwnerQuery(null, [key], 1), context).ConfigureAwait(false);
        if (!found.TryGetValue(out var options))
        {
            return found.Error!;
        }

        return options.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.Ordinal)) is { } option
            ? option
            : Error.NotFound(NotificationErrors.TelegramBindingOwnerNotFound, NotificationMessages.TelegramBindingOwnerNotFound, MessageArguments.Of(("kind", kind), ("key", key)));
    }

    /// <summary>
    /// 绑定码的规整：去掉连字符与空白、转大写
    /// </summary>
    /// <param name="code">原文</param>
    /// <returns>规整后的码</returns>
    public static string Normalize(string? code)
        => string.IsNullOrWhiteSpace(code) ? string.Empty : string.Concat(code.Where(static c => c != '-' && !char.IsWhiteSpace(c))).ToUpperInvariant();

    /// <summary>
    /// 绑定码的 SHA-256，库里只存它
    /// </summary>
    /// <param name="normalized">规整后的绑定码</param>
    /// <returns>十六进制小写的散列</returns>
    private static string HashOf(string normalized) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));

    /// <summary>
    /// 绑定码的显示写法，每 4 个字符加一个连字符
    /// </summary>
    /// <param name="code">绑定码</param>
    /// <returns>带连字符的码，交回时连字符可有可无</returns>
    private static string Format(string code) => string.Join('-', code.Chunk(4).Select(static c => new string(c)));

    /// <summary>
    /// 往绑定的群里排一句处理结果
    /// </summary>
    /// <remarks>
    /// 经发件箱发出，失败由发送循环重试；机器人是平台的，租户处理自己的绑定也由它发到那个群
    /// </remarks>
    /// <param name="binding">刚确认或刚解绑的绑定</param>
    /// <param name="chatId">群的 chat ID</param>
    /// <param name="templateCode">这句话的模板编码</param>
    /// <param name="context">当前调用（取操作人）</param>
    /// <returns>结果；机器人已停用或已删即不发，也算成功</returns>
    private async Task<Result> AnnounceAsync(SysTelegramChatBinding binding, long chatId, string templateCode, InvocationContext context)
    {
        // 停用或已删的机器人发不出去，不耽误确认与解绑
        var found = await bots.FindAsync(binding.BotId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var bot) || !bot.IsEnabled)
        {
            return Result.Success();
        }

        // 语言与命令的回复一致：群里选过的优先，没选过用机器人的缺省语言
        var language = await languages.OfAsync(bot.Id, chatId, context.CancellationToken).ConfigureAwait(false) ?? bot.Language ?? MessageLanguages.Default;
        var rendered = await templates.RenderAsync(binding.OwnerTenantId, language, templateCode, MessageArguments.Of(), context.CancellationToken).ConfigureAwait(false);
        if (!rendered.TryGetValue(out var text))
        {
            return rendered.Error!;
        }

        var added = await messages.AddAsync(new SysBotMessage
        {
            Id = ids.NewId(),
            OwnerTenantId = binding.OwnerTenantId,
            SenderId = Guid.TryParse(context.GetSecurity().Principal.Id, out var caller) ? caller : null,
            Channel = BotChannel.Telegram,
            ChatId = chatId.ToString(CultureInfo.InvariantCulture),
            ConfigId = bot.Id,
            Content = text,
            MaxAttempts = options.MaxAttempts,
        }, context.CancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : Result.Success();
    }

    /// <summary>
    /// 取本侧的一条绑定
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="id">绑定 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>绑定；不存在或属于别的侧即不存在的错误</returns>
    private async Task<Result<SysTelegramChatBinding>> FindOwnedAsync(string side, Guid id, CancellationToken cancellationToken)
    {
        var found = await bindings.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var binding) && string.Equals(binding.OwnerTenantId, side, StringComparison.Ordinal)
            ? binding
            : Error.NotFound(NotificationErrors.TelegramChatBindingNotFound, NotificationMessages.TelegramChatBindingNotFound, MessageArguments.Of(("id", id)));
    }

    /// <summary>
    /// 群在这个机器人里是否已被占用：发 <c>/bind</c> 时待确认的也算，确认时只看已生效的
    /// </summary>
    /// <param name="botId">机器人 ID</param>
    /// <param name="chatId">群的 chat ID</param>
    /// <param name="activeOnly">只看已生效的；为假时待确认的也算占用</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>被占用为真</returns>
    private async Task<bool> TakenAsync(Guid botId, long chatId, bool activeOnly, CancellationToken cancellationToken)
    {
        var occupying = activeOnly
            ? new Specification<SysTelegramChatBinding>(b => b.BotId == botId && b.ChatId == chatId && b.Status == TelegramChatBindingStatus.Active)
            : new Specification<SysTelegramChatBinding>(b => b.BotId == botId && b.ChatId == chatId && (b.Status == TelegramChatBindingStatus.Active || b.Status == TelegramChatBindingStatus.AwaitingConfirmation));
        var rows = await bindings.ListAsync(EntityQuery.All<SysTelegramChatBinding>().Where(occupying).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return rows.Count > 0;
    }
}
