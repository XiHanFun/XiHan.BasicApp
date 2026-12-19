// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Caching;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.BasicApp.Settings.Infrastructure;
using XiHan.BasicApp.Settings.Queries;
using XiHan.BasicApp.Settings.Seeds;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.MultiTenancy.Abstractions;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Security.Abstractions;

[assembly: AppPackage("Settings", AppPackageRanks.Platform)]

namespace XiHan.BasicApp.Settings;

/// <summary>
/// 设置能力包（Tier 2）
/// </summary>
/// <remarks>
/// 系统参数（平台值与租户覆盖、加密值）、字典与树形字典项、业务编号规则与永久发号记录
/// 全部是平台库实体，按 <c>OwnerTenantId</c> 分平台与租户两侧：读共享、写只本侧。对外经 Contracts 的 <see cref="IConfigValueReader"/>、<see cref="IDictItemReader"/> 与 <see cref="INumberGenerator"/>
/// </remarks>
public sealed class SettingsFeature : IFeature
{
    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "settings",
        Package = "XiHan.BasicApp.Settings",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Stable,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(SettingsCapabilities.Settings, SettingsCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(MultiTenancyCapabilities.Context, MultiTenancyCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Permissions = SettingsPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(SettingsFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 文案与由实体生成的仓储，后面的服务都要用
        context.Services.AddMessageCatalog(SettingsMessages.Catalog);
        context.Services.AddGeneratedRepositories();
        // 参数与字典的读取：缓存与内建字典目录全程一份；别的包只经 Contracts 的接口来读
        context.Services.AddScoped<ConfigValues>();
        context.Services.AddSingleton<ConfigEntries>();
        context.Services.AddSingleton<DictOptionSets>();
        context.Services.AddSingleton<DictCatalog>();
        context.Services.AddSingleton<IDictItemReader, DictItemReader>();
        context.Services.AddCacheNamespace("settings", CacheValueAccess.ReadOnly);
        context.Services.AddScoped<IConfigValueReader, ConfigValueReader>();
        context.Services.AddScoped<IBusinessClock, BusinessClock>();
        // 字典与编号的域服务：号段放在进程内存里发，所以全程一份
        context.Services.AddScoped<DictService>();
        context.Services.AddScoped<NumberingRuleService>();
        context.Services.AddSingleton<NumberSegments>();
        context.Services.AddScoped<INumberGenerator, NumberGenerator>();
        // 列表查询与站点品牌；站点资料与业务时区这两个参数由本包登记成内建参数
        context.Services.AddScoped<ConfigQueries>();
        context.Services.AddScoped<SiteProfiles>();
        context.Services.AddScoped<ISiteBrand, SiteBrand>();
        context.Services.AddConfigCatalog("settings", [SiteSettings.Config, BusinessClock.Config]);
        context.Services.AddScoped<DictQueries>();
        context.Services.AddScoped<DictItemQueries>();
        context.Services.AddScoped<NumberingRuleQueries>();
        context.Services.AddScoped<NumberingAllocationQueries>();
        // 前两份按登记对齐内建参数与内建字典，总要写；后三份是演示数据，打开演示开关才写
        context.Services.AddSeeder<ConfigCatalogSeeder>();
        context.Services.AddSeeder<DictCatalogSeeder>();
        context.Services.AddSeeder<DemoDictSeeder>();
        context.Services.AddSeeder<DemoConfigSeeder>();
        context.Services.AddSeeder<DemoNumberingSeeder>();
        // 权限目录与页面登记：角色授权、菜单种子都由它们派生
        context.Services.AddPermissionCatalog("settings", SettingsPermissions.All);
        // 字段安全：实体由响应类型生成，读、建、改的规则由 Access 的中间件统一套用
        SettingsFieldSecurity.Register(context.Services);
        context.Services.AddPageCatalog("settings", SettingsPages.All);
        foreach (var permission in SettingsPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        // 操作最后登记，它们引用的权限码已经在上面登记过
        context.AddGeneratedOperations();
    }
}
