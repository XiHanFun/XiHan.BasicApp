// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Conditions;

namespace XiHan.BasicApp.Access.Seeds;

/// <summary>
/// 演示访问规则种子：访问策略、约束规则、字段安全与二次验证规则
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 20 + 7（排在演示角色与演示策略之后），<c>BasicApp:Seed:EnableDemoData</c> 打开才写
/// 演示租户的访问策略覆盖四种动作、启停与生效窗口（已过期、未生效），条件都落在文档保留网段、实习生角色或开放接口上，访客正常访问不会命中拒绝；平台一侧另有开放接口限流与一条停用的封禁
/// 约束规则覆盖五种类型与四种违规处理，有启用、停用、已过期与未生效的；字段安全按角色、成员与部门覆盖六种脱敏方式与启停
/// 常用演示账号（各租户管理员、<c>manager</c>、<c>lead</c>、<c>hr</c>）持有的角色与所在部门上不放字段规则与条件；二次验证规则只收紧写操作，不碰模仿登录与本人的开放接口凭证
/// 运营数据只首写：策略与约束按所属侧与编码、字段规则按目标与字段、二次验证规则按操作（都含已删除的），写过的不动、删掉的不补
/// </remarks>
/// <param name="runner">按租户发起调用的运行器（演示租户一侧的规则要读部门）</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
public sealed class DemoAccessRulesSeeder(ITenantScopeRunner runner, SeedOptions options, TimeProvider clock) : ISeeder
{
    private const string Demo = DemoRoster.TenantId;
    private const string Platform = TenantIds.Platform;

    private static readonly PolicyPlan[] _policies =
    [
        new(Demo, "demo.block-test-net", "封禁可疑网段", "来自文档保留网段 192.0.2.0/24 的请求一律拒绝。", AccessPolicyAction.Deny, AccessPolicyStatus.Active, 10, null, null, "preset.ip-blacklist", "演示：保留网段不会出现在真实访问里",
            [new(0, AccessConditionAttributes.EnvironmentIp, ConditionOperator.In, false, "192.0.2.0/24", "可疑网段")], null),
        new(Demo, "demo.intern-no-export", "实习生禁止导出", "持有实习生角色的成员不能调用任何导出类操作。", AccessPolicyAction.Deny, AccessPolicyStatus.Active, 20, null, null, null, "演示：实习生角色已停用，规则保留",
            [
                new(0, AccessConditionAttributes.SubjectRoleCodes, ConditionOperator.In, false, DemoRoster.InternRole, "实习生"),
                new(0, AccessConditionAttributes.ResourcePermissionCodes, ConditionOperator.EndsWith, false, ".export", "导出类权限"),
            ], null),
        new(Demo, "demo.openapi-rate-limit", "开放接口限流", "开放接口按凭证每分钟最多 600 次。", AccessPolicyAction.RateLimit, AccessPolicyStatus.Active, 30, null, null, null, "演示：只作用于开放接口调用",
            [new(0, AccessConditionAttributes.EnvironmentClientKind, ConditionOperator.Equals, false, AccessPolicyTemplates.OpenApiClientKind, "开放接口")], new AccessPolicyRateLimit(600, 60, AccessPolicyRateLimitPartition.Credential)),
        new(Demo, "demo.office-allow", "办公网放行", "研发办公网 10.20.0.0/16 来的请求直接放行，不再看后面的拒绝策略。", AccessPolicyAction.Allow, AccessPolicyStatus.Active, 5, null, null, null, "演示：办公网段",
            [new(0, AccessConditionAttributes.EnvironmentIp, ConditionOperator.In, false, "10.20.0.0/16", "办公网")], null),
        new(Demo, "demo.finance-off-hours", "财务非工作时间拒绝", "财务角色在 08:00–20:00 之外不能访问。", AccessPolicyAction.Deny, AccessPolicyStatus.Disabled, 40, null, null, "preset.off-hours", "演示：试行一周后停用",
            [
                new(0, AccessConditionAttributes.SubjectRoleCodes, ConditionOperator.In, false, DemoRoster.FinanceRole, "财务"),
                new(0, AccessConditionAttributes.EnvironmentTime, ConditionOperator.Between, true, "08:00,20:00", "工作时间之外"),
            ], null),
        new(Demo, "demo.year-end-freeze", "年终结账冻结参数", "结账期间禁止修改系统参数与单据编号规则。", AccessPolicyAction.Deny, AccessPolicyStatus.Active, 15, -25, -18, null, "演示：结账已结束，策略过期",
            [new(0, AccessConditionAttributes.ResourcePermissionCodes, ConditionOperator.In, false, "settings.configs.update,settings.numbering-rules.update", "参数与编号规则的修改")], null),
        new(Demo, "demo.holiday-log", "假期访问留痕", "下周假期期间的周末访问全部记录。", AccessPolicyAction.LogOnly, AccessPolicyStatus.Active, 60, 10, 17, null, "演示：尚未生效",
            [new(0, AccessConditionAttributes.EnvironmentWeekday, ConditionOperator.In, false, "6,7", "周末")], null),
        new(Platform, "ops.tenant-openapi-rate", "租户开放接口限流", "平台一侧的开放接口按凭证每分钟最多 3000 次。", AccessPolicyAction.RateLimit, AccessPolicyStatus.Active, 30, null, null, null, "演示：只作用于开放接口调用",
            [new(0, AccessConditionAttributes.EnvironmentClientKind, ConditionOperator.Equals, false, AccessPolicyTemplates.OpenApiClientKind, "开放接口")], new AccessPolicyRateLimit(3000, 60, AccessPolicyRateLimitPartition.Credential)),
        new(Platform, "ops.legacy-isv-block", "封禁旧集成商出口", "旧集成服务商合同到期后封禁它的出口地址。", AccessPolicyAction.Deny, AccessPolicyStatus.Disabled, 20, null, null, "preset.ip-blacklist", "演示：对方已下线，规则停用",
            [new(0, AccessConditionAttributes.EnvironmentIp, ConditionOperator.In, false, "192.0.2.128/25", "旧集成商出口")], null),
    ];

    private static readonly ConstraintPlan[] _constraints =
    [
        new(Demo, "demo.ssd-sales-finance", "销售与财务分离", ConstraintType.Ssd, ConstraintTargetType.Role, 1, ConstraintViolationAction.RequireApproval, 10, ConstraintRuleStatus.Active, null, null,
            "同一人不能同时是销售与财务，确需兼任走授权审批。", [DemoRoster.SalesRole, DemoRoster.FinanceRole], []),
        new(Demo, "demo.dsd-finance-auditor", "财务与审计不同时激活", ConstraintType.Dsd, ConstraintTargetType.Role, 1, ConstraintViolationAction.Warning, 20, ConstraintRuleStatus.Active, null, null,
            "同时持有财务与审计员的成员，一次会话里两者同时激活即提醒。", [DemoRoster.FinanceRole, DemoRoster.AuditorRole], []),
        new(Demo, "demo.mutex-account-role", "建账号与分配角色互斥", ConstraintType.MutualExclusion, ConstraintTargetType.Permission, 1, ConstraintViolationAction.Log, 30, ConstraintRuleStatus.Active, null, null,
            "新建账号与分配角色不宜由同一人持有，先只记录。", ["identity.users.create", "access.roles.assign"], []),
        new(Demo, "demo.cardinality-auditor", "审计员不超过 3 人", ConstraintType.Cardinality, ConstraintTargetType.Role, 3, ConstraintViolationAction.Deny, 40, ConstraintRuleStatus.Active, null, null,
            "审计员角色最多指派给 3 人。", [DemoRoster.AuditorRole], []),
        new(Demo, "demo.cardinality-songtao", "销售总监角色数上限", ConstraintType.Cardinality, ConstraintTargetType.User, 4, ConstraintViolationAction.Warning, 50, ConstraintRuleStatus.Active, null, null,
            "宋涛名下的角色超过 4 个时提醒复核。", ["songtao"], []),
        new(Demo, "demo.condition-hr-department", "人事专员限人事部", ConstraintType.Condition, ConstraintTargetType.Role, 1, ConstraintViolationAction.Warning, 60, ConstraintRuleStatus.Active, null, null,
            "人事专员只指派给主部门是人事部的成员，别的部门指派时提醒。", [DemoRoster.HrSpecialistRole],
            [new(0, AccessConditionAttributes.SubjectMainDepartmentCode, ConditionOperator.Equals, false, "hr", "主部门是人事部")]),
        new(Demo, "demo.ssd-sales-auditor", "销售与审计分离（停用）", ConstraintType.Ssd, ConstraintTargetType.Role, 1, ConstraintViolationAction.Deny, 70, ConstraintRuleStatus.Disabled, null, null,
            "审计改由外部机构承担后停用。", [DemoRoster.SalesRole, DemoRoster.AuditorRole], []),
        new(Demo, "demo.cardinality-finance-audit", "审计期间财务不超过 2 人", ConstraintType.Cardinality, ConstraintTargetType.Role, 2, ConstraintViolationAction.Deny, 80, ConstraintRuleStatus.Active, -28, -14,
            "年度审计期间临时限制财务角色人数，审计已结束。", [DemoRoster.FinanceRole], []),
        new(Demo, "demo.ssd-hr-auditor", "人事与审计分离", ConstraintType.Ssd, ConstraintTargetType.Role, 1, ConstraintViolationAction.Log, 90, ConstraintRuleStatus.Active, 7, null,
            "下周起人事专员与审计员不得兼任，先只记录。", [DemoRoster.HrSpecialistRole, DemoRoster.AuditorRole], []),
        new(Platform, "ops.ssd-operator-observer", "平台运维与审计分离", ConstraintType.Ssd, ConstraintTargetType.Role, 1, ConstraintViolationAction.Deny, 10, ConstraintRuleStatus.Active, null, null,
            "平台运维与平台审计不能由同一人兼任。", [DemoAccessSeeder.PlatformOperatorRoleCode, DemoAccessSeeder.PlatformObserverRoleCode], []),
    ];

    private static readonly FieldPlan[] _fields =
    [
        new(Demo, FieldSecurityTargetKind.Role, DemoRoster.FinanceRole, IdentityFieldSecurity.Users, "phoneNumber", FieldMaskStrategy.PartialMask, 3, 4, null, FieldRuleStatus.Active, "财务查看通讯录只露号段与尾号"),
        new(Demo, FieldSecurityTargetKind.Role, DemoRoster.SalesRole, IdentityFieldSecurity.Users, "email", FieldMaskStrategy.FullMask, null, null, null, FieldRuleStatus.Active, "销售不看同事的邮箱"),
        new(Demo, FieldSecurityTargetKind.Role, DemoRoster.SalesRole, IdentityFieldSecurity.Users, "phoneNumber", FieldMaskStrategy.PartialMask, 3, 4, null, FieldRuleStatus.Disabled, "已改为按部门限制，规则停用"),
        new(Demo, FieldSecurityTargetKind.Role, DemoRoster.AuditorRole, "auditing.login-logs", "clientIp", FieldMaskStrategy.Hash, null, null, null, FieldRuleStatus.Active, "审计比对来源，不看明文地址"),
        new(Demo, FieldSecurityTargetKind.Department, "mkt", IdentityFieldSecurity.Users, "realName", FieldMaskStrategy.Redact, null, null, "仅人事可见", FieldRuleStatus.Active, "市场中心不看真实姓名"),
        new(Demo, FieldSecurityTargetKind.Department, "sales", IdentityFieldSecurity.Users, "birthday", FieldMaskStrategy.Hidden, null, null, null, FieldRuleStatus.Active, "销售部不显示生日"),
        new(Demo, FieldSecurityTargetKind.Department, "fin", IdentityFieldSecurity.Sessions, "location", FieldMaskStrategy.FullMask, null, null, null, FieldRuleStatus.Active, "财务部查看在线用户不显示属地"),
        new(Demo, FieldSecurityTargetKind.Department, "ops", "auditing.login-logs", "userAgent", FieldMaskStrategy.Hidden, null, null, null, FieldRuleStatus.Active, "运维部的登录日志不显示客户端标识"),
        new(Demo, FieldSecurityTargetKind.User, "hejun", IdentityFieldSecurity.Users, "email", FieldMaskStrategy.None, null, null, null, FieldRuleStatus.Active, "可看不可改"),
        new(Demo, FieldSecurityTargetKind.User, "guoqiang", IdentityFieldSecurity.Users, "lastLoginIp", FieldMaskStrategy.Hash, null, null, null, FieldRuleStatus.Active, "只比对、不看明文"),
        new(Demo, FieldSecurityTargetKind.User, "songtao", IdentityFieldSecurity.Users, "remark", FieldMaskStrategy.Redact, null, null, "仅管理员可见", FieldRuleStatus.Active, null),
        new(Platform, FieldSecurityTargetKind.Role, DemoAccessSeeder.PlatformObserverRoleCode, IdentityFieldSecurity.Users, "phoneNumber", FieldMaskStrategy.PartialMask, 3, 4, null, FieldRuleStatus.Active, "平台审计只看号段与尾号"),
        new(Platform, FieldSecurityTargetKind.Role, DemoAccessSeeder.PlatformObserverRoleCode, IdentityFieldSecurity.Users, "email", FieldMaskStrategy.Hash, null, null, null, FieldRuleStatus.Active, "平台审计比对邮箱，不看明文"),
        new(Platform, FieldSecurityTargetKind.Role, DemoAccessSeeder.PlatformOperatorRoleCode, IdentityFieldSecurity.Users, "lastLoginIp", FieldMaskStrategy.FullMask, null, null, null, FieldRuleStatus.Active, "运维不看成员的登录地址"),
        new(Platform, FieldSecurityTargetKind.User, "platform.dev", IdentityFieldSecurity.Users, "phoneNumber", FieldMaskStrategy.Hidden, null, null, null, FieldRuleStatus.Disabled, "账号已停用，规则保留备查"),
    ];

    private static readonly StepUpRuleDefinition[] _stepUps =
    [
        new("users.delete", 600, "删除账号前 10 分钟内要验证过身份"),
        new("users.reset-password", 120, "重置他人密码收紧到 2 分钟"),
        new("roles.delete", 900, "删除角色前重新验证"),
        new("user-grants.grant", 900, "直接给成员授权前重新验证"),
        new("delegations.create", 900, "委托授权前重新验证"),
        new("sessions.revoke", 1800, "强制下线 30 分钟内验证过即可"),
        new("external-parties.delete", 1800, "删除外部主体前重新验证"),
        new("field-security.delete", 600, "删除字段规则前重新验证"),
    ];

    /// <inheritdoc />
    public string Name => "access.demo-rules";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 2) + 7;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 演示租户一侧在自己的事务里先写完，再写平台一侧：本调用先开了写事务，单写者的库上租户那一侧就写不进去
        var demo = await runner.RunAsync(Demo, ctx => new ValueTask<Result>(SeedSideAsync(Demo, ctx)), context.CancellationToken).ConfigureAwait(false);
        if (demo.IsFailure)
        {
            return demo;
        }

        var platform = await SeedSideAsync(Platform, context).ConfigureAwait(false);
        return platform.IsFailure ? platform : await SeedStepUpsAsync(context).ConfigureAwait(false);
    }

    /// <summary>
    /// 写入一侧的访问策略、约束与字段安全规则
    /// </summary>
    /// <param name="owner">所属侧：平台或演示租户</param>
    /// <param name="context">这一侧的调用上下文</param>
    /// <returns>哪一条写入失败就返回那个失败</returns>
    private async Task<Result> SeedSideAsync(string owner, InvocationContext context)
    {
        var services = context.Services;
        var cancellationToken = context.CancellationToken;
        var now = clock.GetUtcNow();
        // 计划里写的是编码与登录名，先取这一侧的角色、用户与部门换成 ID。平台一侧没有部门
        var roles = (await services.GetRequiredService<IRepository<SysRole, Guid>>().ListAsync(EntityQuery.All<SysRole>().Where(new Specification<SysRole>(r => r.OwnerTenantId == owner)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(static r => r.Code, static r => r.Id, StringComparer.Ordinal);
        var users = (await services.GetRequiredService<IRepository<SysUser, Guid>>().ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == owner)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(static u => u.UserName, static u => u.Id, StringComparer.Ordinal);
        var departments = owner == Platform
            ? new Dictionary<string, Guid>(StringComparer.Ordinal)
            : (await (await TenantScopedQuery.ForAsync<SysDepartment>(context).ConfigureAwait(false)).ToListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(static d => d.Code, static d => d.Id, StringComparer.Ordinal);

        // 三类规则依次写，各自判定哪些已经写过
        var policies = await SeedPoliciesAsync(owner, services, now, cancellationToken).ConfigureAwait(false);
        if (policies.IsFailure)
        {
            return policies;
        }

        var constraints = await SeedConstraintsAsync(owner, services, roles, users, now, cancellationToken).ConfigureAwait(false);
        return constraints.IsFailure ? constraints : await SeedFieldRulesAsync(owner, services, roles, users, departments, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 写入演示访问策略
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="services">当前作用域的服务</param>
    /// <param name="now">当前时间，计划里的天数都从它推算</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一条写入失败就返回那个失败</returns>
    private static async Task<Result> SeedPoliciesAsync(string owner, IServiceProvider services, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var plans = _policies.Where(p => p.Owner == owner).ToList();
        string[] codes = [.. plans.Select(static p => p.Code)];
        var repository = services.GetRequiredService<IRepository<SysAccessPolicy, Guid>>();
        // 连已删除的一起取：写过的编码不再碰，运营删掉的也不会再长回来
        var written = (await repository.ListAsync(EntityQuery.All<SysAccessPolicy>().Where(new Specification<SysAccessPolicy>(p => p.OwnerTenantId == owner && codes.Contains(p.Code))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false))
            .Select(static p => p.Code)
            .ToHashSet(StringComparer.Ordinal);
        var service = services.GetRequiredService<AccessPolicyService>();
        var fresh = plans.Where(p => !written.Contains(p.Code)).ToList();
        if (fresh.Count == 0)
        {
            return Result.Success();
        }

        foreach (var plan in fresh)
        {
            var created = await service.CreateAsync(owner, new AccessPolicyDefinition(plan.Code, plan.Name, plan.Description, plan.Priority, DaysFrom(now, plan.EffectiveDays), DaysFrom(now, plan.ExpiresDays), plan.TemplateCode, plan.Remark, plan.Conditions), cancellationToken).ConfigureAwait(false);
            if (!created.TryGetValue(out var policy))
            {
                return created.Error!;
            }

            // 新建的策略是启用、只记录：动作与启停照计划改；不经防自锁试算（这些条件都碰不到种子调用）
            policy.SetAction(plan.Action, plan.RateLimit);
            policy.Status = plan.Status;
            var updated = await repository.UpdateAsync(policy, cancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                return updated;
            }
        }

        // 动作与启停是直接改仓储的，没经策略服务，缓存要自己失效
        await services.GetRequiredService<Infrastructure.AccessPolicies>().InvalidateAsync(owner, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 写入演示约束规则
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="services">当前作用域的服务</param>
    /// <param name="roles">角色 ID，按编码索引</param>
    /// <param name="users">用户 ID，按登录名索引</param>
    /// <param name="now">当前时间，计划里的天数都从它推算</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一条写入失败就返回那个失败</returns>
    private static async Task<Result> SeedConstraintsAsync(string owner, IServiceProvider services, Dictionary<string, Guid> roles, Dictionary<string, Guid> users, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var plans = _constraints.Where(p => p.Owner == owner).ToList();
        string[] codes = [.. plans.Select(static p => p.Code)];
        // 连已删除的一起取：写过的编码不再碰
        var written = (await services.GetRequiredService<IRepository<SysConstraintRule, Guid>>().ListAsync(EntityQuery.All<SysConstraintRule>().Where(new Specification<SysConstraintRule>(r => r.OwnerTenantId == owner && codes.Contains(r.Code))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false))
            .Select(static r => r.Code)
            .ToHashSet(StringComparer.Ordinal);
        var service = services.GetRequiredService<ConstraintRuleService>();
        foreach (var plan in plans.Where(p => !written.Contains(p.Code)))
        {
            var items = new List<ConstraintItemDefinition>();
            foreach (var target in plan.Targets)
            {
                // 规则项存的是目标 ID：角色与用户换成 ID，权限码原样用
                var id = plan.TargetType switch
                {
                    ConstraintTargetType.Role => roles.TryGetValue(target, out var role) ? role.ToString("D") : null,
                    ConstraintTargetType.User => users.TryGetValue(target, out var user) ? user.ToString("D") : null,
                    _ => target,
                };
                if (id is not null)
                {
                    items.Add(new ConstraintItemDefinition(id, 0, null));
                }
            }

            // 运营删掉了涉及的角色或成员：这条约束不再成立，跳过
            if (items.Count < plan.Targets.Count)
            {
                continue;
            }

            var created = await service.CreateAsync(owner, new ConstraintRuleDefinition(plan.Code, plan.Name, plan.Type, plan.TargetType, plan.MaxAllowed, plan.Conditions, plan.ViolationAction, plan.Priority, plan.Status, DaysFrom(now, plan.EffectiveDays), DaysFrom(now, plan.ExpiresDays), plan.Description, DemoRoster.Remark, items), cancellationToken).ConfigureAwait(false);
            if (created.IsFailure)
            {
                return created.Error!;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 写入演示字段安全规则
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="services">当前作用域的服务</param>
    /// <param name="roles">角色 ID，按编码索引</param>
    /// <param name="users">用户 ID，按登录名索引</param>
    /// <param name="departments">部门 ID，按编码索引，平台一侧为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一条写入失败就返回那个失败</returns>
    private static async Task<Result> SeedFieldRulesAsync(string owner, IServiceProvider services, Dictionary<string, Guid> roles, Dictionary<string, Guid> users, Dictionary<string, Guid> departments, CancellationToken cancellationToken)
    {
        // 连已删除的一起取：同一目标同一字段写过就不再碰
        var existing = (await services.GetRequiredService<IRepository<SysFieldSecurityRule, Guid>>().ListAsync(EntityQuery.All<SysFieldSecurityRule>().Where(new Specification<SysFieldSecurityRule>(r => r.OwnerTenantId == owner)) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false))
            .Select(static r => (r.TargetKind, r.TargetId, r.Entity, r.Field))
            .ToHashSet();
        var service = services.GetRequiredService<FieldSecurityService>();
        foreach (var plan in _fields.Where(p => p.Owner == owner))
        {
            // 按目标类型挑对照表，把编码或登录名换成 ID
            var lookup = plan.Kind switch
            {
                FieldSecurityTargetKind.Role => roles,
                FieldSecurityTargetKind.User => users,
                _ => departments,
            };
            // 目标已不在，或这个目标的这个字段写过，跳过
            if (!lookup.TryGetValue(plan.Target, out var targetId) || existing.Contains((plan.Kind, targetId, plan.Entity, plan.Field)))
            {
                continue;
            }

            var created = await service.CreateAsync(owner, new FieldRuleDefinition(plan.Kind, targetId, plan.Entity, plan.Field, plan.Strategy, plan.KeepHead, plan.KeepTail, plan.Replacement, false, plan.Status, plan.Remark), cancellationToken).ConfigureAwait(false);
            if (created.IsFailure)
            {
                return created.Error!;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 写入演示二次验证规则
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>哪一条写入失败就返回那个失败</returns>
    private static async Task<Result> SeedStepUpsAsync(InvocationContext context)
    {
        var cancellationToken = context.CancellationToken;
        string[] operations = [.. _stepUps.Select(static s => s.OperationId)];
        // 一个操作只有一条规则，按操作判定写过没有，已删除的也算
        var written = (await context.Services.GetRequiredService<IRepository<SysStepUpRule, Guid>>().ListAsync(EntityQuery.All<SysStepUpRule>().Where(new Specification<SysStepUpRule>(r => operations.Contains(r.OperationId))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false))
            .Select(static r => r.OperationId)
            .ToHashSet(StringComparer.Ordinal);
        var service = context.Services.GetRequiredService<StepUpRuleService>();
        foreach (var rule in _stepUps.Where(s => !written.Contains(s.OperationId)))
        {
            var created = await service.CreateAsync(rule, cancellationToken).ConfigureAwait(false);
            if (created.IsFailure)
            {
                return created.Error!;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 把相对天数换算成时刻
    /// </summary>
    /// <param name="now">当前时间</param>
    /// <param name="days">几天后，负数是已经过去，为空即不限</param>
    /// <returns>时刻，天数为空时为空</returns>
    private static DateTimeOffset? DaysFrom(DateTimeOffset now, int? days) => days is { } value ? now.AddDays(value) : null;

    /// <summary>
    /// 一条演示访问策略的计划
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="Code">编码</param>
    /// <param name="Name">名称</param>
    /// <param name="Description">说明</param>
    /// <param name="Action">命中后的动作</param>
    /// <param name="Status">启停状态</param>
    /// <param name="Priority">优先级，小的先求值</param>
    /// <param name="EffectiveDays">几天后生效，负数是已经过去，为空即不限</param>
    /// <param name="ExpiresDays">几天后失效，负数是已失效，为空即不限</param>
    /// <param name="TemplateCode">来自哪个预置模板，自己写的为空</param>
    /// <param name="Remark">备注</param>
    /// <param name="Conditions">条件</param>
    /// <param name="RateLimit">限流的额度，动作不是限流时为空</param>
    private sealed record PolicyPlan(string Owner, string Code, string Name, string Description, AccessPolicyAction Action, AccessPolicyStatus Status, int Priority, int? EffectiveDays, int? ExpiresDays, string? TemplateCode, string Remark, IReadOnlyList<PolicyConditionDefinition> Conditions, AccessPolicyRateLimit? RateLimit);

    /// <summary>
    /// 一条演示约束规则的计划
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="Code">编码</param>
    /// <param name="Name">名称</param>
    /// <param name="Type">约束类型</param>
    /// <param name="TargetType">目标类型</param>
    /// <param name="MaxAllowed">数量上限</param>
    /// <param name="ViolationAction">违规处理方式</param>
    /// <param name="Priority">优先级，大的先求值</param>
    /// <param name="Status">启停状态</param>
    /// <param name="EffectiveDays">几天后生效，负数是已经过去，为空即不限</param>
    /// <param name="ExpiresDays">几天后失效，负数是已失效，为空即不限</param>
    /// <param name="Description">说明</param>
    /// <param name="Targets">目标：角色码、权限码或登录名，随目标类型</param>
    /// <param name="Conditions">条件类的条件，别的类型为空</param>
    private sealed record ConstraintPlan(string Owner, string Code, string Name, ConstraintType Type, ConstraintTargetType TargetType, int MaxAllowed, ConstraintViolationAction ViolationAction, int Priority, ConstraintRuleStatus Status, int? EffectiveDays, int? ExpiresDays, string Description, IReadOnlyList<string> Targets, IReadOnlyList<PolicyConditionDefinition> Conditions);

    /// <summary>
    /// 一条演示字段安全规则的计划
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="Kind">目标类型</param>
    /// <param name="Target">角色码、登录名或部门编码，随目标类型</param>
    /// <param name="Entity">实体码</param>
    /// <param name="Field">字段名</param>
    /// <param name="Strategy">读取方式</param>
    /// <param name="KeepHead">部分脱敏保留前几位，别的方式为空</param>
    /// <param name="KeepTail">部分脱敏保留后几位，别的方式为空</param>
    /// <param name="Replacement">固定文本，别的方式为空</param>
    /// <param name="Status">启停状态</param>
    /// <param name="Remark">备注</param>
    private sealed record FieldPlan(string Owner, FieldSecurityTargetKind Kind, string Target, string Entity, string Field, FieldMaskStrategy Strategy, int? KeepHead, int? KeepTail, string? Replacement, FieldRuleStatus Status, string? Remark);
}
