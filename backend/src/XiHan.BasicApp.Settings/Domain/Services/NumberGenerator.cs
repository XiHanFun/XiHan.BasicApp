// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Domain.Services;

/// <summary>
/// <see cref="INumberGenerator"/> 的实现
/// </summary>
/// <remarks>
/// 在独立作用域与事务里（<see cref="StoreScope"/>）发号并提交，外层调用失败也不回收
/// 严格连续：先对规则行做一次加锁更新，同一规则的发号由此串行：之后再查幂等、翻转周期（只前进）、推进流水、写发号记录，按格式快照拼出号码
/// 号段：查幂等之后从本进程的号段里发（<see cref="NumberSegments"/>），不够或作废时才锁规则行取下一段（独立事务提交），再写发号记录；
/// 往大里重置流水时，各进程手里没发完的号段照常发完再取新段。同一幂等键在不同进程里同时发号时，后写的发号记录撞唯一索引失败
/// </remarks>
/// <param name="scopes">作用域工厂</param>
/// <param name="clock">时间源</param>
/// <param name="ids">标识生成器</param>
/// <param name="segments">号段模式在进程内持有的号段</param>
public sealed class NumberGenerator(IServiceScopeFactory scopes, TimeProvider clock, IIdGenerator<Guid> ids, NumberSegments segments) : INumberGenerator
{
    /// <inheritdoc />
    public async ValueTask<Result<NumberAllocation>> GenerateAsync(NumberRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.RuleCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.IdempotencyKey);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.Count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(request.Count, NumberingFormatter.MaxBatch);
        var requester = SettingsScope.OwnerOf(context);
        // 平台上下文没有「本租户」的规则可找
        if (request.Scope == NumberingScope.Tenant && SettingsScope.IsPlatform(requester))
        {
            return Error.Validation(SettingsErrors.NumberingScopeInvalid, SettingsMessages.NumberingScopeInvalid);
        }

        // 在独立事务里发号并提交：外层调用之后失败也不回收，发出的号不会重用
        NumberAllocation? allocation = null;
        var outcome = await StoreScope.WriteAsync(scopes, async (services, cancellationToken) =>
        {
            var produced = await AllocateAsync(services, request, requester, cancellationToken).ConfigureAwait(false);
            if (!produced.TryGetValue(out var value))
            {
                return produced.Error!;
            }

            allocation = value;
            return Result.Success();
        }, context.CancellationToken).ConfigureAwait(false);
        return outcome.IsFailure ? outcome.Error! : allocation!;
    }

    /// <summary>
    /// 请求参数的指纹：同一幂等键下参数不同即冲突
    /// </summary>
    /// <param name="rule">实际使用的规则</param>
    /// <param name="request">发号请求</param>
    /// <returns>SHA-256 的十六进制小写文本</returns>
    public static string FingerprintOf(SysNumberingRule rule, NumberRequest request)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(request);
        var canonical = string.Join('|', rule.Id.ToString("N", CultureInfo.InvariantCulture), rule.Code, request.Scope.ToString(), request.Count.ToString(CultureInfo.InvariantCulture), request.BusinessType ?? string.Empty, request.BusinessId ?? string.Empty);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    /// <summary>
    /// 按发号记录的格式快照重建结果
    /// </summary>
    /// <param name="record">发号记录</param>
    /// <param name="isReplay">是否为同一幂等键的重放</param>
    /// <returns>发号结果</returns>
    public static NumberAllocation Rebuild(SysNumberingAllocation record, bool isReplay)
    {
        ArgumentNullException.ThrowIfNull(record);
        // 记录里不存号码，按格式快照与流水区间现拼，重放拿到的仍是当时那批号
        var numbers = NumberingFormatter.FormatRange(record.PrefixSnapshot, record.SeparatorSnapshot, record.DateTextSnapshot, record.SerialLengthSnapshot, record.StartValue, record.EndValue);
        var scope = string.Equals(record.OwnerTenantId, TenantIds.Platform, StringComparison.Ordinal) ? NumberingScope.Platform : NumberingScope.Tenant;
        return new NumberAllocation(record.RuleId, record.RuleCode, scope, record.RequestTenantId, record.IdempotencyKey, record.PeriodKey, record.StartValue, record.EndValue, numbers, record.GeneratedAt, isReplay);
    }

    /// <summary>
    /// 按规则的发号方式发号并写下记录
    /// </summary>
    /// <remarks>
    /// 跑在调用方开的独立事务里。严格连续的规则在这里发，号段模式转给 <see cref="AllocateFromSegmentAsync"/>
    /// </remarks>
    /// <param name="services">独立作用域的服务</param>
    /// <param name="request">发号请求</param>
    /// <param name="requester">发起调用的一侧：平台或租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>发号结果；没有可用的规则、幂等键参数不同、时钟落后或流水用尽即失败</returns>
    private async Task<Result<NumberAllocation>> AllocateAsync(IServiceProvider services, NumberRequest request, string requester, CancellationToken cancellationToken)
    {
        var rules = services.GetRequiredService<IRepository<SysNumberingRule, Guid>>();
        var records = services.GetRequiredService<IRepository<SysNumberingAllocation, Guid>>();
        var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
        // 先按范围找到规则；这时还没加锁，读到的流水不一定是最新的
        var resolved = await ResolveAsync(rules, request, requester, cancellationToken).ConfigureAwait(false);
        if (!resolved.TryGetValue(out var found))
        {
            return Error.NotFound(SettingsErrors.NumberingRuleNotFound, SettingsMessages.NumberingRuleCodeNotFound, MessageArguments.Of(("code", request.RuleCode)));
        }

        // 号段模式不锁规则行，另走一路
        if (found.AllocationMode == NumberingAllocationMode.Segment)
        {
            return await AllocateFromSegmentAsync(records, found, request, requester, cancellationToken).ConfigureAwait(false);
        }

        // 严格连续的规则不该留着号段：有就是从号段模式改回来的，剩下的号作废
        segments.Forget(found.Id);

        // 加锁：对规则行做一次不改值的更新，同一规则的并发发号在这里排队；锁持有到本事务提交
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var ruleId = found.Id;
        await unitOfWork.ConnectionFor(typeof(SysNumberingRule)).Updateable<SysNumberingRule>()
            .SetColumns(static r => r.ConcurrencyStamp == r.ConcurrencyStamp)
            .Where(r => r.Id == ruleId)
            .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        // 锁住之后重读一遍，才是别的发号都提交之后的最新流水
        if (!(await rules.FindAsync(ruleId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var rule))
        {
            return Error.NotFound(SettingsErrors.NumberingRuleNotFound, SettingsMessages.NumberingRuleCodeNotFound, MessageArguments.Of(("code", request.RuleCode)));
        }

        var fingerprint = FingerprintOf(rule, request);
        var owner = rule.OwnerTenantId;
        var key = request.IdempotencyKey;
        // 这个幂等键发过号：参数相同就重放当时的结果，不同说明键被用在了另一件事上
        var previous = await records.ListAsync(
            EntityQuery.All<SysNumberingAllocation>().Where(new Specification<SysNumberingAllocation>(a => a.OwnerTenantId == owner && a.RuleId == ruleId && a.RequestTenantId == requester && a.IdempotencyKey == key)).Page(0, 1),
            cancellationToken).ConfigureAwait(false);
        if (previous.Count > 0)
        {
            return string.Equals(previous[0].Fingerprint, fingerprint, StringComparison.Ordinal)
                ? Rebuild(previous[0], isReplay: true)
                : Error.Conflict(SettingsErrors.IdempotencyMismatch, SettingsMessages.IdempotencyMismatch, MessageArguments.Of(("key", key)));
        }

        // 停用只挡新发的号，前面的重放照常可用
        if (rule.Status != SettingStatus.Active)
        {
            return Error.Conflict(SettingsErrors.NumberingRuleDisabled, SettingsMessages.NumberingRuleDisabled, MessageArguments.Of(("code", rule.Code)));
        }

        if (!NumberingFormatter.TryResolveTimeZone(rule.TimeZoneId, out var timeZone))
        {
            return Error.Validation(SettingsErrors.TimeZoneInvalid, SettingsMessages.TimeZoneInvalid, MessageArguments.Of(("timeZone", rule.TimeZoneId)));
        }

        var now = clock.GetUtcNow();
        var local = NumberingFormatter.ToRuleTime(now, timeZone);
        var ordinal = NumberingFormatter.PeriodOrdinal(local, rule.ResetCycle);
        // 周期只前进：时钟落后的节点不能把规则拉回旧周期再发一遍
        if (ordinal < rule.CurrentPeriodOrdinal)
        {
            return Error.Conflict(SettingsErrors.NumberingClockBehind, SettingsMessages.NumberingClockBehind, MessageArguments.Of(("code", rule.Code), ("period", rule.CurrentPeriod)));
        }

        // 进入新周期，流水从头数
        if (ordinal > rule.CurrentPeriodOrdinal)
        {
            rule.CurrentValue = 0;
            rule.CurrentPeriod = NumberingFormatter.PeriodKey(local, rule.ResetCycle);
            rule.CurrentPeriodOrdinal = ordinal;
        }

        var maximum = NumberingFormatter.MaxValue(rule.SerialLength);
        // 剩下的位数装不下这一批就整批拒绝，不发一半
        if (rule.CurrentValue > maximum - request.Count)
        {
            return Error.Conflict(SettingsErrors.NumberingExhausted, SettingsMessages.NumberingExhausted, MessageArguments.Of(("code", rule.Code), ("max", maximum)));
        }

        // 推进流水并标记发过号，从此规则的格式冻结、不能删除
        var start = rule.CurrentValue + 1;
        var end = rule.CurrentValue + request.Count;
        rule.CurrentValue = end;
        rule.HasAllocated = true;
        var updated = await rules.UpdateAsync(rule, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 连同格式快照写下发号记录：它是幂等的依据，之后也靠它重建号码
        var record = new SysNumberingAllocation
        {
            Id = ids.NewId(),
            OwnerTenantId = owner,
            RuleId = rule.Id,
            RuleCode = rule.Code,
            RequestTenantId = requester,
            IdempotencyKey = key,
            Fingerprint = fingerprint,
            Count = request.Count,
            StartValue = start,
            EndValue = end,
            PeriodKey = rule.CurrentPeriod,
            PrefixSnapshot = rule.Prefix,
            SeparatorSnapshot = rule.Separator,
            DateTextSnapshot = NumberingFormatter.DateText(local, rule.DateFormat),
            SerialLengthSnapshot = rule.SerialLength,
            GeneratedAt = now,
            BusinessType = request.BusinessType,
            BusinessId = request.BusinessId,
        };
        var added = await records.AddAsync(record, cancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : Rebuild(record, isReplay: false);
    }

    /// <summary>
    /// 号段模式发号
    /// </summary>
    /// <remarks>
    /// 规则行只读不锁；本进程的号段够用即直接发，否则取下一段。发出的号连同格式快照写进发号记录（随外层事务提交）
    /// </remarks>
    /// <param name="records">发号记录仓储</param>
    /// <param name="rule">规则，没加锁读到的</param>
    /// <param name="request">发号请求</param>
    /// <param name="requester">发起调用的一侧：平台或租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>发号结果；幂等键参数不同、规则停用、时钟落后或流水用尽即失败</returns>
    private async Task<Result<NumberAllocation>> AllocateFromSegmentAsync(IRepository<SysNumberingAllocation, Guid> records, SysNumberingRule rule, NumberRequest request, string requester, CancellationToken cancellationToken)
    {
        var fingerprint = FingerprintOf(rule, request);
        var owner = rule.OwnerTenantId;
        var ruleId = rule.Id;
        var key = request.IdempotencyKey;
        // 与严格连续一样先查幂等：发过就重放，参数不同是冲突
        var previous = await records.ListAsync(
            EntityQuery.All<SysNumberingAllocation>().Where(new Specification<SysNumberingAllocation>(a => a.OwnerTenantId == owner && a.RuleId == ruleId && a.RequestTenantId == requester && a.IdempotencyKey == key)).Page(0, 1),
            cancellationToken).ConfigureAwait(false);
        if (previous.Count > 0)
        {
            return string.Equals(previous[0].Fingerprint, fingerprint, StringComparison.Ordinal)
                ? Rebuild(previous[0], isReplay: true)
                : Error.Conflict(SettingsErrors.IdempotencyMismatch, SettingsMessages.IdempotencyMismatch, MessageArguments.Of(("key", key)));
        }

        // 停用只挡新发的号，前面的重放照常可用
        if (rule.Status != SettingStatus.Active)
        {
            return Error.Conflict(SettingsErrors.NumberingRuleDisabled, SettingsMessages.NumberingRuleDisabled, MessageArguments.Of(("code", rule.Code)));
        }

        if (!NumberingFormatter.TryResolveTimeZone(rule.TimeZoneId, out var timeZone))
        {
            return Error.Validation(SettingsErrors.TimeZoneInvalid, SettingsMessages.TimeZoneInvalid, MessageArguments.Of(("timeZone", rule.TimeZoneId)));
        }

        var now = clock.GetUtcNow();
        var local = NumberingFormatter.ToRuleTime(now, timeZone);
        var ordinal = NumberingFormatter.PeriodOrdinal(local, rule.ResetCycle);
        // 周期只前进：时钟落后的节点不能回到旧周期发号
        if (ordinal < rule.CurrentPeriodOrdinal)
        {
            return Error.Conflict(SettingsErrors.NumberingClockBehind, SettingsMessages.NumberingClockBehind, MessageArguments.Of(("code", rule.Code), ("period", rule.CurrentPeriod)));
        }

        // 同一规则在本进程里排队发号：号段在内存里，锁的是进程内的门，不是规则行
        var segment = segments.For(ruleId);
        long start;
        string periodKey;
        await segment.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // 还没取过、换了周期、规则被往回重置或剩下的不够，都另取一段，旧号段里没发的号跳过
            if (!segment.CanServe(ordinal, rule.CurrentPeriodOrdinal, rule.CurrentValue, request.Count)
                && !await IsCurrentAsync(segment, ruleId, ordinal, request.Count, cancellationToken).ConfigureAwait(false))
            {
                var taken = await TakeSegmentAsync(ruleId, request.Count, ordinal, local, cancellationToken).ConfigureAwait(false);
                if (!taken.TryGetValue(out var range))
                {
                    return taken.Error!;
                }

                segment.HasRange = true;
                segment.PeriodOrdinal = ordinal;
                segment.PeriodKey = range.PeriodKey;
                segment.Next = range.Start;
                segment.End = range.End;
            }

            // 从号段里划走这次要的个数
            start = segment.Next;
            segment.Next += request.Count;
            periodKey = segment.PeriodKey;
        }
        finally
        {
            segment.Gate.Release();
        }

        // 发号记录随外层的独立事务提交；没提交成，划走的号就此跳过
        var record = new SysNumberingAllocation
        {
            Id = ids.NewId(),
            OwnerTenantId = owner,
            RuleId = ruleId,
            RuleCode = rule.Code,
            RequestTenantId = requester,
            IdempotencyKey = key,
            Fingerprint = fingerprint,
            Count = request.Count,
            StartValue = start,
            EndValue = start + request.Count - 1,
            PeriodKey = periodKey,
            PrefixSnapshot = rule.Prefix,
            SeparatorSnapshot = rule.Separator,
            DateTextSnapshot = NumberingFormatter.DateText(local, rule.DateFormat),
            SerialLengthSnapshot = rule.SerialLength,
            GeneratedAt = now,
            BusinessType = request.BusinessType,
            BusinessId = request.BusinessId,
        };
        var added = await records.AddAsync(record, cancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : Rebuild(record, isReplay: false);
    }

    /// <summary>
    /// 按规则行的最新值再判一次号段还能不能发
    /// </summary>
    /// <remarks>
    /// 调用方手里的规则行是进门之前读的：排队时前一个请求刚取过段，拿旧的当前值去比会误判成被往回重置，各取一整段
    /// </remarks>
    /// <param name="segment">号段，调用方持有它的门</param>
    /// <param name="ruleId">规则主键</param>
    /// <param name="ordinal">当前周期序号</param>
    /// <param name="count">要的数量</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>能发为真；规则已被删除为假</returns>
    private async Task<bool> IsCurrentAsync(NumberSegment segment, Guid ruleId, long ordinal, int count, CancellationToken cancellationToken)
    {
        // 号段自己就不够，读了也没用
        if (!segment.Covers(ordinal, count))
        {
            return false;
        }

        var latest = await StoreScope.ReadPrimaryAsync(scopes, async (services, token) => await services.GetRequiredService<IRepository<SysNumberingRule, Guid>>().FindAsync(ruleId, token).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        return latest.TryGetValue(out var rule) && segment.CanServe(ordinal, rule.CurrentPeriodOrdinal, rule.CurrentValue, count);
    }

    /// <summary>
    /// 从规则行取下一段号
    /// </summary>
    /// <remarks>
    /// 独立事务：锁规则行、翻转周期（只前进）、把当前值推到段尾后提交，外层失败也不回收；一段取规则的号段大小与这次要的数量中较大的，到流水上限为止
    /// </remarks>
    /// <param name="ruleId">规则主键</param>
    /// <param name="count">这次要的数量</param>
    /// <param name="ordinal">当前周期序号</param>
    /// <param name="local">规则时区的当地时间</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>号段的起止与周期键；规则没了、时钟落后或流水用尽即失败</returns>
    private async Task<Result<(long Start, long End, string PeriodKey)>> TakeSegmentAsync(Guid ruleId, int count, long ordinal, DateTimeOffset local, CancellationToken cancellationToken)
    {
        (long Start, long End, string PeriodKey) taken = default;
        // 另开一个事务取段并立即提交，规则行只锁这一小会儿
        var outcome = await StoreScope.WriteAsync(scopes, async (services, token) =>
        {
            var rules = services.GetRequiredService<IRepository<SysNumberingRule, Guid>>();
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(token).ConfigureAwait(false);
            // 不改值的更新只为锁住规则行，锁住之后重读拿最新的流水
            await unitOfWork.ConnectionFor(typeof(SysNumberingRule)).Updateable<SysNumberingRule>()
                .SetColumns(static r => r.ConcurrencyStamp == r.ConcurrencyStamp)
                .Where(r => r.Id == ruleId)
                .ExecuteCommandAsync(token).ConfigureAwait(false);
            if (!(await rules.FindAsync(ruleId, token).ConfigureAwait(false)).TryGetValue(out var rule))
            {
                return Error.NotFound(SettingsErrors.NumberingRuleNotFound, SettingsMessages.NumberingRuleNotFound, MessageArguments.Of(("id", ruleId)));
            }

            // 锁住后周期再判一次：别的进程可能刚把规则翻到下个周期
            if (ordinal < rule.CurrentPeriodOrdinal)
            {
                return Error.Conflict(SettingsErrors.NumberingClockBehind, SettingsMessages.NumberingClockBehind, MessageArguments.Of(("code", rule.Code), ("period", rule.CurrentPeriod)));
            }

            // 进入新周期，流水从头数
            if (ordinal > rule.CurrentPeriodOrdinal)
            {
                rule.CurrentValue = 0;
                rule.CurrentPeriod = NumberingFormatter.PeriodKey(local, rule.ResetCycle);
                rule.CurrentPeriodOrdinal = ordinal;
            }

            var maximum = NumberingFormatter.MaxValue(rule.SerialLength);
            // 剩下的连这次要的都不够才算用尽；够这次、不够整段就取到上限为止
            if (rule.CurrentValue > maximum - count)
            {
                return Error.Conflict(SettingsErrors.NumberingExhausted, SettingsMessages.NumberingExhausted, MessageArguments.Of(("code", rule.Code), ("max", maximum)));
            }

            // 先把当前值推到段尾再发：进程中途退出，没发完的号跳过，不会有别的进程重发
            var start = rule.CurrentValue + 1;
            var end = Math.Min(rule.CurrentValue + Math.Max(rule.SegmentSize, count), maximum);
            rule.CurrentValue = end;
            rule.HasAllocated = true;
            var updated = await rules.UpdateAsync(rule, token).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                return updated.Error!;
            }

            taken = (start, end, rule.CurrentPeriod);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        return outcome.IsFailure ? outcome.Error! : taken;
    }

    /// <summary>
    /// 按请求的范围找规则
    /// </summary>
    /// <param name="rules">规则仓储</param>
    /// <param name="request">发号请求</param>
    /// <param name="requester">发起调用的一侧：平台或租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>找到的规则；没有或租户用不了即无值</returns>
    private static async Task<Maybe<SysNumberingRule>> ResolveAsync(IRepository<SysNumberingRule, Guid> rules, NumberRequest request, string requester, CancellationToken cancellationToken)
    {
        var code = request.RuleCode;
        // 找一侧自己的规则，不看是否停用
        async Task<Maybe<SysNumberingRule>> FindAsync(string owner)
        {
            var rows = await rules.ListAsync(EntityQuery.All<SysNumberingRule>().Where(new Specification<SysNumberingRule>(r => r.OwnerTenantId == owner && r.Code == code)).Page(0, 1), cancellationToken).ConfigureAwait(false);
            return rows.Count == 0 ? Maybe.None<SysNumberingRule>() : Maybe.Some(rows[0]);
        }

        // 找平台规则；租户来用时，没开放给租户的当作没有
        async Task<Maybe<SysNumberingRule>> FindPlatformAsync(bool forTenant)
        {
            var found = await FindAsync(TenantIds.Platform).ConfigureAwait(false);
            return found.TryGetValue(out var rule) && (!forTenant || rule.AllowTenantUse) ? found : Maybe.None<SysNumberingRule>();
        }

        // 平台主体不论范围都只用平台规则
        if (SettingsScope.IsPlatform(requester))
        {
            return await FindPlatformAsync(forTenant: false).ConfigureAwait(false);
        }

        // 租户按范围找；没指定时先用自己的，没有再用平台开放的
        return request.Scope switch
        {
            NumberingScope.Tenant => await FindAsync(requester).ConfigureAwait(false),
            NumberingScope.Platform => await FindPlatformAsync(forTenant: true).ConfigureAwait(false),
            _ => (await FindAsync(requester).ConfigureAwait(false)) is { HasValue: true } own ? own : await FindPlatformAsync(forTenant: true).ConfigureAwait(false),
        };
    }
}
