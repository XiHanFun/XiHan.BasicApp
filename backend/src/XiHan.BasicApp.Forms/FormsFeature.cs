// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Forms.Domain.Services;
using XiHan.BasicApp.Forms.Infrastructure;
using XiHan.BasicApp.Forms.Queries;
using XiHan.BasicApp.Forms.Seeds;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Security.Abstractions;

[assembly: AppPackage("Forms", AppPackageRanks.Module)]

namespace XiHan.BasicApp.Forms;

/// <summary>
/// 表单模块（Tier 3，可选）
/// </summary>
/// <remarks>
/// 零代码表单：表单模板（租户库实体，平台与各租户各自维护）用表单设计器编辑草稿、发布成不可改的版本；单据按流程实例保存提交的数据
/// 流程等消费方经 Contracts 的 <see cref="IFormRecords"/> 取已发布的模板、按字段权限校验提交的数据、建单据与写回单据、存取文件字段的附件；服务端只核对字段权限、值的形状、选项、附件与静态规则，表达式规则与联动只在前端生效
/// 字段的选项可以从来源取（<see cref="IFormOptionSource"/>）：自带用户、部门与字典，别的包登记自己的实现就多出一种
/// 宿主按 <c>BasicApp:Modules:Forms:Enabled</c> 决定是否装配；关掉后权限目录与页面登记都不在，没有 <see cref="IFormRecords"/> 的实现，流程不能绑定表单
/// </remarks>
public sealed class FormsFeature : IFeature
{
    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "forms",
        Package = "XiHan.BasicApp.Forms",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Preview,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(FormsCapabilities.Forms, FormsCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Permissions = FormsPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(FormsFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(FormsMessages.Catalog);
        context.Services.AddGeneratedRepositories();
        context.Services.AddScoped<FormTemplateService>();
        context.Services.AddScoped<FormTemplateQueries>();
        context.Services.AddScoped<FormAttachments>();
        context.Services.AddScoped<FormOptionCatalog>();
        // 设计器按登记的先后列出来源
        context.Services.AddScoped<IFormOptionSource, UserOptionSource>();
        context.Services.AddScoped<IFormOptionSource, DepartmentOptionSource>();
        context.Services.AddScoped<IFormOptionSource, DictOptionSource>();
        context.Services.AddScoped<IFormRecords, FormRecords>();
        context.Services.AddPermissionCatalog("forms", FormsPermissions.All);
        // 字段安全：实体由响应类型生成，读与新建的规则由 Access 的中间件统一套用
        FormsFieldSecurity.Register(context.Services);
        context.Services.AddPageCatalog("forms", FormsPages.All);
        context.Services.AddSeeder<DemoFormTemplateSeeder>();
        context.Services.AddSeeder<DemoFormLibrarySeeder>();
        foreach (var permission in FormsPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        context.AddGeneratedOperations();
    }
}
