// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Caching;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Organization;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Organization.Domain.Services;
using XiHan.BasicApp.Organization.Infrastructure;
using XiHan.BasicApp.Organization.Queries;
using XiHan.BasicApp.Organization.Seeds;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Tenancy;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Messaging.Abstractions;
using XiHan.Framework.MultiTenancy.Abstractions;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Security.Abstractions;

[assembly: AppPackage("Organization", AppPackageRanks.Organization)]

namespace XiHan.BasicApp.Organization;

/// <summary>
/// 组织能力包（Tier 1）
/// </summary>
/// <remarks>
/// 部门树（闭包表）、岗位、用户部门归属；全部是租户库实体（<c>IMultiTenant</c>），只在租户侧管理，平台主体的菜单与操作里都没有
/// 数据范围「本部门及子部门」由 Access 后续批次用闭包表联查
/// </remarks>
public sealed class OrganizationFeature : IFeature
{
    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "organization",
        Package = "XiHan.BasicApp.Organization",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Stable,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(OrganizationCapabilities.Organization, OrganizationCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(MultiTenancyCapabilities.Context, MultiTenancyCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
            new CapabilityRequirement(IdentityCapabilities.Identity, IdentityCapabilities.Version),
            new CapabilityRequirement(TenancyCapabilities.Tenancy, TenancyCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Permissions = OrganizationPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(OrganizationFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(OrganizationMessages.Catalog);
        context.Services.AddGeneratedRepositories();
        context.Services.AddScoped<DepartmentService>();
        context.Services.AddScoped<MembershipService>();
        context.Services.AddScoped<DepartmentSnapshots>();
        context.Services.AddCacheNamespace("organization", CacheValueAccess.ReadOnly);
        context.Services.AddScoped<PositionQueries>();
        context.Services.AddScoped<MembershipQueries>();
        // 第一个领域事件（方案 D7）：部门归属的加入与移出随写入进发件箱，信封的 subject 是用户
        context.Services.AddDomainEvent(Topics.OrganizationMembershipChanged, Topics.OrganizationMembershipChanged, PublicEventsJsonContext.Default.MembershipChanged, static e => e.UserId.ToString());
        // 也是公开事件：登记后 Webhook 订阅才列出，显示名在本包的消息目录
        context.Services.AddPublicEvent(Topics.OrganizationMembershipChanged);
        // 部门改名与换负责人：只给别的包用，不登记成公开事件，信封的 subject 是部门
        context.Services.AddDomainEvent(Topics.OrganizationDepartmentChanged, Topics.OrganizationDepartmentChanged, OrganizationJsonContext.Default.DepartmentChanged, static e => e.DepartmentId.ToString());
        // 通知按部门找人（含下级部门）
        context.Services.AddScoped<IRecipientSource, DepartmentRecipientSource>();
        context.Services.AddScoped<IOrganizationDirectory, OrganizationDirectory>();
        context.Services.AddScoped<IUserImportExtension, DepartmentUserImport>();
        context.Services.AddSeeder<DemoOrganizationSeeder>();
        context.Services.AddPermissionCatalog("organization", OrganizationPermissions.All);
        // 字段安全：实体由响应类型生成，读、建、改的规则由 Access 的中间件统一套用
        OrganizationFieldSecurity.Register(context.Services);
        context.Services.AddPageCatalog("organization", OrganizationPages.All);
        foreach (var permission in OrganizationPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        context.AddGeneratedOperations();
    }
}
