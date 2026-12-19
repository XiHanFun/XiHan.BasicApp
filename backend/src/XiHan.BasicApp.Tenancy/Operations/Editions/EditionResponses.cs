// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;

namespace XiHan.BasicApp.Tenancy.Operations.Editions;

/// <summary>
/// 套餐的响应形态：列表项与详情里的基本信息共用
/// </summary>
/// <param name="Id">主键</param>
/// <param name="Code">编码</param>
/// <param name="Name">名称</param>
/// <param name="Description">说明</param>
/// <param name="IsDefault">是否新租户的缺省套餐</param>
/// <param name="Order">排序号</param>
/// <param name="PermissionCount">白名单里的权限数</param>
/// <param name="TenantCount">绑定它的租户数</param>
/// <param name="UserLimit">席位上限；为空不限</param>
/// <param name="StorageLimitMb">存储空间上限（MB）；为空不限</param>
/// <param name="Price">价格（两位小数）；为空不标价</param>
/// <param name="BillingPeriodMonths">计费周期（月）；为空不标周期</param>
/// <param name="IsFree">是否免费套餐（免费套餐不能标价）</param>
/// <param name="CreatedAt">创建时间（UTC）</param>
/// <param name="Status">状态</param>
public sealed record EditionResponse(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    bool IsDefault,
    int Order,
    int PermissionCount,
    int TenantCount,
    DateTimeOffset CreatedAt,
    int? UserLimit,
    long? StorageLimitMb,
    decimal? Price,
    int? BillingPeriodMonths,
    bool IsFree,
    EditionStatus Status)
{
    /// <summary>
    /// 由实体与计数投影
    /// </summary>
    /// <param name="edition">套餐</param>
    /// <param name="permissionCount">白名单里的权限数</param>
    /// <param name="tenantCount">绑定它的租户数</param>
    /// <returns>套餐的响应</returns>
    public static EditionResponse From(SysEdition edition, int permissionCount, int tenantCount)
    {
        ArgumentNullException.ThrowIfNull(edition);
        return new EditionResponse(edition.Id, edition.Code, edition.Name, edition.Description, edition.IsDefault, edition.Order, permissionCount, tenantCount, edition.CreatedAt, edition.UserLimit, edition.StorageLimitMb, edition.Price, edition.BillingPeriodMonths, edition.IsFree, edition.Status);
    }
}

/// <summary>
/// <c>editions.list</c> 的响应：全部套餐，按排序号、编码排列
/// </summary>
/// <param name="Items">套餐</param>
public sealed record EditionsResponse(IReadOnlyList<EditionResponse> Items);

/// <summary>
/// 套餐详情
/// </summary>
/// <remarks>
/// <c>editions.get / create / set-permissions</c> 的响应
/// </remarks>
/// <param name="Edition">套餐</param>
/// <param name="Permissions">白名单（权限码，排序）</param>
public sealed record EditionDetailResponse(EditionResponse Edition, IReadOnlyList<string> Permissions)
{
    /// <summary>
    /// 读白名单与绑定租户数，组装详情
    /// </summary>
    /// <param name="service">套餐域服务</param>
    /// <param name="edition">套餐</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>套餐详情</returns>
    public static async Task<EditionDetailResponse> LoadAsync(EditionService service, SysEdition edition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(edition);
        var permissions = await service.PermissionsOfAsync(edition.Id, cancellationToken).ConfigureAwait(false);
        var tenants = await service.TenantsUsingAsync(edition.Id, cancellationToken).ConfigureAwait(false);
        return new EditionDetailResponse(EditionResponse.From(edition, permissions.Count, tenants.Count), permissions);
    }
}
