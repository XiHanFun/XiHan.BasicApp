// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Caching.Abstractions.RateLimiting;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Conditions;

namespace XiHan.BasicApp.Access.Middleware;

/// <summary>
/// 访问策略的判定（Tenant 阶段）
/// </summary>
/// <remarks>
/// 排在租户解析之后：认证与租户都已知
/// 先求平台层（管全部调用），平台层拦下即不看租户层；
/// 再求已登录租户调用的租户层。层内有放行命中即不拒绝，否则第一条命中的拒绝策略拦下（403 <c>ACCESS_DENIED_004</c>）
/// 每条命中都记一条条件命中（平台层的落在平台一侧），时机按策略引用的属性推出认证前 / 认证后
/// 认证在 Tenant 阶段之前，策略只有这一个中间件，认证失败的调用不经过策略。判定本身出错时放行并记警告
/// 策略之前先看登录失败自动封禁（<see cref="LoginBans"/>）：来源地址封禁中即 503 <c>ACCESS_UNAVAILABLE_001</c>（带重试秒数），记一条编码 <c>login-auto-ban</c> 的命中
/// 平台层有放行命中时在调用上下文里留标记（<see cref="PlatformAllowedKey"/>），这次调用的认证失败不计入封禁
/// 限流动作不参与放行与拒绝的取舍：没被拦下的调用再逐条按命中的限流策略计数（按 IP、用户或凭证分区，框架的分区限流存储，多实例共用），超出即 <c>KERNEL_UNAVAILABLE_002</c>（HTTP 429 带 <c>Retry-After</c>），这条命中记为拦截；分区取不到值（匿名调用按用户分、不是签名调用按凭证分）的不计数
/// 只管外部协议（HTTP、gRPC、MCP）：作业、消息处理、工作流与命令行是应用自己发起的调用，没有来源的内部调用（AI 工具等）在已经求值过的外部调用之内。不能按「没有地址」判：HTTP 请求的地址可能为空（Unix 套接字）
/// </remarks>
/// <param name="policies">策略缓存</param>
/// <param name="evaluator">策略求值</param>
/// <param name="bans">登录失败自动封禁</param>
/// <param name="options">授权包配置</param>
/// <param name="security">安全配置（角色声明名）</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
/// <param name="rateLimits">分区限流存储</param>
public sealed partial class AccessPolicyMiddleware(AccessPolicies policies, AccessPolicyEvaluator evaluator, LoginBans bans, AccessOptions options, SecurityOptions security, TimeProvider clock, ILogger<AccessPolicyMiddleware> logger, IRateLimitStore rateLimits) : IPipelineMiddleware
{
    /// <summary>
    /// 自动封禁命中的编码
    /// </summary>
    public const string AutoBanCode = "login-auto-ban";

    /// <summary>
    /// 调用上下文里「平台层放行了这次调用」的标记键
    /// </summary>
    public static readonly object PlatformAllowedKey = new();

    /// <inheritdoc />
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        // 来源地址封禁中：不再看策略，记一条命中后直接拒绝，带上还要等几秒
        if (await BannedSecondsAsync(context).ConfigureAwait(false) is { } retryAfter)
        {
            context.AddAuditLog(new ConditionHitLogEntry(ConditionHitSource.AccessPolicy, AutoBanCode)
            {
                TenantId = TenantIds.Platform,
                Action = ConditionHitAction.Deny,
                Phase = ConditionHitPhase.BeforeAuthentication,
                IsBlocked = true,
            });
            context.SetOutcome(Error.Unavailable(AccessErrors.LoginBanned, AccessMessages.LoginBanned, MessageArguments.Of(("retryAfter", retryAfter))));
            return;
        }

        // 没启用策略，或不是外部协议进来的调用：不判定
        if (!options.AccessPolicyEnabled || !IsExternal(context))
        {
            await nextStep(context).ConfigureAwait(false);
            return;
        }

        AccessPolicyView? blockedBy;
        var limited = new List<RateLimitHit>();
        try
        {
            blockedBy = await DecideAsync(context, limited).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // 求值本身出错不能把所有调用都挡下：记警告后放行
            LogEvaluationFailed(logger, exception);
            blockedBy = null;
        }

        if (blockedBy is not null)
        {
            context.SetOutcome(Error.Denied(AccessErrors.PolicyDenied, AccessMessages.PolicyDenied));
            return;
        }

        // 没被拒绝的调用再按命中的限流策略计数，超出即拦下
        if (await ThrottleAsync(context, limited).ConfigureAwait(false) is { } throttled)
        {
            context.SetOutcome(throttled);
            return;
        }

        await nextStep(context).ConfigureAwait(false);
    }

    /// <summary>
    /// 逐条按命中的限流策略计数
    /// </summary>
    /// <remarks>
    /// 第一条超出的即拦下，后面的不再计数也不记命中；计数本身出错（限流存储不可达）时放行这一条并记警告，与策略求值出错同一处理
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="limited">命中的限流策略</param>
    /// <returns>拦下时的错误；放行为 <see langword="null"/></returns>
    private async Task<Error?> ThrottleAsync(InvocationContext context, List<RateLimitHit> limited)
    {
        foreach (var (hit, request, tenantId) in limited)
        {
            var limit = hit.Policy.RateLimit;
            var value = limit is null ? null : PartitionValueOf(context, limit.PartitionBy);
            var blocked = false;
            Error? error = null;
            // 取不到分区值的不计数，只记命中
            if (limit is not null && value is not null)
            {
                try
                {
                    // 每条策略、每种分区方式、每个取值各计各的
                    var key = new CacheKey($"basicapp:access:policy-limit:{hit.Policy.Id:N}:{(int)limit.PartitionBy}:{value}");
                    var decision = await rateLimits.AcquireAsync(key, new RateLimit(limit.Permits, TimeSpan.FromSeconds(limit.PeriodSeconds)), 1, context.CancellationToken).ConfigureAwait(false);
                    if (!decision.IsAllowed)
                    {
                        blocked = true;
                        error = decision.ToError(context.FindOperation().Match(static o => o.Id, static () => "access.policy"));
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // 计数出错时放行这一条，接着看下一条
                    LogEvaluationFailed(logger, exception);
                }
            }

            context.AddAuditLog(HitEntry(hit, request, tenantId, blocked));
            if (error is not null)
            {
                return error;
            }
        }

        return null;
    }

    /// <summary>
    /// 限流分区的取值
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="partition">按什么分区</param>
    /// <returns>取不到（没有地址、匿名、不是签名调用）为 <see langword="null"/></returns>
    private static string? PartitionValueOf(InvocationContext context, AccessPolicyRateLimitPartition partition) => partition switch
    {
        AccessPolicyRateLimitPartition.Address => context.FindOrigin().TryGetValue(out var origin) && !string.IsNullOrWhiteSpace(origin.RemoteAddress) ? origin.RemoteAddress : null,
        AccessPolicyRateLimitPartition.Principal => context.GetSecurity().Principal is { IsAuthenticated: true } principal ? principal.Id : null,
        AccessPolicyRateLimitPartition.Credential => context.FindApiCredential().TryGetValue(out var call) ? call.CredentialId.ToString("N") : null,
        _ => null,
    };

    /// <summary>
    /// 是不是从外部协议进来的调用
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>HTTP、gRPC 或 MCP 为真；没有来源的内部调用与作业等为假</returns>
    private static bool IsExternal(InvocationContext context)
        => context.FindOrigin().TryGetValue(out var origin) && origin.Protocol is InvocationProtocols.Http or InvocationProtocols.Grpc or InvocationProtocols.Mcp;

    /// <summary>
    /// 求平台层与租户层，给出拦下调用的策略
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="limited">命中的限流策略，补进来留给调用方计数</param>
    /// <returns>拦下这次调用的拒绝策略，没有即不拦</returns>
    private async Task<AccessPolicyView?> DecideAsync(InvocationContext context, List<RateLimitHit> limited)
    {
        var cancellationToken = context.CancellationToken;
        var now = clock.GetUtcNow();
        var request = AccessRequests.Current(context, security, now);
        IConditionAttributeSource? source = null;

        // 先求平台层：它管全部外部调用，拦下即不看租户层
        var platform = await policies.OfAsync(TenantIds.Platform, cancellationToken).ConfigureAwait(false);
        if (platform.Count > 0)
        {
            source = ConditionAttributeSource.Create(request, context.Services, options);
            var layer = await evaluator.EvaluateAsync(platform, source, now, platform: true, cancellationToken).ConfigureAwait(false);
            Record(context, layer, request, TenantIds.Platform, limited);
            if (layer.BlockedBy is not null)
            {
                return layer.BlockedBy;
            }

            // 平台层放行过的来源，这次调用的认证失败不计入自动封禁
            if (layer.Allowed)
            {
                context.Items[PlatformAllowedKey] = true;
            }
        }

        // 租户层只管已登录的租户调用
        var owner = RoleService.OwnerOf(context);
        if (!context.GetSecurity().Principal.IsAuthenticated || string.Equals(owner, TenantIds.Platform, StringComparison.Ordinal))
        {
            return null;
        }

        var own = await policies.OfAsync(owner, cancellationToken).ConfigureAwait(false);
        if (own.Count == 0)
        {
            return null;
        }

        // 两层共用一份属性来源，取过的属性不重复取
        source ??= ConditionAttributeSource.Create(request, context.Services, options);
        var tenantLayer = await evaluator.EvaluateAsync(own, source, now, platform: false, cancellationToken).ConfigureAwait(false);
        Record(context, tenantLayer, request, null, limited);
        return tenantLayer.BlockedBy;
    }

    /// <summary>
    /// 来源地址封禁中时还剩几秒
    /// </summary>
    /// <remarks>
    /// 内部调用没有地址，不查。查不了（缓存故障）时放行并记警告
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>剩余秒数，至少为 1；没封为空</returns>
    private async Task<int?> BannedSecondsAsync(InvocationContext context)
    {
        if (!context.FindOrigin().TryGetValue(out var origin) || string.IsNullOrWhiteSpace(origin.RemoteAddress))
        {
            return null;
        }

        try
        {
            return await bans.BannedUntilAsync(origin.RemoteAddress, context.CancellationToken).ConfigureAwait(false) is { } until
                ? (int)Math.Max(1, Math.Ceiling((until - clock.GetUtcNow()).TotalSeconds))
                : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogEvaluationFailed(logger, exception);
            return null;
        }
    }

    /// <summary>
    /// 记下一层里命中的策略
    /// </summary>
    /// <remarks>
    /// 只有与拦截策略同层的拒绝记为拦截。限流命中留到计数之后再记，那时才知道拦没拦下
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="layer">这一层的判定</param>
    /// <param name="request">请求事实</param>
    /// <param name="tenantId">命中记在哪一侧；为空即调用所在的一侧</param>
    /// <param name="limited">命中的限流策略，补进来留到计数之后再记</param>
    private static void Record(InvocationContext context, AccessPolicyLayer layer, ConditionRequest request, string? tenantId, List<RateLimitHit> limited)
    {
        foreach (var hit in layer.Hits)
        {
            if (hit.Policy.Action == AccessPolicyAction.RateLimit)
            {
                limited.Add(new RateLimitHit(hit, request, tenantId));
                continue;
            }

            context.AddAuditLog(HitEntry(hit, request, tenantId, layer.BlockedBy is not null && hit.Policy.Action == AccessPolicyAction.Deny));
        }
    }

    /// <summary>
    /// 一条命中的日志
    /// </summary>
    /// <param name="hit">命中的策略与时机</param>
    /// <param name="request">请求事实（取权限码）</param>
    /// <param name="tenantId">命中记在哪一侧；为空即调用所在的一侧</param>
    /// <param name="blocked">是不是它拦下了这次调用</param>
    /// <returns>条件命中日志</returns>
    private static ConditionHitLogEntry HitEntry(AccessPolicyHit hit, ConditionRequest request, string? tenantId, bool blocked)
        => new(ConditionHitSource.AccessPolicy, hit.Policy.Code)
        {
            TenantId = tenantId,
            PolicyId = hit.Policy.Id,
            PolicyName = hit.Policy.Name,
            Action = ActionOf(hit.Policy.Action),
            Phase = hit.Phase,
            IsBlocked = blocked,
            PermissionCodes = request.PermissionCodes,
        };

    /// <summary>
    /// 一条命中的限流策略与求值时的请求、所在一侧
    /// </summary>
    /// <param name="Hit">命中的策略与时机</param>
    /// <param name="Request">求值时的请求事实</param>
    /// <param name="TenantId">命中记在哪一侧；为空即调用所在的一侧</param>
    private sealed record RateLimitHit(AccessPolicyHit Hit, ConditionRequest Request, string? TenantId);

    /// <summary>
    /// 策略动作换成命中记录的动作
    /// </summary>
    /// <param name="action">策略动作</param>
    /// <returns>命中记录的动作</returns>
    public static ConditionHitAction ActionOf(AccessPolicyAction action) => action switch
    {
        AccessPolicyAction.Deny => ConditionHitAction.Deny,
        AccessPolicyAction.Allow => ConditionHitAction.Allow,
        AccessPolicyAction.RateLimit => ConditionHitAction.RateLimit,
        _ => ConditionHitAction.LogOnly,
    };

    /// <summary>
    /// 记警告：访问策略的判定、计数或封禁查询出错
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Access policy evaluation failed; the call is let through.")]
    private static partial void LogEvaluationFailed(ILogger logger, Exception exception);
}
