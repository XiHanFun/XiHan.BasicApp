// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Tenancy.Jobs;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Operations.Tenants;

/// <summary>
/// 租户详情
/// </summary>
/// <remarks>
/// <c>GET /api/tenants/{id}</c>，带管理员登录名、用户数、配额用量与当前到期时间的到期提醒
/// </remarks>
/// <param name="service">租户域服务</param>
/// <param name="users">用户仓储</param>
/// <param name="quotas">租户配额（有效上限与用量）</param>
/// <param name="reminders">到期提醒记录</param>
/// <param name="clock">时间源（下一个提醒点）</param>
[Operation(Id, Expose = Expose.Http, Permission = TenancyPermissions.TenantsRead)]
public sealed class GetTenant(TenantService service, IRepository<SysUser, Guid> users, TenantQuotas quotas, IRepository<SysTenantExpiryReminder, Guid> reminders, TimeProvider clock) : IOperation<GetTenantRequest, TenantDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tenants.get";

    /// <inheritdoc />
    public async ValueTask<Result<TenantDetailResponse>> HandleAsync(GetTenantRequest request, InvocationContext context)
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

        var tenantId = tenant.TenantId;
        var count = await users.CountAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == tenantId)), context.CancellationToken).ConfigureAwait(false);
        string? adminUserName = null;
        // 还没初始化管理员，或管理员账号已删除，登录名留空
        if (tenant.AdminUserId is { } adminId && (await users.FindAsync(adminId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var admin))
        {
            adminUserName = admin.UserName;
        }

        var quota = (await quotas.ViewsAsync([tenant], context.CancellationToken).ConfigureAwait(false))[0];
        var expiry = await ExpiryReminderOfAsync(tenant, context).ConfigureAwait(false);
        // 提醒参数写错就整个失败，不装作没有提醒
        if (!expiry.TryGetValue(out var reminder))
        {
            return expiry.Error!;
        }

        return new TenantDetailResponse(TenantResponse.From(tenant), adminUserName, count, TenantQuotaResponse.From(quota), reminder.TryGetValue(out var found) ? found : null);
    }

    /// <summary>
    /// 当前到期时间的到期提醒
    /// </summary>
    /// <param name="tenant">租户</param>
    /// <param name="context">调用上下文</param>
    /// <returns>没有到期时间为空；参数读不出即失败</returns>
    private async Task<Result<Maybe<TenantExpiryReminderResponse>>> ExpiryReminderOfAsync(SysTenant tenant, InvocationContext context)
    {
        // 长期有效的租户不会有到期提醒
        if (tenant.ExpiresAt is not { } expiresAt)
        {
            return Maybe.None<TenantExpiryReminderResponse>();
        }

        var read = await ExpiryReminderSettings.ReadAsync(context).ConfigureAwait(false);
        if (!read.TryGetValue(out var settings))
        {
            return read.Error!;
        }

        var tenantId = tenant.TenantId;
        var records = await reminders.ListAsync(
            EntityQuery.All<SysTenantExpiryReminder>().Where(new Specification<SysTenantExpiryReminder>(r => r.TenantId == tenantId)),
            context.CancellationToken).ConfigureAwait(false);
        // 只取针对当前到期时间的记录：续期之后从头算，以前发过的不列
        var sent = records.Where(r => TenantExpiryReminderJob.SameInstant(r.ExpiresAt, expiresAt))
            .OrderBy(static r => r.CreatedAt)
            .Select(r => new TenantExpiryReminderItem(r.Days, r.CreatedAt, r.RecipientCount, r.PlatformRecipientCount, r.ErrorCode, StoredErrors.Text(context, r.ErrorMessageKey, r.ErrorArguments, r.ErrorMessage)))
            .ToList();
        var now = clock.GetUtcNow();
        // 提醒关着、租户不是正常状态或已经到期，就没有下一个提醒点
        var next = settings.IsEnabled && tenant.Status == TenantStatus.Active && expiresAt > now
            ? settings.NextOf(expiresAt, [.. sent.Select(static s => s.Days)], now)
            : null;
        return Maybe.Some(new TenantExpiryReminderResponse(settings.IsEnabled, settings.Days, sent, next?.Days, next?.At));
    }
}
