// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Domain.Services;

/// <summary>
/// 编号规则的查找与维护规则
/// </summary>
/// <remarks>
/// 租户看得见自己的规则与供租户使用的平台规则，只能改自己的；编码在所属一侧内唯一
/// </remarks>
/// <param name="rules">规则仓储</param>
/// <param name="allocations">发号记录仓储</param>
public sealed class NumberingRuleService(IRepository<SysNumberingRule, Guid> rules, IRepository<SysNumberingAllocation, Guid> allocations)
{
    /// <summary>
    /// 这条规则对这一侧是否可见
    /// </summary>
    /// <remarks>
    /// 可见的有：自己的；平台主体看平台的；租户看供租户使用的平台规则
    /// </remarks>
    /// <param name="rule">编号规则</param>
    /// <param name="owner">查看的一侧：平台或租户 ID</param>
    /// <returns>看得见为真</returns>
    public static bool IsVisible(SysNumberingRule rule, string owner)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return SettingsScope.IsOwnedBy(rule, owner) || (TenantIds.IsPlatform(rule.OwnerTenantId) && rule.AllowTenantUse);
    }

    /// <summary>
    /// 按主键找这一侧可见的规则
    /// </summary>
    /// <param name="id">规则主键</param>
    /// <param name="owner">查看的一侧：平台或租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>找到的规则；不存在或这一侧看不见即无值</returns>
    public async Task<Maybe<SysNumberingRule>> FindVisibleAsync(Guid id, string owner, CancellationToken cancellationToken)
    {
        var found = await rules.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var rule) && IsVisible(rule, owner) ? Maybe.Some(rule) : Maybe.None<SysNumberingRule>();
    }

    /// <summary>
    /// 编码在这一侧是否已被占用
    /// </summary>
    /// <param name="code">规则编码</param>
    /// <param name="owner">所属一侧：平台或租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已被占用为真</returns>
    public async Task<bool> IsCodeTakenAsync(string code, string owner, CancellationToken cancellationToken)
        => await rules.CountAsync(EntityQuery.All<SysNumberingRule>().Where(new Specification<SysNumberingRule>(r => r.OwnerTenantId == owner && r.Code == code)), cancellationToken).ConfigureAwait(false) > 0;

    /// <summary>
    /// 取某个周期里已发出的最大流水值
    /// </summary>
    /// <param name="ruleId">规则主键</param>
    /// <param name="periodKey">周期键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>最大流水值；没发过为 0</returns>
    public async Task<long> MaxIssuedAsync(Guid ruleId, string periodKey, CancellationToken cancellationToken)
    {
        var rows = await allocations.ListAsync(
            EntityQuery.All<SysNumberingAllocation>().Where(new Specification<SysNumberingAllocation>(a => a.RuleId == ruleId && a.PeriodKey == periodKey)).OrderBy(static a => a.EndValue, descending: true).Page(0, 1),
            cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? 0 : rows[0].EndValue;
    }

    /// <summary>
    /// 校验流水位数装得下已经保留的流水值（重置可能把当前值推到一个大数）
    /// </summary>
    /// <param name="reserved">已经保留的流水值</param>
    /// <param name="serialLength">流水位数</param>
    /// <returns>装得下即成功，否则 <c>SETTINGS_VALIDATION_007</c></returns>
    public static Result CheckCapacity(long reserved, int serialLength)
        => reserved <= NumberingFormatter.MaxValue(serialLength)
            ? Result.Success()
            : Error.Validation(SettingsErrors.NumberingCapacity, SettingsMessages.NumberingCapacity, MessageArguments.Of(("value", reserved), ("length", serialLength)));
}
