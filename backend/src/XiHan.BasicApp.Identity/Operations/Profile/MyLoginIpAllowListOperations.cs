// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Profile;

/// <summary>
/// 本人的登录 IP 白名单
/// </summary>
/// <param name="IpAllowList">名单（IP 或 CIDR）；空即不限</param>
/// <param name="CurrentIp">这次调用的来源地址，保存的名单要含它；认不出为空</param>
/// <param name="Enabled">后端是否在核对名单；运维关掉时为假，这时照常能改、只是不拦</param>
public sealed record MyLoginIpAllowListResponse(IReadOnlyList<string> IpAllowList, string? CurrentIp, bool Enabled);

/// <summary>
/// <c>profile.update-login-ip-allow-list</c> 的请求
/// </summary>
/// <param name="IpAllowList">名单（每条一个 IP 或 CIDR，最多 50 条），整份替换；空即不限</param>
public sealed record UpdateMyLoginIpAllowListRequest([MaxLength(ApiIpAllowList.MaxEntries)] IReadOnlyList<string>? IpAllowList);

/// <summary>
/// 查本人的登录 IP 白名单
/// </summary>
/// <remarks>
/// <c>GET /api/profile:login-ip-allow-list</c>。模仿会话里看到的是被模仿的人的名单
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="options">身份配置</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class GetMyLoginIpAllowList(IRepository<SysUser, Guid> users, UserAccountService accounts, IdentityOptions options) : IOperation<ProfileRequest, MyLoginIpAllowListResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "profile.login-ip-allow-list";

    /// <inheritdoc />
    public async ValueTask<Result<MyLoginIpAllowListResponse>> HandleAsync(ProfileRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只读，模仿会话也放行
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: false).ConfigureAwait(false);
        return subject.TryGetValue(out var found)
            ? new MyLoginIpAllowListResponse(LoginIpAllowListService.EntriesOf(found.Security), SessionClient.AddressOf(context), options.LoginIpAllowListEnabled)
            : subject.Error!;
    }
}

/// <summary>
/// 改本人的登录 IP 白名单
/// </summary>
/// <remarks>
/// <c>POST /api/profile:update-login-ip-allow-list</c>。整份替换，要含当前地址（<c>IDENTITY_VALIDATION_034</c>）；
/// 立即生效，登录地址不在新名单里的其他设备当场下线，连同本人发起的模仿会话。模仿会话不能改
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="securities">账号安全仓储</param>
/// <param name="allowLists">登录 IP 白名单</param>
/// <param name="options">身份配置</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class UpdateMyLoginIpAllowList(IRepository<SysUser, Guid> users, UserAccountService accounts, IRepository<SysUserSecurity, Guid> securities, LoginIpAllowListService allowLists, IdentityOptions options) : IOperation<UpdateMyLoginIpAllowListRequest, MyLoginIpAllowListResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "profile.update-login-ip-allow-list";

    /// <inheritdoc />
    public async ValueTask<Result<MyLoginIpAllowListResponse>> HandleAsync(UpdateMyLoginIpAllowListRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: true).ConfigureAwait(false);
        if (!subject.TryGetValue(out var found))
        {
            return subject.Error!;
        }

        var applied = LoginIpAllowListService.Apply(found.Security, request.IpAllowList, context);
        if (!applied.TryGetValue(out var changed))
        {
            return applied.Error!;
        }

        // 名单没变就不写库，也不动别的会话
        if (changed)
        {
            var updated = await securities.UpdateAsync(found.Security, context.CancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                return updated.Error!;
            }

            // 名单存好之后再让它生效
            var enforced = await allowLists.EnforceAsync(found.Security, context).ConfigureAwait(false);
            if (enforced.IsFailure)
            {
                return enforced.Error!;
            }
        }

        return new MyLoginIpAllowListResponse(LoginIpAllowListService.EntriesOf(found.Security), SessionClient.AddressOf(context), options.LoginIpAllowListEnabled);
    }
}
