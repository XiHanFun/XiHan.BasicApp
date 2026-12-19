// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.Framework.Caching.Abstractions.RateLimiting;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Middleware;

/// <summary>
/// 开放接口凭证的调用额度（Authorize 阶段开头）
/// </summary>
/// <remarks>
/// 只管验签通过的签名调用（<see cref="ApiCredentialInvocationExtensions.FindApiCredential"/>）：凭证单独设了额度就按它，否则按系统参数 <see cref="ApiCredentialRateLimitSettings.ConfigKey"/> 的缺省额度（这时租户已解析，读得到租户的覆盖）
/// 用框架的分区限流存储按凭证计数（GCRA，多实例共用）；超出即 <c>KERNEL_UNAVAILABLE_002</c>，HTTP 429 带 <c>Retry-After</c>，与框架的限流同码
/// 放在授权之前：额度管的是这个凭证能多频繁地调用，没有权限的调用同样占额度，免得被拿来探测权限
/// </remarks>
/// <param name="store">分区限流存储</param>
public sealed class ApiCredentialRateLimitMiddleware(IRateLimitStore store) : IPipelineMiddleware
{
    /// <inheritdoc />
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        // 没有验签通过的凭证就不是签名调用，与额度无关，直接放行
        if (!context.FindApiCredential().TryGetValue(out var call) || !context.FindOperation().TryGetValue(out var operation))
        {
            await nextStep(context).ConfigureAwait(false);
            return;
        }

        // 凭证单独设的额度优先；没设才读系统参数的缺省额度，参数写坏了让调用失败，不当成不限
        var limit = call.RateLimit;
        if (limit is null)
        {
            var configured = await ApiCredentialRateLimitSettings.ReadAsync(context).ConfigureAwait(false);
            if (!configured.TryGetValue(out var fallback))
            {
                context.SetOutcome(configured.Error!);
                return;
            }

            limit = fallback;
        }

        // 占用一次额度；占不到就此返回，后面的授权与业务都不执行
        if (!limit.IsUnlimited)
        {
            var decision = await store.AcquireAsync(PartitionOf(call), new RateLimit(limit.Permits, TimeSpan.FromSeconds(limit.PeriodSeconds)), 1, context.CancellationToken).ConfigureAwait(false);
            if (!decision.IsAllowed)
            {
                context.SetOutcome(decision.ToError(operation.Id));
                return;
            }
        }

        await nextStep(context).ConfigureAwait(false);
    }

    /// <summary>
    /// 凭证的限流分区
    /// </summary>
    /// <remarks>
    /// 只按凭证分：同一个凭证换了额度沿用同一个分区，新额度从下一次判定起生效
    /// </remarks>
    /// <param name="call">本次调用的凭证</param>
    /// <returns>分区键</returns>
    private static CacheKey PartitionOf(ApiCredentialCall call) => new($"basicapp:openplatform:api-credential:{call.CredentialId:N}");
}
