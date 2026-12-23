// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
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
/// <param name="administration">重置双因素（清掉方式与密钥、下线会话、通知本人、记登录日志）</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersResetTwoFactor, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class ResetTwoFactor(IRepository<SysUser, Guid> users, UserAdministrationService administration) : IOperation<UserIdsRequest, BatchResult>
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
        // 剩下的逐个重置，某一个写不成只记它失败；会话吊销不掉则整次失败、随事务回滚
        var reset = await administration.ResetTwoFactorAsync(targets, context).ConfigureAwait(false);
        return reset.TryGetValue(out var outcomes) ? UserBatch.Combine(targets, outcomes, failed) : reset.Error!;
    }
}
