// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Identity.Operations.Profile;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.MyTrustedDevices;

/// <summary>
/// 列出本人信任的设备
/// </summary>
/// <remarks>
/// <c>GET /api/my-trusted-devices</c>。已登录即可；模仿会话看到的是被模仿人的。信任期已过、或改密与开关双因素之后作废的不列
/// 正在用的这台设备按设备 Cookie 认出（<c>isCurrent</c>）
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="devices">登录过的设备与可信设备</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ListMyTrustedDevices(IRepository<SysUser, Guid> users, UserAccountService accounts, UserDevices devices) : IOperation<MyTrustedDevicesRequest, MyTrustedDevicesResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-trusted-devices.list";

    /// <inheritdoc />
    public async ValueTask<Result<MyTrustedDevicesResponse>> HandleAsync(MyTrustedDevicesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: false).ConfigureAwait(false);
        if (!subject.TryGetValue(out var found))
        {
            return subject.Error!;
        }

        // 信任有没有过期按系统参数此刻的天数算
        var policy = await TwoFactorPolicy.ReadAsync(context).ConfigureAwait(false);
        if (!policy.TryGetValue(out var read))
        {
            return policy.Error!;
        }

        var rows = await devices.TrustedOfAsync(found.User.Id, found.Security, read.RememberDeviceDays, context.CancellationToken).ConfigureAwait(false);
        var current = devices.CurrentHash;
        return new MyTrustedDevicesResponse([.. rows.Select(d => MyTrustedDeviceResponse.From(d, read.RememberDeviceDays, current))], read.RememberDeviceDays);
    }
}

/// <summary>
/// 取消本人对一些设备的信任
/// </summary>
/// <remarks>
/// <c>DELETE /api/my-trusted-devices?ids=</c>。取消后那台设备下次登录要过第二步，已登录着的会话不受影响（要下线用「登录设备」）
/// 不是本人的或没有信任记录的即 <c>IDENTITY_NOTFOUND_008</c>。模仿会话不能做
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="devices">登录过的设备与可信设备</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class DeleteMyTrustedDevices(IRepository<SysUser, Guid> users, UserAccountService accounts, UserDevices devices) : IOperation<MyTrustedDeviceIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-trusted-devices.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(MyTrustedDeviceIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: true).ConfigureAwait(false);
        if (!subject.TryGetValue(out var found))
        {
            return subject.Error!;
        }

        // 只取消信任，设备记录留着，新设备提醒照旧认得它
        var ids = request.Ids.ToHashSet();
        var untrusted = await devices.UntrustAsync(found.User.Id, ids, context.CancellationToken).ConfigureAwait(false);
        if (!untrusted.TryGetValue(out var done))
        {
            return untrusted.Error!;
        }

        // 没取消到的（不是本人的、没有信任记录）逐项报不存在
        var succeeded = done.Select(static d => d.Id).ToList();
        var failed = ids.Except(succeeded)
            .Select(id => BatchFailure.From(id, Error.NotFound(IdentityErrors.TrustedDeviceNotFound, IdentityMessages.TrustedDeviceNotFound, MessageArguments.Of(("id", id)))))
            .ToList();
        return new BatchResult(succeeded, failed);
    }
}
