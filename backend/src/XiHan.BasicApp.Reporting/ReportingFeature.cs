// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Caching;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.BasicApp.Reporting.Infrastructure;
using XiHan.BasicApp.Reporting.Queries;
using XiHan.BasicApp.Reporting.Seeds;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Permissions;

[assembly: AppPackage("Reporting", AppPackageRanks.Module)]

namespace XiHan.BasicApp.Reporting;

/// <summary>
/// 报表模块（Tier 3，可选）
/// </summary>
/// <remarks>
/// 报表（平台库实体，平台全局报表与租户私有报表）的草稿、发布版本与按编码解析，报表数据集的注册表、目录与取数门卫；设计、计算字段、筛选、聚合与展示都在浏览器里完成，本包没有作业与普通端点
/// 数据集由各包经 Contracts 的 <see cref="ReportDatasetServiceCollectionExtensions.AddReportDataset{TDataset}"/> 登记，注册表的构造登记为启动核对：定义不合法、编码重复、权限码没登记或作用侧不覆盖即启动失败
/// 报表分类是内建平台字典 <c>reporting.report-categories</c>；一次取数的行数上限读 <see cref="ReportingOptions"/>
/// 宿主按 <c>BasicApp:Modules:Reporting:Enabled</c> 决定是否装配；关掉后权限目录与页面登记都不在，菜单种子删掉报表各页，前端模块随菜单不再出现
/// </remarks>
public sealed class ReportingFeature : IFeature
{
    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "reporting",
        Package = "XiHan.BasicApp.Reporting",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Preview,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(ReportingCapabilities.Reporting, ReportingCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Permissions = ReportingPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(ReportingFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(ReportingMessages.Catalog);
        context.Services.AddGeneratedRepositories();
        context.Services.AddSingleton(ReportingOptions.FromConfiguration(context.Configuration));
        context.Services.AddSingleton<ReportDatasetRegistry>();

        // 构造一次注册表：数据集定义不合法、编码重复或权限码对不上在启动阶段就失败，而不是等到第一个请求
        context.AddStartupCheck(static services => _ = services.GetRequiredService<ReportDatasetRegistry>());
        context.Services.AddScoped<ReportService>();
        context.Services.AddScoped<ReportDefinitionValidator>();
        context.Services.AddScoped<ReportVersionService>();
        context.Services.AddScoped<ReportResolver>();
        context.Services.AddScoped<ReportDatasetGate>();
        context.Services.AddScoped<ReportQueries>();
        context.Services.AddSeeder<DemoReportSeeder>();
        context.Services.AddSeeder<DemoReportStatesSeeder>();
        context.Services.AddSeeder<DemoReportScreensSeeder>();
        context.Services.AddSingleton<IPolicy>(static services => AnyPermissionPolicy.DatasetCatalog(services.GetRequiredService<IPermissionChecker>()));
        context.Services.AddSingleton<IPolicy>(static services => AnyPermissionPolicy.DatasetQuery(services.GetRequiredService<IPermissionChecker>()));
        context.Services.AddCacheNamespace("reporting", CacheValueAccess.Editable);
        context.Services.AddPermissionCatalog("reporting", ReportingPermissions.All);
        // 字段安全：实体由响应类型生成，读、建、改的规则由 Access 的中间件统一套用
        ReportingFieldSecurity.Register(context.Services);
        context.Services.AddPageCatalog("reporting", ReportingPages.All);
        context.Services.AddDictCatalog("reporting", [ReportService.Categories]);
        foreach (var permission in ReportingPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        context.AddGeneratedOperations();
    }
}
