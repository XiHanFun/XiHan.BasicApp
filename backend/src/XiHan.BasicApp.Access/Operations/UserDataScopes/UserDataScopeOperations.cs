// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Operations.DataScopeDimensions;
using XiHan.BasicApp.Access.Operations.Roles;
using XiHan.BasicApp.Access.Operations.UserGrants;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.UserDataScopes;

/// <summary>
/// <c>user-data-scopes.get</c> 的请求
/// </summary>
/// <remarks>
/// 一个用户（查询串 <c>userId</c>）
/// </remarks>
/// <param name="UserId">用户 ID</param>
public sealed record UserDataScopeRequest([Required] Guid UserId);

/// <summary>
/// <c>user-data-scopes.set</c> 的请求
/// </summary>
/// <remarks>
/// 覆盖为一种数据范围，或清除覆盖回到按角色
/// </remarks>
/// <param name="UserId">用户 ID；注册在当前租户，或当前租户的外部成员</param>
/// <param name="DataScope">覆盖后的数据范围；为空即清除覆盖、按角色</param>
/// <param name="Departments">自定义范围的部门（只有 <c>Custom</c> 时给，至少一个）</param>
/// <param name="Dimensions">业务维度上允许的键，整体替换（没给的维度不受限）；只有设了覆盖时才能给</param>
public sealed record SetUserDataScopeRequest([Required] Guid UserId, DataScope? DataScope = null, IReadOnlyList<DataScopeDepartmentRequest>? Departments = null, IReadOnlyList<DataScopeDimensionValuesRequest>? Dimensions = null);

/// <summary>
/// 一个用户的数据范围设置
/// </summary>
/// <param name="UserId">用户 ID</param>
/// <param name="DataScope">覆盖后的数据范围；为空即按角色</param>
/// <param name="Departments">自定义范围的部门</param>
/// <param name="Dimensions">业务维度上允许的键（没出现的维度不受限）</param>
public sealed record UserDataScopeResponse(Guid UserId, DataScope? DataScope, IReadOnlyList<DataScopeDepartmentRequest> Departments, IReadOnlyList<DataScopeDimensionValuesRequest> Dimensions);

/// <summary>
/// 取一个用户的数据范围覆盖
/// </summary>
/// <remarks>
/// <c>GET /api/user-data-scopes?userId=</c>。只在租户侧
/// </remarks>
/// <param name="users">这一侧的用户</param>
/// <param name="scopes">用户级数据范围覆盖服务</param>
/// <param name="dimensions">维度取值服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.UserDataScopesRead)]
public sealed class GetUserDataScope(SideUsers users, UserDataScopeService scopes, DataScopeDimensionValueService dimensions) : IOperation<UserDataScopeRequest, UserDataScopeResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "user-data-scopes.get";

    /// <inheritdoc />
    public async ValueTask<Result<UserDataScopeResponse>> HandleAsync(UserDataScopeRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        // 数据范围按部门收窄，平台一侧没有部门，这类覆盖只在租户侧有
        if (TenantIds.IsPlatform(owner))
        {
            return Error.Validation(AccessErrors.UserDataScopeTenantOnly, AccessMessages.UserDataScopeTenantOnly);
        }

        var found = await UserGrantBatch.FindUserAsync(users, request.UserId, owner, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var user))
        {
            return found.Error!;
        }

        // 有覆盖就带出范围、部门与业务维度的取值，没有覆盖时范围为空，表示按角色
        return (await scopes.FindAsync(owner, user.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var view)
            ? new UserDataScopeResponse(user.Id, view.Scope.DataScope, view.Departments.Select(static d => new DataScopeDepartmentRequest(d.DepartmentId, d.IncludeChildren)).ToList(), await dimensions.ListAsync(owner, DataScopeSubjectKind.User, user.Id, context.CancellationToken).ConfigureAwait(false))
            : new UserDataScopeResponse(user.Id, null, [], []);
    }
}

/// <summary>
/// 设置用户的数据范围覆盖
/// </summary>
/// <remarks>
/// <c>POST /api/user-data-scopes:set</c>。覆盖完全取代该用户所有角色的数据范围（不取并集）；不带数据范围即清除覆盖。只在租户侧
/// </remarks>
/// <param name="users">这一侧的用户</param>
/// <param name="scopes">用户级数据范围覆盖服务</param>
/// <param name="dimensions">维度取值服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.UserDataScopesUpdate)]
public sealed class SetUserDataScope(SideUsers users, UserDataScopeService scopes, DataScopeDimensionValueService dimensions) : IOperation<SetUserDataScopeRequest, UserDataScopeResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "user-data-scopes.set";

    /// <inheritdoc />
    public async ValueTask<Result<UserDataScopeResponse>> HandleAsync(SetUserDataScopeRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        // 数据范围按部门收窄，平台一侧没有部门，不能设
        if (TenantIds.IsPlatform(owner))
        {
            return Error.Validation(AccessErrors.UserDataScopeTenantOnly, AccessMessages.UserDataScopeTenantOnly);
        }

        var found = await UserGrantBatch.FindUserAsync(users, request.UserId, owner, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var user))
        {
            return found.Error!;
        }

        // 范围留空即清除覆盖、回到按角色，这时业务维度的取值也一起清掉
        var departments = request.Departments ?? [];
        var dimensionValues = request.DataScope is null ? [] : request.Dimensions ?? [];
        // 要清除覆盖却又给了维度取值，前后矛盾，报错而不是悄悄丢掉
        if (request.DataScope is null && request.Dimensions is { } ignored && ignored.Any(static d => d.Keys is { Count: > 0 }))
        {
            return Error.Validation(AccessErrors.UserDataScopeDimensionsWithoutOverride, AccessMessages.UserDataScopeDimensionsWithoutOverride);
        }

        // 维度取值先校验，再依次整体替换范围与部门、维度取值
        var validDimensions = dimensions.Validate(dimensionValues);
        if (validDimensions.IsFailure)
        {
            return validDimensions.Error!;
        }

        var set = await scopes.SetAsync(owner, user.Id, request.DataScope, departments, context.CancellationToken).ConfigureAwait(false);
        if (set.IsFailure)
        {
            return set.Error!;
        }

        var dimensionsSet = await dimensions.ReplaceAsync(owner, DataScopeSubjectKind.User, user.Id, dimensionValues, context.CancellationToken).ConfigureAwait(false);
        if (dimensionsSet.IsFailure)
        {
            return dimensionsSet.Error!;
        }

        // 留一条权限变更日志，清除覆盖的记成 roles，括号里是部门个数
        context.AddAuditLog(new PermissionChangeLogEntry(PermissionChangeType.UserDataScope) { TargetUserId = user.Id, TargetUserName = user.UserName, Detail = $"{request.DataScope?.ToString() ?? "roles"} ({departments.Count})" });
        // 同一部门给了几次以最后一次为准，与写入时一致
        return new UserDataScopeResponse(user.Id, request.DataScope, departments.GroupBy(static d => d.DepartmentId).Select(static g => g.Last()).ToList(), await dimensions.ListAsync(owner, DataScopeSubjectKind.User, user.Id, context.CancellationToken).ConfigureAwait(false));
    }
}
