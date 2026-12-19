// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// 批量取消用户的全部可信设备
/// </summary>
/// <remarks>
/// <c>POST /api/users:revoke-trusted-devices</c>。与重置双因素同一权限码：取消后这些用户在任何设备登录都要过第二步，双因素本身不动、已登录着的会话不受影响；没有可信设备的也算成功
/// 不能对自己做（用个人中心），系统账号不在内；提醒本人
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="devices">登录过的设备与可信设备</param>
/// <param name="notices">发给本人的安全通知</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersResetTwoFactor)]
public sealed class RevokeTrustedDevices(IRepository<SysUser, Guid> users, UserDevices devices, SecurityNotices notices) : IOperation<UserIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.revoke-trusted-devices";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(UserIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 不能对自己和系统内置账号做，逐项记为失败，其余照常
        var (targets, failed) = await UserBatch.ResolveAsync(users, request.Ids, context, rejectSelf: true).ConfigureAwait(false);
        UserBatch.ExcludeSystemAccounts(targets, failed);
        var succeeded = new List<Guid>(targets.Count);
        // 逐个用户取消全部可信设备，某个用户写入失败只记他这一条
        foreach (var user in targets)
        {
            var untrusted = await devices.UntrustAsync(user.Id, null, context.CancellationToken).ConfigureAwait(false);
            if (!untrusted.TryGetValue(out var done))
            {
                failed.Add(BatchFailure.From(user.Id, untrusted.Error!));
                continue;
            }

            // 真取消了才提醒本人，本来就没有可信设备的也算成功
            if (done.Count > 0)
            {
                await notices.AdminActionAsync(user, AdminAction.TrustedDevicesRevoked, context).ConfigureAwait(false);
            }

            succeeded.Add(user.Id);
        }

        return new BatchResult(succeeded, failed);
    }
}
