// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Operations.TenantMembers;

/// <summary>
/// 给租户加成员
/// </summary>
/// <remarks>
/// <c>tenant-members.create</c>（平台侧）。租户须存在，用户须存在且注册地不是该租户；同一用户在同一租户只有一行
/// 平台账号只能以运维支持加入、运维支持只能是平台账号；到期须晚于生效
/// </remarks>
/// <param name="members">成员仓储</param>
/// <param name="users">用户仓储</param>
/// <param name="service">租户域服务</param>
/// <param name="ids">标识生成器</param>
[Operation(Id, Expose = Expose.Http, Permission = TenancyPermissions.TenantMembersCreate)]
public sealed class AddTenantMember(IRepository<SysTenantMember, Guid> members, IRepository<SysUser, Guid> users, TenantService service, IIdGenerator<Guid> ids) : IOperation<AddTenantMemberRequest, TenantMemberResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tenant-members.create";

    /// <inheritdoc />
    public async ValueTask<Result<TenantMemberResponse>> HandleAsync(AddTenantMemberRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (TenantService.RequirePlatform(context) is { } denied)
        {
            return denied;
        }

        // 两头都填了才比较：到期要晚于生效
        if (request.EffectiveAt is { } effective && request.ExpiresAt is { } expires && expires <= effective)
        {
            return Error.Validation(TenancyErrors.MemberWindowInvalid, TenancyMessages.MemberWindowInvalid);
        }

        var tenantId = request.TenantId.Trim();
        // 租户与用户都要存在
        if (!(await service.FindByTenantIdAsync(tenantId, context.CancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Error.NotFound(TenancyErrors.TenantNotFound, TenancyMessages.TenantNotFound, MessageArguments.Of(("id", tenantId)));
        }

        if (!(await users.FindAsync(request.UserId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user))
        {
            return Error.NotFound(TenancyErrors.MemberUserNotFound, TenancyMessages.MemberUserNotFound, MessageArguments.Of(("userId", request.UserId)));
        }

        // 平台账号只能以运维支持加入，运维支持也只能是平台账号，对不上就拒绝
        var isPlatformAccount = string.Equals(user.HomeTenantId, TenantIds.Platform, StringComparison.Ordinal);
        if (isPlatformAccount != (request.MemberType == TenantMemberType.Support))
        {
            return Error.Validation(TenancyErrors.MemberTypeMismatch, TenancyMessages.MemberTypeMismatch, MessageArguments.Of(("userId", user.Id), ("user", user.DisplayName), ("memberType", request.MemberType.ToString())));
        }

        var userId = user.Id;
        // 注册地就在该租户的本来就能进入，已是成员的不重复加
        var exists = string.Equals(user.HomeTenantId, tenantId, StringComparison.Ordinal)
            || await members.CountAsync(EntityQuery.All<SysTenantMember>().Where(new Specification<SysTenantMember>(m => m.TenantId == tenantId && m.UserId == userId)), context.CancellationToken).ConfigureAwait(false) > 0;
        if (exists)
        {
            return Error.Conflict(TenancyErrors.MemberExists, TenancyMessages.MemberExists, MessageArguments.Of(("tenantId", tenantId), ("userId", userId), ("user", user.DisplayName)));
        }

        var member = new SysTenantMember { Id = ids.NewId(), TenantId = tenantId, UserId = userId, MemberType = request.MemberType, EffectiveAt = request.EffectiveAt, ExpiresAt = request.ExpiresAt };
        var added = await members.AddAsync(member, context.CancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : TenantMemberResponse.From(member, user);
    }
}
