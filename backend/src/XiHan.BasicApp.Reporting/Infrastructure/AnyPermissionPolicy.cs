// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Reporting.Infrastructure;

/// <summary>
/// 持有任一权限码即可的授权策略
/// </summary>
/// <remarks>
/// 数据集目录与取数同时服务报表设计（读取、新建、修改）与查看两条路径，不另造权限码。判定写法照框架的权限策略：匿名先按未认证拒绝，检查器失败原样返回、不当作没有权限
/// </remarks>
/// <param name="name">策略名</param>
/// <param name="anyOf">持有其一即可的权限码，缺权限时报第一个</param>
/// <param name="permissions">权限判定</param>
public sealed class AnyPermissionPolicy(string name, IReadOnlyList<string> anyOf, IPermissionChecker permissions) : IPolicy
{
    /// <inheritdoc />
    public string Name => name;

    /// <summary>
    /// 数据集目录：报表的读取、新建、修改或查看其一
    /// </summary>
    /// <param name="permissions">权限判定</param>
    public static AnyPermissionPolicy DatasetCatalog(IPermissionChecker permissions)
        => new(ReportingPolicies.DatasetCatalog, [ReportingPermissions.ReportsRead, ReportingPermissions.ReportsCreate, ReportingPermissions.ReportsUpdate, ReportingPermissions.ReportsView], permissions);

    /// <summary>
    /// 取数：报表的查看、新建或修改其一
    /// </summary>
    /// <param name="permissions">权限判定</param>
    public static AnyPermissionPolicy DatasetQuery(IPermissionChecker permissions)
        => new(ReportingPolicies.DatasetQuery, [ReportingPermissions.ReportsView, ReportingPermissions.ReportsCreate, ReportingPermissions.ReportsUpdate], permissions);

    /// <inheritdoc />
    public async ValueTask<Result<AuthorizationDecision>> EvaluateAsync(AuthorizationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // 没登录先报未认证，不报缺权限
        if (!request.Security.Principal.IsAuthenticated)
        {
            return AuthorizationDecision.Deny(Error.Denied(SecurityErrors.NotAuthenticated, SecurityMessages.AuthenticationRequired));
        }

        // 有一个就放行；判定本身失败即返回那个失败，不接着看下一个
        foreach (var permission in anyOf)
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

        // 一个都没有：只报第一个权限码
        return AuthorizationDecision.Deny(Error.Denied(SecurityErrors.PermissionMissing, SecurityMessages.PermissionMissing, MessageArguments.Of(("permission", anyOf[0]))));
    }
}
