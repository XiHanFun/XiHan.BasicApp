// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// <c>users.set-login-policy</c> 的请求
/// </summary>
/// <remarks>
/// 标识由路由值 <c>{id}</c> 绑定
/// </remarks>
/// <param name="Id">用户 ID</param>
/// <param name="AllowMultiLogin">是否允许多端登录；不允许时登录只保留最新的一个会话</param>
/// <param name="MaxLoginDevices">允许多端登录时的最大设备数，超过时吊销最早的会话；0 即不限</param>
/// <param name="LoginIpAllowList">登录 IP 白名单（每条一个 IP 或 CIDR，最多 50 条），整份替换；不传即不改，空数组即不限</param>
public sealed record SetUserLoginPolicyRequest(Guid Id, bool AllowMultiLogin, [Range(0, 99)] int MaxLoginDevices, [MaxLength(ApiIpAllowList.MaxEntries)] IReadOnlyList<string>? LoginIpAllowList = null);

/// <summary>
/// 用户的登录策略
/// </summary>
/// <param name="UserId">用户 ID</param>
/// <param name="AllowMultiLogin">是否允许多端登录</param>
/// <param name="MaxLoginDevices">最大设备数，0 即不限</param>
/// <param name="LoginIpAllowList">登录 IP 白名单（IP 或 CIDR），空即不限</param>
/// <param name="SingleDeviceEnforced">平台是否打开了单设备登录；为真时多端与设备数不起作用，登录只保留最新的一个会话</param>
public sealed record UserLoginPolicyResponse(Guid UserId, bool AllowMultiLogin, int MaxLoginDevices, IReadOnlyList<string> LoginIpAllowList, bool SingleDeviceEnforced)
{
    /// <summary>
    /// 由账号安全投影
    /// </summary>
    /// <param name="security">账号安全</param>
    /// <param name="singleDeviceEnforced">平台是否打开了单设备登录</param>
    /// <returns>登录策略；库里存的是「不允许多端」，这里反过来给</returns>
    public static UserLoginPolicyResponse From(SysUserSecurity security, bool singleDeviceEnforced)
    {
        ArgumentNullException.ThrowIfNull(security);
        return new UserLoginPolicyResponse(security.UserId, !security.DenyMultiLogin, security.MaxLoginDevices, LoginIpAllowListService.EntriesOf(security), singleDeviceEnforced);
    }
}

/// <summary>
/// 查用户的登录策略
/// </summary>
/// <remarks>
/// <c>GET /api/users/{id}:login-policy</c>。租户主体只看本租户、受数据范围约束，范围外按不存在回答
/// 平台的单设备登录（<see cref="SingleDeviceLogin"/>）打没打开一并给出，看的人不用有参数配置的权限
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = IdentityPermissions.UsersRead)]
public sealed class GetUserLoginPolicy(IRepository<SysUser, Guid> users, UserAccountService accounts) : IOperation<GetUserRequest, UserLoginPolicyResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.login-policy";

    /// <inheritdoc />
    public async ValueTask<Result<UserLoginPolicyResponse>> HandleAsync(GetUserRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 借批量操作的校验取这一个人：别处注册的、不在数据范围里的都按不存在回答
        var (targets, _) = await UserBatch.ResolveAsync(users, [request.Id], context, rejectSelf: false).ConfigureAwait(false);
        if (targets.Count == 0)
        {
            return Error.NotFound(IdentityErrors.UserNotFound, IdentityMessages.UserNotFound, MessageArguments.Of(("id", request.Id)));
        }

        var enforcedByPlatform = await SingleDeviceLogin.ReadAsync(context).ConfigureAwait(false);
        if (!enforcedByPlatform.TryGetValue(out var singleDevice))
        {
            return enforcedByPlatform.Error!;
        }

        var security = await accounts.SecurityOfAsync(targets[0].Id, context.CancellationToken).ConfigureAwait(false);
        return security.TryGetValue(out var row) ? UserLoginPolicyResponse.From(row, singleDevice) : security.Error!;
    }
}

/// <summary>
/// 设置用户的登录策略
/// </summary>
/// <remarks>
/// <c>POST /api/users/{id}:set-login-policy</c>。多端与设备数下次登录生效（<see cref="UserAccountService.EnforceLoginPolicyAsync"/>），已有的会话不动；平台打开了单设备登录时照样保存，关掉之后才按它们算
/// 登录 IP 白名单立即生效，登录地址不在新名单里的会话当场下线；给自己设的要含当前地址（<c>IDENTITY_VALIDATION_034</c>）
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="securities">账号安全仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="allowLists">登录 IP 白名单</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersLoginPolicy)]
public sealed class SetUserLoginPolicy(IRepository<SysUser, Guid> users, IRepository<SysUserSecurity, Guid> securities, UserAccountService accounts, LoginIpAllowListService allowLists) : IOperation<SetUserLoginPolicyRequest, UserLoginPolicyResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.set-login-policy";

    /// <inheritdoc />
    public async ValueTask<Result<UserLoginPolicyResponse>> HandleAsync(SetUserLoginPolicyRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 借批量操作的校验取这一个人：别处注册的、不在数据范围里的都按不存在回答
        var (targets, _) = await UserBatch.ResolveAsync(users, [request.Id], context, rejectSelf: false).ConfigureAwait(false);
        if (targets.Count == 0)
        {
            return Error.NotFound(IdentityErrors.UserNotFound, IdentityMessages.UserNotFound, MessageArguments.Of(("id", request.Id)));
        }

        var securityResult = await accounts.SecurityOfAsync(targets[0].Id, context.CancellationToken).ConfigureAwait(false);
        if (!securityResult.TryGetValue(out var security))
        {
            return securityResult.Error!;
        }

        // 单设备登录打没打开只随响应给出，不拦保存；写库之前先读，读不出就什么都不改
        var enforcedByPlatform = await SingleDeviceLogin.ReadAsync(context).ConfigureAwait(false);
        if (!enforcedByPlatform.TryGetValue(out var singleDevice))
        {
            return enforcedByPlatform.Error!;
        }

        // 没带名单即不改它
        var allowListChanged = false;
        if (request.LoginIpAllowList is { } allowList)
        {
            var applied = LoginIpAllowListService.Apply(security, allowList, context);
            if (!applied.TryGetValue(out allowListChanged))
            {
                return applied.Error!;
            }
        }

        // 多端与设备数只写下来，下次登录时才按它挤掉多出来的会话
        security.DenyMultiLogin = !request.AllowMultiLogin;
        security.MaxLoginDevices = request.MaxLoginDevices;
        var updated = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 名单变了的立即生效，存好之后再清旧会话
        if (allowListChanged)
        {
            var enforced = await allowLists.EnforceAsync(security, context).ConfigureAwait(false);
            if (enforced.IsFailure)
            {
                return enforced.Error!;
            }
        }

        return UserLoginPolicyResponse.From(security, singleDevice);
    }
}
