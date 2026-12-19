// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// 批量重置用户的双因素
/// </summary>
/// <remarks>
/// <c>POST /api/users:reset-two-factor</c>。清掉全部方式、认证器密钥与恢复码，用户下次只凭密码登录、再自行重新绑定（被要求开启双因素的，登录后先开好）；
/// 给丢了认证器的用户用。安全戳随之换新、这些用户的会话全部吊销。不能对自己操作（本人走个人中心）。每个被重置的账号记一条 <see cref="LoginEvent.TwoFactorReset"/> 登录日志
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="securities">账号安全仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="notices">发给本人的安全通知</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersResetTwoFactor, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class ResetTwoFactor(IRepository<SysUser, Guid> users, IRepository<SysUserSecurity, Guid> securities, UserAccountService accounts, SecurityNotices notices) : IOperation<UserIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.reset-two-factor";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(UserIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 不能对自己和系统内置账号做，逐项记为失败，其余照常
        var (targets, failed) = await UserBatch.ResolveAsync(users, request.Ids, context, rejectSelf: true).ConfigureAwait(false);
        UserBatch.ExcludeSystemAccounts(targets, failed);
        var succeeded = new List<Guid>(targets.Count);
        foreach (var user in targets)
        {
            var securityResult = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
            if (!securityResult.TryGetValue(out var security))
            {
                failed.Add(BatchFailure.From(user.Id, securityResult.Error!));
                continue;
            }

            // 清掉全部方式、认证器密钥与恢复码，并换安全戳，凭旧戳签发的会话与可信设备随之失效
            security.TwoFactorEnabled = false;
            security.TwoFactorMethods = TwoFactorMethods.None;
            security.TwoFactorSecret = null;
            security.TwoFactorLastStep = null;
            RecoveryCodes.Clear(security);
            security.SecurityStamp = UserAccountService.NewStamp();
            var updated = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                failed.Add(BatchFailure.From(user.Id, updated.Error!));
                continue;
            }

            // 吊销失败不归到单条：整次调用失败，前面的随事务回滚
            var revoked = await accounts.RevokeSessionsAsync(user.Id, "two-factor-reset", context.CancellationToken).ConfigureAwait(false);
            if (revoked.IsFailure)
            {
                return revoked.Error!;
            }

            // 提醒本人，并在账号注册地那一侧记一条登录日志
            await notices.AdminActionAsync(user, AdminAction.TwoFactorReset, context).ConfigureAwait(false);
            succeeded.Add(user.Id);
            context.AddAuditLog(new LoginLogEntry(LoginEvent.TwoFactorReset) { TenantId = user.HomeTenantId, AccountTenantId = user.HomeTenantId, UserId = user.Id, UserName = user.UserName });
        }

        return new BatchResult(succeeded, failed);
    }
}
