// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Access.Middleware;
using XiHan.BasicApp.Access.Operations.ConstraintRules;
using XiHan.BasicApp.Access.Operations.Policies;
using XiHan.BasicApp.Access.Operations.Roles;
using XiHan.BasicApp.Access.Queries;
using XiHan.BasicApp.Access.Seeds;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Caching;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.MultiTenancy.Abstractions;
using XiHan.Framework.MultiTenancy.Abstractions.Resolution;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Authorization;
using XiHan.Framework.Security.Abstractions.Conditions;
using XiHan.Framework.Security.Abstractions.Permissions;

[assembly: AppPackage("Access", AppPackageRanks.Access)]

namespace XiHan.BasicApp.Access;

/// <summary>
/// 授权能力包（Tier 1）
/// </summary>
/// <remarks>
/// 角色与成员、角色授予（写框架 <c>PermissionGrantRecord</c>，判定仍由框架 <c>PermissionChecker</c> 完成）、权限目录（汇总各包登记）、菜单（种子汇总各包页面登记，<c>menus.*</c> 调展示、建目录与外链）、<c>auth.permissions</c>
/// 给 Identity 提供 <see cref="IUserRoleResolver"/>（登录 / 刷新把用户的角色 ID 放进令牌）与 <see cref="ITwoFactorRequirement"/>（角色上的「要求开启双因素」）。套餐门控：<see cref="EditionPermissionFilter"/> 接进框架的权限判定，<c>auth.permissions</c> 与权限目录同样按套餐白名单收窄
/// Deny、授予与指派的有效期、用户直接授权与用户级数据范围由 <see cref="AccessPermissionFilter"/> 与 <see cref="DataScopeResolver"/> 接进判定；字段安全由 <see cref="FieldSecurityResolver"/> 实现 <see cref="IFieldSecurity"/>，各包在投影、查询与写入处套用；角色继承、委托、ABAC 随后续批次加入
/// </remarks>
public sealed class AccessFeature : IFeature
{
    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "access",
        Package = "XiHan.BasicApp.Access",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Stable,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(AccessCapabilities.Access, AccessCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(MultiTenancyCapabilities.Context, MultiTenancyCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
            new CapabilityRequirement(IdentityCapabilities.Identity, IdentityCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Pipeline =
            [
                new PipelineContribution(typeof(AccessPolicyMiddleware).FullName!, PipelineStage.Tenant) { After = [typeof(TenantResolutionMiddleware).FullName!] },
                new PipelineContribution(typeof(PermissionConditionMiddleware).FullName!, PipelineStage.Authorize) { After = [typeof(AuthorizationMiddleware).FullName!] },
                new PipelineContribution(typeof(StepUpRuleMiddleware).FullName!, PipelineStage.Authorize) { After = [typeof(AuthorizationMiddleware).FullName!] },
            ],
            Permissions = AccessPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(AccessFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(AccessMessages.Catalog);
        context.Services.AddSingleton(AccessOptions.FromConfiguration(context.Configuration));
        context.Services.AddConditionAttributes([.. AccessConditionAttributes.All]);
        context.Services.AddSingleton<PermissionConditions>();
        context.Services.AddSingleton<ConditionDecider>();
        context.Services.AddScoped<PermissionConditionService>();
        context.Services.AddScoped<ConditionInsightService>();
        context.Services.AddSingleton<AccessPolicies>();
        context.Services.AddSingleton<IPolicy, PermissionRequestCandidatesPolicy>();
        context.Services.AddSingleton<AccessPolicyEvaluator>();
        context.Services.AddScoped<AccessPolicyService>();
        context.Services.AddScoped<AccessPolicyTrialService>();
        context.Services.AddScoped<AccessPolicyProjection>();
        context.Services.AddScoped<AccessPolicyQueries>();
        context.Services.AddSingleton<LoginBans>();
        context.Services.AddSingleton<ConstraintRules>();
        context.Services.AddScoped<ConstraintEnforcer>();
        context.Services.AddScoped<ConstraintRuleService>();
        context.Services.AddScoped<ConstraintRuleProjection>();
        context.Services.AddScoped<ConstraintRuleQueries>();
        // 运营配置的二次验证：规则只能比代码声明的更严，由 Authorize 阶段的中间件补判
        context.Services.AddSingleton<StepUpRules>();
        context.Services.AddScoped<StepUpRuleService>();
        context.Services.AddScoped<StepUpRuleQueries>();
        context.Services.AddScoped<SessionRoleQueries>();
        // 会话的角色激活（动态职责分离）：Identity 在每个签发令牌的地方调用
        context.Services.AddScoped<ISessionRoleActivator, SessionRoleActivator>();
        // 登录时机的访问策略与登录失败自动封禁：Identity 在登录链路上调用
        context.Services.AddScoped<ILoginGuard, LoginDefense>();
        // 封禁成立时发到平台的机器人群，群里能直接解除
        context.Services.AddSingleton<LoginBanAlert>();
        context.Services.AddBotAction<LiftLoginBanAction>();
        // 模仿的权限上限：Identity 在发起模仿时调用
        context.Services.AddSingleton<IImpersonationGuard, ImpersonationPrivilegeGuard>();
        context.Services.AddGeneratedRepositories();
        context.Services.AddSingleton<PermissionCatalog>();
        context.Services.AddScoped<RoleService>();
        context.Services.AddScoped<RoleAssignmentService>();
        context.Services.AddScoped<UserGrantService>();
        // 主账号管理自己外部主体下的子账号
        context.Services.AddScoped<SubAccountPermissionService>();
        context.Services.AddScoped<SubAccountService>();
        context.Services.AddScoped<SubAccountQueries>();
        context.Services.AddScoped<MenuService>();
        context.Services.AddScoped<MenuAligner>();
        context.Services.AddScoped<IPermissionReferences, AccessPermissionReferences>();
        context.Services.AddScoped<IPageMenuAligner>(static sp => sp.GetRequiredService<MenuAligner>());
        context.Services.AddScoped<RoleGrants>();
        context.Services.AddScoped<UserGrants>();
        context.Services.AddScoped<PermissionRuleWriter>();
        context.Services.AddScoped<UserDataScopeService>();
        context.Services.AddScoped<DataScopeDimensionValueService>();
        context.Services.AddSingleton<FieldSecurityCatalog>();
        context.Services.AddSingleton<FieldSecurityRules>();
        context.Services.AddScoped<FieldSecurityService>();
        context.Services.AddScoped<FieldSecurityQueries>();
        context.Services.AddScoped<IFieldSecurity, FieldSecurityResolver>();
        context.Services.AddSingleton<FieldSecurityBindings>();
        context.Services.AddScoped<IOperationResponseFilter, FieldSecurityResponseFilter>();
        context.Services.AddScoped<EffectivePermissions>();
        context.Services.AddSingleton<PermissionRules>();
        context.Services.AddSingleton<RoleAssignments>();
        context.Services.AddSingleton<RoleHierarchy>();
        context.Services.AddSingleton<Delegations>();
        context.Services.AddSingleton<GrantEvaluator>();
        context.Services.AddScoped<RoleHierarchyService>();
        context.Services.AddScoped<RoleHierarchyReader>();
        context.Services.AddScoped<DelegationService>();
        context.Services.AddScoped<DelegationQueries>();
        // 授权申请：提交即经审批业务服务发起流程（Workflow 关掉时没有服务，列表照常、提交报审批未启用），结论与中止经审批业务处理器回写
        context.Services.AddScoped<PermissionRequestStore>();
        context.Services.AddScoped<PermissionRequestService>();
        context.Services.AddScoped<ConstraintApprovalRouter>();
        context.Services.AddWorkflowBusiness<PermissionRequestApprovalHandler>();
        // 上级角色与委托给出的授予（存储没命中时框架来问），之后照常经下面的过滤器收窄
        context.Services.AddSingleton<IPermissionGrantSource, AccessGrantSource>();
        // 先按本包规则收窄（Deny、有效期、此刻算数的角色），再按套餐白名单收窄
        context.Services.AddSingleton<IPermissionFilter, AccessPermissionFilter>();
        context.Services.AddSingleton<IPermissionFilter, EditionPermissionFilter>();
        context.Services.AddScoped<RoleQueries>();
        context.Services.AddScoped<IUserRoleResolver, UserRoleResolver>();
        context.Services.AddScoped<ITwoFactorRequirement, RoleTwoFactorRequirement>();
        context.Services.AddScoped<RoleDataScopeService>();
        context.Services.AddScoped<IDataScopeResolver, DataScopeResolver>();
        // 通知按角色找人（此刻有效的直接指派）
        context.Services.AddScoped<IRecipientSource, RoleRecipientSource>();
        context.Services.AddScoped<IRoleMemberDirectory, RoleMemberDirectory>();
        context.Services.AddScoped<IUserImportExtension, RoleUserImport>();
        context.Services.AddScoped<ITenantInitializer, TenantRoleInitializer>();
        context.Services.AddSeeder<PlatformRoleSeeder>();
        context.Services.AddSeeder<MenuSeeder>();
        context.Services.AddSeeder<AccessPolicySeeder>();
        context.Services.AddSeeder<DemoAccessSeeder>();
        context.Services.AddSeeder<DemoAccessPolicySeeder>();
        context.Services.AddSeeder<DemoAccessRulesSeeder>();
        context.Services.AddSeeder<DemoAccessGrantsSeeder>();
        context.Services.AddPermissionCatalog("access", AccessPermissions.All);
        // 字段安全：实体由响应类型生成，读、建、改的规则由 Access 的中间件统一套用
        AccessFieldSecurity.Register(context.Services);
        // 缓存管理只开放登记过的命名空间；授权规则、指派与封禁的缓存，改写会让判定与库不一致，只许删、不许改写
        context.Services.AddCacheNamespace("access", CacheValueAccess.ReadOnly);
        context.Services.AddPageCatalog("access", AccessPages.All);
        context.Services.AddPageCatalog(AccessPages.AboutPackage, AccessPages.About);
        context.Services.AddConfigCatalog("access", [LoginAutoBanSettings.Config, SubAccountSettings.Config]);
        foreach (var permission in AccessPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        // 访问策略：认证与租户解析之后（平台层先判，平台拦下不看租户层）
        context.AddMiddleware<AccessPolicyMiddleware>(PipelineStage.Tenant);
        context.Pipeline.After<AccessPolicyMiddleware, TenantResolutionMiddleware>();

        // 权限条件按请求属性判定：框架授权之后、校验之前
        context.AddMiddleware<PermissionConditionMiddleware>(PipelineStage.Authorize);
        // 字段安全：各包绑定的读、建、改操作在工作单元里统一套规则（修改时取原记录与操作同一个事务）
        context.AddMiddleware<FieldSecurityMiddleware>(PipelineStage.Handle);
        context.Pipeline.After<PermissionConditionMiddleware, AuthorizationMiddleware>();
        // 运营配置的二次验证：框架授权（含代码声明的二次验证）之后
        context.AddMiddleware<StepUpRuleMiddleware>(PipelineStage.Authorize);
        context.Pipeline.After<StepUpRuleMiddleware, AuthorizationMiddleware>();
        context.AddGeneratedOperations();
    }
}
