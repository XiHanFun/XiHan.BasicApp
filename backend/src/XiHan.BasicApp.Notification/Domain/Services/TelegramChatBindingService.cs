// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.Framework.Domain.Specifications;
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
/// 管理员给本侧的一个主体生成一次性绑定码，群里发 <c>/bind 绑定码</c> 转为待确认，管理员确认后生效；绑定码只存散列，用过即清掉、过期不认
/// 同一个机器人里一个群只能有一条待确认或已生效的绑定；各侧只看得到、只确认与解绑自己的
/// </remarks>
/// <param name="bindings">绑定仓储</param>
/// <param name="bots">机器人仓储</param>
/// <param name="owners">登记了的绑定主体</param>
/// <param name="cache">生效绑定的缓存</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时钟</param>
public sealed class TelegramChatBindingService(IRepository<SysTelegramChatBinding, Guid> bindings, IRepository<SysTelegramBot, Guid> bots, IEnumerable<ITelegramBindingOwner> owners, TelegramChatBindingCache cache, IIdGenerator<Guid> ids, TimeProvider clock)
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

        var code = RandomNumberGenerator.GetString(CodeAlphabet, CodeLength);
        var binding = new SysTelegramChatBinding
        {
            Id = ids.NewId(),
            OwnerTenantId = side,
            BotId = draft.BotId,
            OwnerKind = draft.OwnerKind,
            OwnerKey = option.Key,
            OwnerName = Clip(option.Label, 256) ?? option.Key,
            Status = TelegramChatBindingStatus.CodeIssued,
            CodeHash = HashOf(code),
            CodeExpiresAt = clock.GetUtcNow().AddMinutes(draft.ValidMinutes),
            Remark = string.IsNullOrWhiteSpace(draft.Remark) ? null : draft.Remark.Trim(),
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
        if (normalized.Length != CodeLength)
        {
            return TelegramBindRequestOutcome.CodeInvalid;
        }

        var botId = bot.Id;
        var hash = HashOf(normalized);
        var issued = await bindings.ListAsync(EntityQuery.All<SysTelegramChatBinding>().Where(new Specification<SysTelegramChatBinding>(b => b.BotId == botId && b.CodeHash == hash && b.Status == TelegramChatBindingStatus.CodeIssued)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        if (issued.Count == 0 || issued[0].CodeExpiresAt <= now)
        {
            return TelegramBindRequestOutcome.CodeInvalid;
        }

        if (await TakenAsync(botId, update.ChatId, activeOnly: false, cancellationToken).ConfigureAwait(false))
        {
            return TelegramBindRequestOutcome.ChatTaken;
        }

        var binding = issued[0];
        binding.ChatId = update.ChatId;
        binding.ChatTitle = Clip(update.ChatTitle, 256);
        binding.RequestedBy = update.UserId == 0 ? null : update.UserId;
        binding.RequestedAt = now;
        binding.Status = TelegramChatBindingStatus.AwaitingConfirmation;
        binding.CodeHash = null;
        var updated = await bindings.UpdateAsync(binding, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return string.Equals(updated.Error!.Code, PersistenceErrors.Concurrency, StringComparison.Ordinal) ? TelegramBindRequestOutcome.CodeInvalid : updated.Error!;
        }

        return TelegramBindRequestOutcome.Requested;
    }

    /// <summary>
    /// 批量确认本侧待确认的绑定
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="bindingIds">绑定 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>批量结果</returns>
    public async Task<BatchResult> ConfirmAsync(string side, IReadOnlyList<Guid> bindingIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bindingIds);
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

            if (binding.Status != TelegramChatBindingStatus.AwaitingConfirmation || binding.ChatId is not { } chatId)
            {
                failed.Add(BatchFailure.From(id, Error.Conflict(NotificationErrors.TelegramChatBindingNotAwaiting, NotificationMessages.TelegramChatBindingNotAwaiting, MessageArguments.Of(("name", binding.OwnerName)))));
                continue;
            }

            if (await TakenAsync(binding.BotId, chatId, activeOnly: true, cancellationToken).ConfigureAwait(false))
            {
                failed.Add(BatchFailure.From(id, Error.Conflict(NotificationErrors.TelegramChatAlreadyBound, NotificationMessages.TelegramChatAlreadyBound, MessageArguments.Of(("chat", binding.ChatTitle ?? chatId.ToString(CultureInfo.InvariantCulture))))));
                continue;
            }

            binding.Status = TelegramChatBindingStatus.Active;
            binding.ConfirmedAt = clock.GetUtcNow();
            var updated = await bindings.UpdateAsync(binding, cancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                failed.Add(BatchFailure.From(id, updated.Error!));
                continue;
            }

            await cache.InvalidateAsync(binding.BotId, chatId, cancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 批量解绑（含没用掉的绑定码）
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="bindingIds">绑定 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>批量结果</returns>
    public async Task<BatchResult> DeleteAsync(string side, IReadOnlyList<Guid> bindingIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bindingIds);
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

            if (binding.ChatId is { } chatId)
            {
                await cache.InvalidateAsync(binding.BotId, chatId, cancellationToken).ConfigureAwait(false);
            }

            succeeded.Add(id);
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
        if (OwnerOf(kind) is not { } owner)
        {
            return Error.NotFound(NotificationErrors.TelegramBindingOwnerKindNotFound, NotificationMessages.TelegramBindingOwnerKindNotFound, MessageArguments.Of(("kind", kind)));
        }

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

    private static string HashOf(string normalized) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));

    private static string Format(string code) => string.Join('-', code.Chunk(4).Select(static c => new string(c)));

    private static string? Clip(string? value, int max) => value is null || value.Length <= max ? value : value[..max];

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
    private async Task<bool> TakenAsync(Guid botId, long chatId, bool activeOnly, CancellationToken cancellationToken)
    {
        var occupying = activeOnly
            ? new Specification<SysTelegramChatBinding>(b => b.BotId == botId && b.ChatId == chatId && b.Status == TelegramChatBindingStatus.Active)
            : new Specification<SysTelegramChatBinding>(b => b.BotId == botId && b.ChatId == chatId && (b.Status == TelegramChatBindingStatus.Active || b.Status == TelegramChatBindingStatus.AwaitingConfirmation));
        var rows = await bindings.ListAsync(EntityQuery.All<SysTelegramChatBinding>().Where(occupying).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return rows.Count > 0;
    }
}
