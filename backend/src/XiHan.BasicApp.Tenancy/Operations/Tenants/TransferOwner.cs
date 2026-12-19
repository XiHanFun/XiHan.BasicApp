// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Operations.Tenants;

/// <summary>
/// 转移租户所有权
/// </summary>
/// <remarks>
/// <c>POST /api/tenants/{id}:transfer-owner</c>（平台侧）。所有者即 <see cref="SysTenant.AdminUserId"/>，每租户唯一，转移即改写它：
/// 新所有者须是该租户注册地的用户或生效中的普通成员（运维支持成员不行），启用且未锁定；新所有者经 <see cref="ITenantInitializer"/> 拿到管理员身份，
/// 原所有者保留已有角色（降为管理员），两人的授权缓存随即失效。转移记一条权限变更日志（含原 / 新所有者）
/// </remarks>
/// <param name="tenants">租户仓储</param>
/// <param name="users">用户仓储</param>
/// <param name="members">成员仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="initializers">租户初始化扩展（Access 实现：管理员角色与授权缓存）</param>
/// <param name="service">租户域服务</param>
/// <param name="clock">时间源</param>
[Operation(Id, Expose = Expose.Http, Permission = TenancyPermissions.TenantsTransferOwner, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class TransferOwner(
    IRepository<SysTenant, Guid> tenants,
    IRepository<SysUser, Guid> users,
    IRepository<SysTenantMember, Guid> members,
    UserAccountService accounts,
    IEnumerable<ITenantInitializer> initializers,
    TenantService service,
    TimeProvider clock) : IOperation<TransferOwnerRequest, TenantResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tenants.transfer-owner";

    /// <inheritdoc />
    public async ValueTask<Result<TenantResponse>> HandleAsync(TransferOwnerRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (TenantService.RequirePlatform(context) is { } denied)
        {
            return denied;
        }

        if (!(await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var tenant))
        {
            return Error.NotFound(TenancyErrors.TenantNotFound, TenancyMessages.TenantNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 还没有所有者的租户要先初始化管理员，谈不上转移
        if (tenant.AdminUserId is not { } previousId)
        {
            return Error.Conflict(TenancyErrors.OwnerMissing, TenancyMessages.OwnerMissing, MessageArguments.Of(("tenantId", tenant.TenantId)));
        }

        if (previousId == request.UserId)
        {
            return Error.Conflict(TenancyErrors.AlreadyOwner, TenancyMessages.AlreadyOwner, MessageArguments.Of(("tenantId", tenant.TenantId), ("userId", request.UserId)));
        }

        // 新所有者要是这个租户的人，账号启用且没被锁
        var eligible = await EligibleAsync(tenant.TenantId, request.UserId, context.CancellationToken).ConfigureAwait(false);
        if (!eligible.TryGetValue(out var owner))
        {
            return Error.Validation(TenancyErrors.OwnerIneligible, TenancyMessages.OwnerIneligible, MessageArguments.Of(("tenantId", tenant.TenantId), ("userId", request.UserId)));
        }

        // 先改写所有者，再让上层包给新所有者管理员角色、失效两人的授权缓存
        tenant.AdminUserId = owner.Id;
        var updated = await tenants.UpdateAsync(tenant, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        var ran = false;
        foreach (var initializer in initializers)
        {
            ran = true;
            var transferred = await initializer.TransferOwnerAsync(tenant.TenantId, previousId, owner.Id, context).ConfigureAwait(false);
            if (transferred.IsFailure)
            {
                return transferred.Error!;
            }
        }

        // 没有任何实现就没人给新所有者角色，按失败处理，上面的改写随之回滚
        if (!ran)
        {
            return Error.Unavailable(TenancyErrors.NoInitializer, TenancyMessages.NoInitializer);
        }

        // 原所有者的账号已删除时，日志里只写主键
        var previousName = (await users.FindAsync(previousId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var previous) ? previous.UserName : null;
        context.AddAuditLog(new PermissionChangeLogEntry(PermissionChangeType.TenantOwner)
        {
            TargetTenantId = tenant.TenantId,
            TargetUserId = owner.Id,
            TargetUserName = owner.UserName,
            Detail = $"from:{previousName ?? previousId.ToString("D")} ({previousId:D}) to:{owner.UserName} ({owner.Id:D})",
        });
        return TenantResponse.From(tenant);
    }

    /// <summary>
    /// 新所有者是否合格
    /// </summary>
    /// <remarks>
    /// 注册地在该租户的用户，或生效中的普通成员；启用且没有处在锁定期
    /// </remarks>
    /// <param name="tenantId">租户 ID（目录键）</param>
    /// <param name="userId">要成为所有者的用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>合格的用户；不合格为空</returns>
    private async Task<Maybe<SysUser>> EligibleAsync(string tenantId, Guid userId, CancellationToken cancellationToken)
    {
        if (!(await users.FindAsync(userId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var user) || user.Status != UserStatus.Active)
        {
            return Maybe.None<SysUser>();
        }

        var now = clock.GetUtcNow();
        // 注册地不在这里的，要有生效中的普通成员关系；运维支持成员不行
        if (!string.Equals(user.HomeTenantId, tenantId, StringComparison.Ordinal))
        {
            var rows = await members.ListAsync(EntityQuery.All<SysTenantMember>().Where(new Specification<SysTenantMember>(m => m.TenantId == tenantId && m.UserId == userId && m.MemberType == TenantMemberType.Member)), cancellationToken).ConfigureAwait(false);
            if (!rows.Any(m => m.IsInEffect(now)))
            {
                return Maybe.None<SysUser>();
            }
        }

        // 登录锁定还没过期的也不行
        var security = await accounts.SecurityOfAsync(user.Id, cancellationToken).ConfigureAwait(false);
        return security.TryGetValue(out var record) && record.LockoutEndAt is { } until && until > now ? Maybe.None<SysUser>() : Maybe.Some(user);
    }
}
