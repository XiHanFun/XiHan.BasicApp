// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 授权申请候选的授权策略
/// </summary>
/// <remarks>
/// 持有 <c>access.permission-requests.create</c> 或 <c>access.permission-requests.update</c> 其一即可：
/// 申请人不必能读角色列表与权限目录。判定写法照框架的权限策略：匿名先按未认证拒绝，检查器失败原样返回、不当作没有权限
/// </remarks>
/// <param name="permissions">权限判定</param>
public sealed class PermissionRequestCandidatesPolicy(IPermissionChecker permissions) : IPolicy
{
    private static readonly string[] _anyOf = [AccessPermissions.PermissionRequestsCreate, AccessPermissions.PermissionRequestsUpdate];

    /// <inheritdoc />
    public string Name => AccessAuthorizationPolicies.PermissionRequestCandidates;

    /// <inheritdoc />
    public async ValueTask<Result<AuthorizationDecision>> EvaluateAsync(AuthorizationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // 没登录先按未认证拒绝，不报成缺权限
        if (!request.Security.Principal.IsAuthenticated)
        {
            return AuthorizationDecision.Deny(Error.Denied(SecurityErrors.NotAuthenticated, SecurityMessages.AuthenticationRequired));
        }

        // 新建与修改申请的权限有一个就放行；判定失败原样返回，不当作没有
        foreach (var permission in _anyOf)
        {
            var held = await permissions.HasPermissionAsync(request.Security, permission, cancellationToken).ConfigureAwait(false);
            if (!held.TryGetValue(out var granted))
            {
                return held.Error!;
            }

            if (granted)
            {
                return AuthorizationDecision.Allow();
            }
        }

        // 一个都没有：按缺新建申请的权限报
        return AuthorizationDecision.Deny(Error.Denied(SecurityErrors.PermissionMissing, SecurityMessages.PermissionMissing, MessageArguments.Of(("permission", AccessPermissions.PermissionRequestsCreate))));
    }
}
