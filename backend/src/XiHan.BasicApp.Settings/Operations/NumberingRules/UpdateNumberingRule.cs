// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Operations.NumberingRules;

/// <summary>
/// 修改编号规则
/// </summary>
/// <remarks>
/// <c>PUT /api/numbering-rules/{id}</c>。只能改本侧的（另一侧 <c>SETTINGS_DENIED_001</c>）
/// 发过号后格式（前缀、分隔符、日期格式、流水位数、重置周期、时区）冻结，改了即 <c>SETTINGS_CONFLICT_009</c>；
/// 没发过号时可以改，重置过的起始值在它那个周期过去之前一直保留：改周期或时区后，下一个号仍从它开始，再进入新周期才从 1 起算；
/// 流水位数要装得下已保留的流水值（重置可能先推过）。并发发号改过规则行时并发戳不符，整笔失败
/// </remarks>
/// <param name="rules">规则仓储</param>
/// <param name="clock">时间源</param>
[Operation(Id, Expose = Expose.Http, Permission = SettingsPermissions.NumberingRulesUpdate)]
public sealed class UpdateNumberingRule(IRepository<SysNumberingRule, Guid> rules, TimeProvider clock) : IOperation<UpdateNumberingRuleRequest, NumberingRuleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "numbering-rules.update";

    /// <inheritdoc />
    public async ValueTask<Result<NumberingRuleResponse>> HandleAsync(UpdateNumberingRuleRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        // 看不见的当作不存在；看得见却不归自己（租户看平台的）只能读
        if (!(await rules.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var rule) || !NumberingRuleService.IsVisible(rule, owner))
        {
            return Error.NotFound(SettingsErrors.NumberingRuleNotFound, SettingsMessages.NumberingRuleNotFound, MessageArguments.Of(("id", request.Id)));
        }

        if (!SettingsScope.IsOwnedBy(rule, owner))
        {
            return Error.Denied(SettingsErrors.OtherSide, SettingsMessages.OtherSide, MessageArguments.Of(("id", request.Id), ("name", rule.Code)));
        }

        var prefix = string.IsNullOrEmpty(request.Prefix) ? null : request.Prefix;
        var separator = request.Separator ?? string.Empty;
        var timeZoneId = request.TimeZoneId.Trim();
        // 影响号码样子与周期的字段有没有变，变了才走下面的核对
        var formatChanged = !string.Equals(prefix, rule.Prefix, StringComparison.Ordinal)
            || !string.Equals(separator, rule.Separator, StringComparison.Ordinal)
            || request.DateFormat != rule.DateFormat
            || request.SerialLength != rule.SerialLength
            || request.ResetCycle != rule.ResetCycle
            || !string.Equals(timeZoneId, rule.TimeZoneId, StringComparison.Ordinal);
        if (formatChanged)
        {
            // 发过号格式就冻结，只能改名称、状态、发号方式这些
            if (rule.HasAllocated)
            {
                return Error.Conflict(SettingsErrors.NumberingRuleFrozen, SettingsMessages.NumberingRuleFrozen, MessageArguments.Of(("code", rule.Code)));
            }

            var valid = NumberingFormatter.Validate(request.DateFormat, request.ResetCycle, timeZoneId);
            if (valid.IsFailure)
            {
                return valid.Error!;
            }

            // 没发过号也可能已被重置推到一个大数，新位数要装得下它
            var capacity = NumberingRuleService.CheckCapacity(rule.CurrentValue, request.SerialLength);
            if (capacity.IsFailure)
            {
                return capacity.Error!;
            }

            // 周期的算法变了，旧序号不能再拿来比先后，按新算法重定基线
            if (request.ResetCycle != rule.ResetCycle || !string.Equals(timeZoneId, rule.TimeZoneId, StringComparison.Ordinal))
            {
                Rebase(rule, request.ResetCycle, timeZoneId, clock.GetUtcNow());
            }

            rule.Prefix = prefix;
            rule.Separator = separator;
            rule.DateFormat = request.DateFormat;
            rule.SerialLength = request.SerialLength;
            rule.ResetCycle = request.ResetCycle;
            rule.TimeZoneId = timeZoneId;
        }

        rule.Name = request.Name.Trim();
        rule.AllowTenantUse = TenantIds.IsPlatform(owner) && request.AllowTenantUse;
        rule.Order = request.Order;
        rule.Description = Texts.Trimmed(request.Description);
        rule.Status = request.Status;
        rule.AllocationMode = request.AllocationMode;
        rule.SegmentSize = request.SegmentSize;
        var updated = await rules.UpdateAsync(rule, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : NumberingRuleResponse.From(rule);
    }

    /// <summary>
    /// 没发过号的规则换周期或时区时，重定周期基线
    /// </summary>
    /// <remarks>
    /// 要在规则写上新的周期与时区之前调用：重置的值还作不作数，按原来的周期与时区判断
    /// </remarks>
    /// <param name="rule">规则，周期与时区还是原来的</param>
    /// <param name="resetCycle">新的重置周期</param>
    /// <param name="timeZoneId">新的时区，已经核对过解析得了</param>
    /// <param name="now">此刻（UTC）</param>
    private static void Rebase(SysNumberingRule rule, NumberingResetCycle resetCycle, string timeZoneId, DateTimeOffset now)
    {
        // 重置过、且重置时的那个周期还没过去：起始值留着，基线换成新算法下的当前周期，下次发号就不会当成新周期清零
        if (rule.CurrentValue > 0
            && NumberingFormatter.TryResolveTimeZone(rule.TimeZoneId, out var before)
            && NumberingFormatter.PeriodOrdinal(NumberingFormatter.ToRuleTime(now, before), rule.ResetCycle) <= rule.CurrentPeriodOrdinal
            && NumberingFormatter.TryResolveTimeZone(timeZoneId, out var after))
        {
            var local = NumberingFormatter.ToRuleTime(now, after);
            rule.CurrentPeriod = NumberingFormatter.PeriodKey(local, resetCycle);
            rule.CurrentPeriodOrdinal = NumberingFormatter.PeriodOrdinal(local, resetCycle);
            return;
        }

        // 没重置过，或重置的那个周期已经过去（不改规则下次也会从 1 起算）：清掉基线，下次发号从 1 起算
        rule.CurrentPeriod = string.Empty;
        rule.CurrentPeriodOrdinal = SysNumberingRule.NoPeriodBaseline;
    }
}
