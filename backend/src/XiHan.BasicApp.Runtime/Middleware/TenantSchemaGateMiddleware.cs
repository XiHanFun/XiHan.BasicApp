// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Runtime.Schema;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.Middleware;

/// <summary>
/// 独立库还不能用的租户，调用一律暂不可用
/// </summary>
/// <remarks>
/// Tenant 阶段、租户解析之后，两种情况都是 503，不让业务在空库或旧结构上读写：
/// 配了独立库还没初始化就绪（<see cref="TenantSchemas.IsPending"/>）即 <see cref="RuntimeErrors.TenantDatabaseNotReady"/>；
/// 独立库在 <see cref="SchemaHealth"/> 里即 <see cref="RuntimeErrors.TenantSchemaUnavailable"/>
/// 平台一侧的调用不受影响，管理员照常初始化这个租户的库，或在维护页里预览与重试它的升级
/// </remarks>
/// <param name="tenants">租户目录</param>
/// <param name="health">不可用的租户独立库</param>
public sealed class TenantSchemaGateMiddleware(ITenantStore tenants, SchemaHealth health) : IPipelineMiddleware
{
    /// <inheritdoc />
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        if (context.GetSecurity().Tenant?.Id is { } tenant)
        {
            // 租户解析刚读过目录，这里读的是目录缓存
            var found = await tenants.FindAsync(tenant, context.CancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var entry))
            {
                context.SetOutcome(found.Error!);
                return;
            }

            if (entry.TryGetValue(out var info) && TenantSchemas.IsPending(info))
            {
                context.SetOutcome(Error.Unavailable(RuntimeErrors.TenantDatabaseNotReady, RuntimeMessages.TenantDatabaseNotReady, MessageArguments.Of(("tenant", tenant))));
                return;
            }

            if (health.IsUnavailable(tenant))
            {
                context.SetOutcome(Error.Unavailable(RuntimeErrors.TenantSchemaUnavailable, RuntimeMessages.TenantSchemaUnavailable, MessageArguments.Of(("tenant", tenant))));
                return;
            }
        }

        await nextStep(context).ConfigureAwait(false);
    }
}
