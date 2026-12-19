// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.MultiTenancy;

/// <summary>
/// 以指定租户发起一次独立调用
/// </summary>
/// <remarks>
/// 走完整内核管道：租户解析与校验、工作单元按该租户打开
/// 平台侧的种子、到期处理、日志清理等要写租户库实体时用它，不在同一上下文里切换租户（方案 5.5）
/// </remarks>
public interface ITenantScopeRunner
{
    /// <summary>
    /// 为 <paramref name="tenantId"/> 开一次独立调用并执行 <paramref name="action"/>
    /// </summary>
    /// <remarks>
    /// <paramref name="tenantId"/> 为 <see cref="TenantIds.Platform"/> 即平台一侧的调用（不带租户）
    /// </remarks>
    /// <param name="tenantId">租户 ID，平台一侧为 <see cref="TenantIds.Platform"/></param>
    /// <param name="action">在这次新调用里执行的动作，返回失败即整次回滚</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>调用的结果；调用失败（租户不存在、已停用、动作返回失败）即回滚并返回该失败</returns>
    Task<Result> RunAsync(string tenantId, Func<InvocationContext, ValueTask<Result>> action, CancellationToken cancellationToken);
}
