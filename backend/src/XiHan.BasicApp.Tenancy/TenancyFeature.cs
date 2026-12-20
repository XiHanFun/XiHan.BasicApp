// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Caching;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.BasicApp.Tenancy.Infrastructure;
using XiHan.BasicApp.Tenancy.Jobs;
using XiHan.BasicApp.Tenancy.Queries;
using XiHan.BasicApp.Tenancy.Seeds;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Messaging.Abstractions;
using XiHan.Framework.MultiTenancy.Abstractions;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Scheduling.Abstractions;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Security.Abstractions;

[assembly: AppPackage("Tenancy", AppPackageRanks.Tenancy)]

namespace XiHan.BasicApp.Tenancy;

/// <summary>
/// 租户能力包（Tier 1）
/// </summary>
/// <remarks>
/// <see cref="Domain.Entities.SysTenant"/> 业务实体、开通 / 启停 / 删除时同步框架租户目录、租户管理员初始化、租户成员（给 Identity 提供 <see cref="ITenantMembershipResolver"/>，切换租户与模仿按它判能否进入）、
/// 套餐与白名单（给 Access 提供 <see cref="IEditionGate"/>，有效权限与白名单求交）、套餐与演示租户种子
/// 套餐的价格 / 配额、我的订阅、所有权转移、分库开通随后续批次加入；租户目录与解析本身由框架 <c>MultiTenancy.Database</c> 提供
/// </remarks>
public sealed class TenancyFeature : IFeature
{
    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "tenancy",
        Package = "XiHan.BasicApp.Tenancy",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Stable,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(TenancyCapabilities.Tenancy, TenancyCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(MultiTenancyCapabilities.Context, MultiTenancyCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
            new CapabilityRequirement(IdentityCapabilities.Identity, IdentityCapabilities.Version),
            new CapabilityRequirement(SchedulingCapabilities.Jobs, SchedulingCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Permissions = TenancyPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(TenancyFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(TenancyMessages.Catalog);

        // 公开事件（Contracts 的 PublicEvents）：随租户写入进发件箱，主体是租户 ID；登记后 Webhook 订阅才列出，显示名在本包的消息目录
        context.Services.AddDomainEvent(Topics.TenancyTenantCreated, Topics.TenancyTenantCreated, PublicEventsJsonContext.Default.TenantCreated, static e => e.TenantId);
        context.Services.AddPublicEvent(Topics.TenancyTenantCreated);
        context.Services.AddGeneratedRepositories();
        context.Services.AddScoped<TenantService>();
        context.Services.AddScoped<TenantDomains>();
        context.Services.AddScoped<ITenantDomainResolver>(static sp => sp.GetRequiredService<TenantDomains>());
        context.Services.AddScoped<TenantQueries>();
        context.Services.AddScoped<ITenantMembershipResolver, TenantMembershipResolver>();
        context.Services.AddScoped<EditionService>();
        context.Services.AddScoped<TenantQuotas>();
        context.Services.AddScoped<TenantAdmins>();
        context.Services.AddScoped<ITenantDirectory, TenantDirectory>();
        context.Services.AddScoped<ITenantQuota>(static sp => sp.GetRequiredService<TenantQuotas>());
        context.Services.AddSingleton<EditionGate>();
        context.Services.AddSingleton<IEditionGate>(static sp => sp.GetRequiredService<EditionGate>());
        context.Services.AddScoped<IPermissionReferences, EditionPermissionReferences>();
        context.Services.AddSeeder<EditionSeeder>();
        context.Services.AddSeeder<DemoTenantSeeder>();
        context.Services.AddSeeder<DemoTenancySeeder>();
        context.Services.AddJob<TenantExpiryJob>(new JobName(TenantExpiryJob.Name), TenantExpiryJob.Schedule);

        // 到期提醒：到期前按参数的提醒点发给租户管理员与平台运营，每个到期时间的每个提醒点只发一次
        context.Services.AddConfigCatalog("tenancy", [ExpiryReminderSettings.Config]);
        context.Services.AddJob<TenantExpiryReminderJob>(new JobName(TenantExpiryReminderJob.Name), TenantExpiryReminderJob.Schedule);
        context.Services.AddPermissionCatalog("tenancy", TenancyPermissions.All);
        // 字段安全：实体由响应类型生成，读、建、改的规则由 Access 的中间件统一套用
        TenancyFieldSecurity.Register(context.Services);
        // 缓存管理只开放登记过的命名空间；套餐门控的缓存，属授权数据，只许删、不许改写
        context.Services.AddCacheNamespace("tenancy", CacheValueAccess.ReadOnly);
        context.Services.AddPageCatalog("tenancy", TenancyPages.All);
        foreach (var permission in TenancyPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        context.AddGeneratedOperations();
    }
}
