// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// 批量删除用户（软删除）
/// </summary>
/// <remarks>
/// <c>DELETE /api/users?ids=</c>。不能删自己，租户的所有者要先转移所有权；被删用户的会话一并吊销
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="memberships">成员关系（Tenancy 实现：租户的所有者逐项拒绝）</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersDelete)]
public sealed class DeleteUsers(IRepository<SysUser, Guid> users, UserAccountService accounts, IEnumerable<ITenantMembershipResolver> memberships) : IOperation<UserIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(UserIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 不能删自己、系统内置账号与租户的所有者，逐项记为失败，其余照常
        var (targets, failed) = await UserBatch.ResolveAsync(users, request.Ids, context, rejectSelf: true).ConfigureAwait(false);
        UserBatch.ExcludeSystemAccounts(targets, failed);
        await UserBatch.ExcludeOwnersAsync(targets, failed, memberships, context.CancellationToken).ConfigureAwait(false);
        if (targets.Count == 0)
        {
            return new BatchResult([], failed);
        }

        // 先下线这些用户的全部会话，再删账号。吊销失败不归到单条：整次调用失败，随事务回滚
        foreach (var user in targets)
        {
            var revoked = await accounts.RevokeSessionsAsync(user.Id, "deleted", context.CancellationToken).ConfigureAwait(false);
            if (revoked.IsFailure)
            {
                return revoked.Error!;
            }
        }

        // 软删除，逐项结果并进响应
        var outcomes = await users.RemoveRangeAsync(targets, context.CancellationToken).ConfigureAwait(false);
        return UserBatch.Combine(targets, outcomes, failed);
    }
}
