// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Operations.Permissions;
using XiHan.BasicApp.Access.Queries;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.SubAccounts;

/// <summary>
/// 分页列出自己的子账号
/// </summary>
/// <remarks>
/// <c>POST /api/sub-accounts:list</c>。只有外部主体的主账号用得上，只列自己主体下除自己以外的账号
/// </remarks>
/// <param name="service">子账号服务</param>
/// <param name="permissions">给子账号勾权限（主账号能勾的范围）</param>
/// <param name="queries">子账号查询</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.SubAccountsRead)]
public sealed class ListSubAccounts(SubAccountService service, SubAccountPermissionService permissions, SubAccountQueries queries) : IOperation<PageRequest, PageResult<SubAccountListItemResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "sub-accounts.list";

    /// <inheritdoc />
    public async ValueTask<Result<PageResult<SubAccountListItemResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var located = await service.PartyAsync(context).ConfigureAwait(false);
        if (!located.TryGetValue(out var party))
        {
            return located.Error!;
        }

        // 子账号的权限以主账号的为上限，先取一次，这一页各行共用
        var grantable = await permissions.GrantableAsync(party, context).ConfigureAwait(false);
        return grantable.TryGetValue(out var range) ? await queries.ListAsync(party, range, request, context).ConfigureAwait(false) : grantable.Error!;
    }
}

/// <summary>
/// 取一个子账号与它的权限
/// </summary>
/// <remarks>
/// <c>GET /api/sub-accounts/{id}</c>。不是自己主体下的按不存在回答（<c>ACCESS_NOTFOUND_015</c>）
/// </remarks>
/// <param name="service">子账号服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.SubAccountsRead)]
public sealed class GetSubAccount(SubAccountService service) : IOperation<SubAccountIdRequest, SubAccountDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "sub-accounts.get";

    /// <inheritdoc />
    public async ValueTask<Result<SubAccountDetailResponse>> HandleAsync(SubAccountIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await service.GetAsync(request.Id, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 列出能勾给子账号的权限
/// </summary>
/// <remarks>
/// <c>GET /api/sub-accounts:grantable-permissions</c>。主账号此刻自己持有的，管理子账号的除外；别人委托给主账号的不算，委托不再往下传
/// </remarks>
/// <param name="service">子账号服务</param>
/// <param name="permissions">给子账号勾权限</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.SubAccountsRead)]
public sealed class ListGrantableSubAccountPermissions(SubAccountService service, SubAccountPermissionService permissions) : IOperation<GrantableSubAccountPermissionsRequest, GrantableSubAccountPermissionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "sub-accounts.grantable-permissions";

    /// <inheritdoc />
    public async ValueTask<Result<GrantableSubAccountPermissionsResponse>> HandleAsync(GrantableSubAccountPermissionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var located = await service.PartyAsync(context).ConfigureAwait(false);
        if (!located.TryGetValue(out var party))
        {
            return located.Error!;
        }

        var grantable = await permissions.GrantableAsync(party, context).ConfigureAwait(false);
        return grantable.Map(items => new GrantableSubAccountPermissionsResponse(items.Select(p => PermissionResponse.From(p, context)).ToList()));
    }
}

/// <summary>
/// 新建子账号
/// </summary>
/// <remarks>
/// <c>POST /api/sub-accounts</c>。建在自己的外部主体下，权限直接授给账号；数量上限取系统参数 <see cref="SubAccountSettings.ConfigKey"/>
/// 哪一步不成就整个不成立：到了上限 <c>ACCESS_CONFLICT_021</c>，勾了给不了的权限 <c>ACCESS_VALIDATION_066</c>，被约束规则拦下 <c>ACCESS_CONFLICT_022</c>
/// </remarks>
/// <param name="service">子账号服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.SubAccountsCreate, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class CreateSubAccount(SubAccountService service) : IOperation<CreateSubAccountRequest, SubAccountResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "sub-accounts.create";

    /// <inheritdoc />
    public async ValueTask<Result<SubAccountResponse>> HandleAsync(CreateSubAccountRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await service.CreateAsync(request, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 修改子账号
/// </summary>
/// <remarks>
/// <c>PUT /api/sub-accounts/{id}</c>。姓名、备注、权限与登录 IP 白名单整份替换；权限只写增减，角色带来的与管理员禁止的不动
/// 名单变了立即生效，登录地址不在新名单里的会话当场下线
/// </remarks>
/// <param name="service">子账号服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.SubAccountsUpdate, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class UpdateSubAccount(SubAccountService service) : IOperation<UpdateSubAccountRequest, SubAccountResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "sub-accounts.update";

    /// <inheritdoc />
    public async ValueTask<Result<SubAccountResponse>> HandleAsync(UpdateSubAccountRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await service.UpdateAsync(request, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 启用或停用子账号
/// </summary>
/// <remarks>
/// <c>POST /api/sub-accounts/{id}:set-status</c>。停用即下线全部会话、取消可信设备；管理员锁定的不能启停（<c>ACCESS_CONFLICT_023</c>）
/// </remarks>
/// <param name="service">子账号服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.SubAccountsUpdate, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class SetSubAccountStatus(SubAccountService service) : IOperation<SetSubAccountStatusRequest, SubAccountResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "sub-accounts.set-status";

    /// <inheritdoc />
    public async ValueTask<Result<SubAccountResponse>> HandleAsync(SetSubAccountStatusRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await service.SetStatusAsync(request.Id, request.IsEnabled, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 重置子账号的密码
/// </summary>
/// <remarks>
/// <c>POST /api/sub-accounts/{id}:reset-password</c>。设新密码、记下密码由他人设置，吊销全部会话并通知本人
/// </remarks>
/// <param name="service">子账号服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.SubAccountsResetCredentials, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class ResetSubAccountPassword(SubAccountService service) : IOperation<ResetSubAccountPasswordRequest, SubAccountResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "sub-accounts.reset-password";

    /// <inheritdoc />
    public async ValueTask<Result<SubAccountResponse>> HandleAsync(ResetSubAccountPasswordRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await service.ResetPasswordAsync(request.Id, request.NewPassword, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 重置子账号的双因素
/// </summary>
/// <remarks>
/// <c>POST /api/sub-accounts/{id}:reset-two-factor</c>。清掉全部方式、密钥与恢复码，吊销全部会话并通知本人，之后凭密码登录、自行重新绑定
/// </remarks>
/// <param name="service">子账号服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.SubAccountsResetCredentials, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class ResetSubAccountTwoFactor(SubAccountService service) : IOperation<SubAccountIdRequest, SubAccountResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "sub-accounts.reset-two-factor";

    /// <inheritdoc />
    public async ValueTask<Result<SubAccountResponse>> HandleAsync(SubAccountIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await service.ResetTwoFactorAsync(request.Id, context).ConfigureAwait(false);
    }
}
