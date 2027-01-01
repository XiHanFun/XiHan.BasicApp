// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 调用上下文 → 判定用的请求事实（权限条件与访问策略共用）
/// </summary>
/// <remarks>
/// HTTP 的请求目标是「方法 路径」，其他协议只有目标（gRPC 方法全名、MCP 工具名等）；
/// 客户端类型：验签通过的开放接口调用为 <c>openapi</c>，未登录为 <c>anonymous</c>，其余为调用协议
/// </remarks>
public static class AccessRequests
{
    /// <summary>
    /// 组装
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="roleIds">此刻持有的角色（访问策略取令牌声明，权限条件取判定所用的角色）</param>
    /// <param name="permissionCodes">本次调用要求的权限码</param>
    /// <param name="operationId">操作 ID</param>
    /// <param name="now">判定时刻</param>
    /// <returns>判定用的请求事实</returns>
    public static ConditionRequest From(InvocationContext context, IReadOnlyList<Guid> roleIds, IReadOnlyList<string> permissionCodes, string? operationId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(context);
        var security = context.GetSecurity();
        var (origin, method, path) = TargetOf(context);
        var authenticated = security.Principal.IsAuthenticated;
        return new ConditionRequest(
            security.Tenant?.Id ?? TenantIds.Platform,
            authenticated && Guid.TryParse(security.Principal.Id, out var userId) ? userId : null,
            security.Principal.ClaimValues(IdentityClaims.UserName).FirstOrDefault(),
            security.Principal.ClaimValues(IdentityClaims.Actor).Any(),
            roleIds,
            permissionCodes,
            path,
            method,
            operationId,
            origin?.RemoteAddress,
            origin?.UserAgent,
            ClientKindOf(context, authenticated, origin),
            now);
    }

    /// <summary>
    /// 登录时机看到的这次调用
    /// </summary>
    /// <remarks>
    /// 主体取即将签发令牌的账号（调用本身还是匿名的），没有权限码，客户端类型为调用协议
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="attempt">这次登录</param>
    /// <param name="now">判定时刻</param>
    /// <returns>判定用的请求事实</returns>
    public static ConditionRequest ForLogin(InvocationContext context, LoginAttempt attempt, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(attempt);
        var (origin, method, path) = TargetOf(context);
        // 调用没落在操作上时没有操作 ID
        var operation = context.FindOperation().TryGetValue(out var found) ? found : null;
        return new ConditionRequest(
            attempt.TenantId,
            attempt.UserId,
            attempt.UserName,
            false,
            [.. attempt.RoleIds.Select(static v => Guid.TryParse(v, out var id) ? id : (Guid?)null).OfType<Guid>().Distinct()],
            [],
            path,
            method,
            operation?.Id,
            origin?.RemoteAddress,
            origin?.UserAgent,
            origin?.Protocol,
            now);
    }

    /// <summary>
    /// 约束规则的条件类看到的一次指派
    /// </summary>
    /// <remarks>
    /// 主体是被指派的用户（变更之后持有的角色），环境是发起这次指派的请求
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="owner">所属侧</param>
    /// <param name="userId">被指派的用户</param>
    /// <param name="userName">登录名</param>
    /// <param name="roleIds">变更之后持有的角色</param>
    /// <param name="now">判定时刻</param>
    /// <returns>判定用的请求事实</returns>
    public static ConditionRequest ForAssignment(InvocationContext context, string owner, Guid userId, string? userName, IEnumerable<Guid> roleIds, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(roleIds);
        var (origin, method, path) = TargetOf(context);
        var operation = context.FindOperation().TryGetValue(out var found) ? found : null;
        return new ConditionRequest(owner, userId, userName, false, [.. roleIds], [], path, method, operation?.Id, origin?.RemoteAddress, origin?.UserAgent, origin?.Protocol, now);
    }

    /// <summary>
    /// 访问策略看到的这次调用：角色取令牌声明，权限码取操作契约声明的那一个
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="options">安全配置（角色声明名）</param>
    /// <param name="now">判定时刻</param>
    /// <returns>判定用的请求事实</returns>
    public static ConditionRequest Current(InvocationContext context, SecurityOptions options, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 调用没落在操作上时没有操作 ID，也没有权限码
        var operation = context.FindOperation().TryGetValue(out var found) ? found : null;
        return From(context, ClaimedRoles(context, options), operation?.Contract.Permission is { } permission ? [permission] : [], operation?.Id, now);
    }

    /// <summary>
    /// 客户端类型
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="authenticated">是否已登录</param>
    /// <param name="origin">调用来源，没有为空</param>
    /// <returns>开放接口、未登录或调用协议；已登录但没有来源时为空</returns>
    private static string? ClientKindOf(InvocationContext context, bool authenticated, InvocationOrigin? origin)
    {
        // 签名调用没有登录主体，要先认出来，不然会被当成未登录的脚本
        if (context.FindApiCredential().TryGetValue(out _))
        {
            return AccessPolicyTemplates.OpenApiClientKind;
        }

        return authenticated ? origin?.Protocol : "anonymous";
    }

    /// <summary>
    /// 取调用的来源、请求方法与路径
    /// </summary>
    /// <remarks>
    /// HTTP 的请求目标是「方法 路径」，其他协议只有目标
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>来源、方法与路径；不是 HTTP 时方法为空，没有来源时都为空</returns>
    private static (InvocationOrigin? Origin, string? Method, string? Path) TargetOf(InvocationContext context)
    {
        var origin = context.FindOrigin().TryGetValue(out var found) ? found : null;
        // HTTP：按第一个空格拆成方法与路径
        if (origin is not null && origin.Protocol == InvocationProtocols.Http && origin.Target.IndexOf(' ', StringComparison.Ordinal) is var space and > 0)
        {
            return (origin, origin.Target[..space], origin.Target[(space + 1)..]);
        }

        return (origin, null, origin?.Target);
    }

    /// <summary>
    /// 令牌里的角色声明（访问策略用：不必为每次调用组装授予全貌）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="options">安全配置（角色声明名）</param>
    /// <returns>角色 ID，不是 ID 的声明值丢掉</returns>
    public static IReadOnlyList<Guid> ClaimedRoles(InvocationContext context, SecurityOptions options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);
        return [.. context.GetSecurity().Principal.ClaimValues(options.RoleClaim).Select(static v => Guid.TryParse(v, out var id) ? id : (Guid?)null).OfType<Guid>().Distinct()];
    }
}
