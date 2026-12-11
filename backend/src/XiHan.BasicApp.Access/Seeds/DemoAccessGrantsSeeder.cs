// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Access.Operations.Roles;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Seeds;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Conditions;

namespace XiHan.BasicApp.Access.Seeds;

/// <summary>
/// 演示授权种子：委托、授权申请、成员直授与拒绝、限时授予、授权条件与成员数据范围
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 20 + 8（排在演示访问规则之后、演示流程之前），<c>BasicApp:Seed:EnableDemoData</c> 打开才写
/// 委托覆盖生效中、未生效、已过期与已收回，角色与单项权限都有，委托人都持有委托的目标；授权申请覆盖待审批、通过、驳回与撤回，
/// 待审批的经审批业务服务发起流程（演示租户管理员在审批中心能办），审批模块关掉即不写待审批的；通过的申请已按申请生效（限时指派或直授）
/// 成员直授与拒绝带生效窗口与理由，财务角色另有一项限时授予；授权条件挂在财务、审计员、销售角色与一位成员的直授上；三位成员有数据范围覆盖
/// 常用演示账号（各租户管理员、<c>manager</c>、<c>lead</c>、<c>hr</c>）不作被委托人、申请人或条件与拒绝的对象
/// 运营数据只首写：按侧判定，这一侧计划里的委托有任何一条已在（含已删除的）即整侧跳过，写过的不动、删掉的不补
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
public sealed class DemoAccessGrantsSeeder(ITenantScopeRunner runner, SeedOptions options, TimeProvider clock) : ISeeder
{
    private const string Demo = DemoRoster.TenantId;
    private const string Platform = TenantIds.Platform;
    private const string Approver = "林思远";

    private static readonly DelegationPlan[] _delegations =
    [
        new(Demo, "denghui", "xiaoyan", null, DemoRoster.AuditorRole, 4, -3, 11, null, null, "年假期间代审各类日志"),
        new(Demo, "songtao", "tangmin", "reporting.reports.read", null, 2, -1, 6, null, null, "出差期间代看销售报表"),
        new(Demo, "jiangbo", "yuhang", "auditing.login-logs.read", null, 1, 2, 9, null, null, "下周轮休，代看登录日志"),
        new(Demo, "chenjing", "xuming", null, DemoRoster.DepartmentManagerRole, 27, -26, -12, null, null, "测试组长休假期间代管测试组"),
        new(Demo, "liuyang", "sunhao", "organization.memberships.read", null, 11, -10, 20, 6, "liuyang", "代管后端组成员任职"),
        new(Demo, "yangqing", "caixin", null, DemoRoster.HrSpecialistRole, 5, null, 25, null, null, "招聘季协助办理入职"),
        new(Demo, "huangli", "zhengkai", "identity.users.read", null, 26, -25, -18, null, null, "产品评审期间查看成员名单"),
        new(Demo, "maxiaoyu", "hejun", "workflow.workflow-assignees.read", null, 1, 1, 15, null, null, "市场活动期间代为分配审批人"),
        new(Demo, "denghui", "caixin", null, DemoRoster.FinanceRole, 15, -14, 16, 9, DemoRoster.AdminUserName, "月结期间协助核对工资表"),
        new(Platform, "platform.ops", "platform.support", "maintenance.jobs.update", null, 2, -1, 6, null, null, "值班交接：本周由客户支持代管定时任务"),
        new(Platform, "platform.ops", "platform.dev", "tenancy.tenants.update", null, 28, -27, -20, null, null, "外包联调期间协助维护租户资料"),
    ];

    private static readonly RequestPlan[] _requests =
    [
        new(Demo, "tangmin", DemoRoster.FinanceRole, null, "财务", PermissionRequestStatus.Pending, 5, null, 1, 15, "季度末协助对账，需要两周财务角色", null),
        new(Demo, "sunhao", null, "auditing.exception-logs.read", "查看异常日志", PermissionRequestStatus.Pending, 26, null, null, 14, "排查线上异常，需要查看异常日志两周", null),
        new(Demo, "wangfang", null, "printing.print-templates.read", "查看打印模板", PermissionRequestStatus.Pending, 2, null, null, null, "前端打印组件联调", null),
        new(Demo, "xuming", DemoRoster.AuditorRole, null, "审计员", PermissionRequestStatus.Approved, 21 * 24, 20 * 24, -20, -3, "季度审计抽查测试数据", $"{Approver}审批通过"),
        new(Demo, "zhengkai", null, "reporting.reports.read", "查看报表", PermissionRequestStatus.Approved, 6 * 24, 5 * 24, null, 55, "产品复盘需要查看报表配置", $"{Approver}审批通过"),
        new(Demo, "luoqian", DemoRoster.FinanceRole, null, "财务", PermissionRequestStatus.Rejected, 9 * 24, 8 * 24, null, null, "想直接导出活动费用明细", $"{Approver}驳回：费用明细请找财务部导出，不开放财务角色"),
        new(Demo, "hanbing", null, "auditing.login-logs.read", "查看登录日志", PermissionRequestStatus.Rejected, 12 * 24, 11 * 24, null, null, "想看客户什么时候登录过", $"{Approver}驳回：登录日志只记录内部成员"),
        new(Demo, "wuting", null, "identity.users.read", "查看用户", PermissionRequestStatus.Withdrawn, 4 * 24, (4 * 24) - 2, null, null, "核对后端组成员名单", "申请人撤回：已请组长导出名单"),
        new(Demo, "caixin", DemoRoster.AuditorRole, null, "审计员", PermissionRequestStatus.Withdrawn, 3 * 24, 2 * 24, null, null, "协助年度审计", "流程被管理员终止：审计改由外部机构负责"),
        new(Platform, "platform.support", null, "tenancy.tenants.delete", "删除租户", PermissionRequestStatus.Rejected, 7 * 24, 6 * 24, null, null, "清理长期停用的试用租户", "超级管理员驳回：删除租户只留给超级管理员"),
        new(Platform, "platform.dev", null, "auditing.outbound-call-logs.read", "查看外呼日志", PermissionRequestStatus.Withdrawn, 65 * 24, 60 * 24, null, null, "排查第三方回调失败", "账号停用，申请自动撤回"),
    ];

    private static readonly GrantPlan[] _grants =
    [
        new(Demo, GrantSubjectKind.User, "yuhang", "auditing.access-logs.read", PermissionAction.Grant, null, null, "运维值班需要排查访问日志"),
        new(Demo, GrantSubjectKind.User, "hanbing", "forms.form-templates.update", PermissionAction.Grant, 3, 33, "下周起负责客户回访表单维护"),
        new(Demo, GrantSubjectKind.User, "zhaolei", "files.files.create", PermissionAction.Deny, null, 45, "实习期内不允许上传文件"),
        new(Demo, GrantSubjectKind.User, "pengfei", "reporting.reports.read", PermissionAction.Deny, -2, 12, "离岗交接期间暂停查看报表"),
        new(Demo, GrantSubjectKind.Role, DemoRoster.FinanceRole, "settings.numbering-rules.update", PermissionAction.Grant, null, 20, "年终结账期间临时维护单据编号"),
    ];

    private static readonly ConditionPlan[] _conditions =
    [
        new(Demo, GrantSubjectKind.Role, DemoRoster.FinanceRole, "files.files.update", AccessConditionAttributes.EnvironmentTime, ConditionOperator.Between, false, "08:00,20:00", "工作时间内才能修改财务文件", ConditionStatus.Active),
        new(Demo, GrantSubjectKind.Role, DemoRoster.AuditorRole, "chat.chat-audit.read", AccessConditionAttributes.EnvironmentClientKind, ConditionOperator.NotEquals, false, AccessPolicyTemplates.OpenApiClientKind, "开放接口不能读聊天审计", ConditionStatus.Active),
        new(Demo, GrantSubjectKind.Role, DemoRoster.SalesRole, "reporting.reports.view", AccessConditionAttributes.EnvironmentGeoCountry, ConditionOperator.Equals, false, "中国", "仅境内查看报表（试行后停用）", ConditionStatus.Disabled),
        new(Demo, GrantSubjectKind.User, "zhengkai", "reporting.reports.read", AccessConditionAttributes.EnvironmentIp, ConditionOperator.In, false, "10.20.0.0/16", "只允许办公网查看报表配置", ConditionStatus.Active),
    ];

    private static readonly (string UserName, DataScope Scope, (string Department, bool IncludeChildren)[] Custom)[] _dataScopes =
    [
        ("zhengkai", DataScope.Custom, [("product", true), ("rd-fe", false)]),
        ("yuhang", DataScope.DepartmentAndChildren, []),
        ("hanbing", DataScope.DepartmentOnly, []),
    ];

    /// <inheritdoc />
    public string Name => "access.demo-grants";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 2) + 8;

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
        return demo.IsFailure ? demo : await SeedSideAsync(Platform, context).ConfigureAwait(false);
    }

    private async Task<Result> SeedSideAsync(string owner, InvocationContext context)
    {
        var services = context.Services;
        var cancellationToken = context.CancellationToken;
        var now = clock.GetUtcNow();
        var users = (await services.GetRequiredService<IRepository<SysUser, Guid>>().ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == owner)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(static u => u.UserName, StringComparer.Ordinal);
        var roles = (await services.GetRequiredService<IRepository<SysRole, Guid>>().ListAsync(EntityQuery.All<SysRole>().Where(new Specification<SysRole>(r => r.OwnerTenantId == owner)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(static r => r.Code, StringComparer.Ordinal);
        var delegations = services.GetRequiredService<IRepository<SysPermissionDelegation, Guid>>();
        var delegators = _delegations.Where(d => d.Owner == owner).Select(d => users.GetValueOrDefault(d.Delegator)?.Id).OfType<Guid>().Distinct().ToList();
        if (delegators.Count > 0 && await delegations.CountAsync(EntityQuery.All<SysPermissionDelegation>().Where(new Specification<SysPermissionDelegation>(d => d.OwnerTenantId == owner && delegators.Contains(d.DelegatorId))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false) > 0)
        {
            return Result.Success();
        }

        var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
        var catalog = services.GetRequiredService<PermissionCatalog>();
        bool Available(string code) => catalog.Find(code) is { } descriptor && PermissionCatalog.AllowsSide(descriptor, owner == Platform);

        var delegated = await WriteDelegationsAsync(owner, services, unitOfWork, users, roles, Available, now, cancellationToken).ConfigureAwait(false);
        if (delegated.IsFailure)
        {
            return delegated;
        }

        var requested = await WriteRequestsAsync(owner, context, unitOfWork, users, roles, Available, now).ConfigureAwait(false);
        if (!requested.TryGetValue(out var approvals))
        {
            return requested.ToResult();
        }

        var granted = await WriteGrantsAsync(owner, services, users, roles, approvals, Available, now, cancellationToken).ConfigureAwait(false);
        if (granted.IsFailure)
        {
            return granted;
        }

        var conditioned = await WriteConditionsAsync(owner, services, users, roles, Available, cancellationToken).ConfigureAwait(false);
        return conditioned.IsFailure || owner == Platform ? conditioned : await WriteDataScopesAsync(owner, context, users).ConfigureAwait(false);
    }

    private static async Task<Result> WriteDelegationsAsync(string owner, IServiceProvider services, SqlSugarUnitOfWork unitOfWork, Dictionary<string, SysUser> users, Dictionary<string, SysRole> roles, Func<string, bool> available, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ids = services.GetRequiredService<IIdGenerator<Guid>>();
        var rows = new List<(SysPermissionDelegation Row, DateTimeOffset CreatedAt, DateTimeOffset? ModifiedAt)>();
        foreach (var plan in _delegations.Where(d => d.Owner == owner))
        {
            if (!users.TryGetValue(plan.Delegator, out var delegator) || !users.TryGetValue(plan.Delegatee, out var delegatee))
            {
                continue;
            }

            Guid? roleId = null;
            if (plan.RoleCode is { } code)
            {
                if (!roles.TryGetValue(code, out var role))
                {
                    continue;
                }

                roleId = role.Id;
            }
            else if (!available(plan.Permission!))
            {
                continue;
            }

            var revokedAt = plan.RevokedDaysAgo is { } days ? now.AddDays(-days) : (DateTimeOffset?)null;
            rows.Add((new SysPermissionDelegation
            {
                Id = ids.NewId(),
                OwnerTenantId = owner,
                DelegatorId = delegator.Id,
                DelegateeId = delegatee.Id,
                Permission = plan.Permission,
                RoleId = roleId,
                EffectiveAt = plan.EffectiveDays is { } from ? now.AddDays(from) : null,
                ExpiresAt = now.AddDays(plan.ExpiresDays),
                Reason = plan.Reason,
                RevokedAt = revokedAt,
                RevokedBy = plan.RevokedBy is { } by && users.TryGetValue(by, out var revoker) ? revoker.Id : null,
            }, now.AddDays(-plan.CreatedDaysAgo), revokedAt));
        }

        if (rows.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await services.GetRequiredService<IRepository<SysPermissionDelegation, Guid>>().AddRangeAsync([.. rows.Select(static r => r.Row)], cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        await DemoTimeline.BackdateAuditedAsync<SysPermissionDelegation>(unitOfWork, [.. rows.Select(static r => (r.Row.Id, r.CreatedAt, r.ModifiedAt))], cancellationToken).ConfigureAwait(false);
        var cache = services.GetRequiredService<Delegations>();
        foreach (var delegatee in rows.Select(static r => r.Row.DelegateeId).Distinct())
        {
            await cache.InvalidateAsync(owner, delegatee, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    // 终态的申请直接写；待审批的先写单据、再经审批业务服务发起流程并回填实例（与提交申请同一做法）
    private static async Task<Result<Dictionary<string, Guid>>> WriteRequestsAsync(string owner, InvocationContext context, SqlSugarUnitOfWork unitOfWork, Dictionary<string, SysUser> users, Dictionary<string, SysRole> roles, Func<string, bool> available, DateTimeOffset now)
    {
        var cancellationToken = context.CancellationToken;
        var ids = context.Services.GetRequiredService<IIdGenerator<Guid>>();
        var workflow = context.Services.GetServices<IWorkflowBusinessService>().FirstOrDefault();
        var approved = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var rows = new List<SysPermissionRequest>();
        var pending = new List<(SysPermissionRequest Row, RequestPlan Plan, SysRole? Role)>();
        foreach (var plan in _requests.Where(r => r.Owner == owner))
        {
            if (!users.TryGetValue(plan.UserName, out var user) || (plan.Status == PermissionRequestStatus.Pending && workflow is null))
            {
                continue;
            }

            SysRole? role = null;
            if (plan.RoleCode is { } code && !roles.TryGetValue(code, out role))
            {
                continue;
            }

            if (plan.Permission is { } permission && !available(permission))
            {
                continue;
            }

            var row = new SysPermissionRequest
            {
                Id = ids.NewId(),
                TenantId = owner,
                RequestUserId = user.Id,
                RoleId = role?.Id,
                PermissionCode = plan.Permission,
                Reason = plan.Reason,
                ExpectedEffectiveAt = plan.EffectiveDays is { } from ? now.AddDays(from) : null,
                ExpectedExpiresAt = plan.ExpiresDays is { } to ? now.AddDays(to) : null,
                Status = plan.Status,
                Remark = plan.Remark,
                CreatedAt = now.AddHours(-plan.CreatedHoursAgo),
                ModifiedAt = plan.DecidedHoursAgo is { } decided ? now.AddHours(-decided) : null,
                ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            };
            rows.Add(row);
            if (plan.Status == PermissionRequestStatus.Pending)
            {
                pending.Add((row, plan, role));
            }
            else if (plan.Status == PermissionRequestStatus.Approved)
            {
                approved[plan.UserName] = row.Id;
            }
        }

        if (rows.Count == 0)
        {
            return approved;
        }

        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var client = unitOfWork.ConnectionFor(typeof(SysPermissionRequest));
        await client.Insertable(rows).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        foreach (var (row, plan, role) in pending)
        {
            var variables = new JsonObject
            {
                ["requestUserId"] = row.RequestUserId.ToString(),
                ["roleId"] = role?.Id.ToString(),
                ["roleCode"] = role?.Code,
                ["permissionCode"] = plan.Permission,
                ["constraintRule"] = null,
            };
            var target = role is null ? $"权限「{plan.TargetName}」" : $"角色「{plan.TargetName}」";
            var started = await workflow!.StartAsync(new WorkflowBusinessStartRequest(PermissionRequestStore.BusinessCode, row.Id.ToString(), $"授权申请：{target}", variables, row.RequestUserId), context).ConfigureAwait(false);
            if (!started.TryGetValue(out var instance))
            {
                return started.Error!;
            }

            row.WorkflowInstanceId = instance.InstanceId;
            await client.Updateable<SysPermissionRequest>()
                .SetColumns(r => new SysPermissionRequest { WorkflowInstanceId = instance.InstanceId })
                .Where(r => r.Id == row.Id)
                .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        }

        return approved;
    }

    // 通过的申请按申请生效：角色走限时指派（名册种子已写），单项权限走直授
    private static async Task<Result> WriteGrantsAsync(string owner, IServiceProvider services, Dictionary<string, SysUser> users, Dictionary<string, SysRole> roles, Dictionary<string, Guid> approvals, Func<string, bool> available, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var plans = _grants.Where(g => g.Owner == owner).ToList();
        foreach (var request in _requests.Where(r => r.Owner == owner && r.Status == PermissionRequestStatus.Approved && r.Permission is not null))
        {
            if (approvals.TryGetValue(request.UserName, out var requestId))
            {
                plans.Add(new GrantPlan(owner, GrantSubjectKind.User, request.UserName, request.Permission!, PermissionAction.Grant, request.EffectiveDays, request.ExpiresDays, $"授权申请 {requestId} 审批通过自动授予"));
            }
        }

        var userGrants = services.GetRequiredService<UserGrants>();
        var roleGrants = services.GetRequiredService<RoleGrants>();
        var rules = services.GetRequiredService<PermissionRuleWriter>();
        foreach (var plan in plans.Where(p => available(p.Permission)))
        {
            IReadOnlyList<PermissionOutcome> outcomes;
            Guid subjectId;
            if (plan.Kind == GrantSubjectKind.Role)
            {
                if (!roles.TryGetValue(plan.Subject, out var role))
                {
                    continue;
                }

                subjectId = role.Id;
                outcomes = await roleGrants.GrantAsync(role, [plan.Permission], cancellationToken).ConfigureAwait(false);
            }
            else
            {
                if (!users.TryGetValue(plan.Subject, out var user))
                {
                    continue;
                }

                subjectId = user.Id;
                outcomes = plan.Action == PermissionAction.Grant
                    ? await userGrants.GrantAsync(user.Id, owner, [plan.Permission], cancellationToken).ConfigureAwait(false)
                    : await userGrants.RevokeAsync(user.Id, owner, [plan.Permission], cancellationToken).ConfigureAwait(false);
            }

            if (plan.Action == PermissionAction.Grant && outcomes.FirstOrDefault(static o => o.Outcome.IsFailure) is { } failed)
            {
                return failed.Outcome;
            }

            var written = await rules.SetAsync(owner, plan.Kind, subjectId, [plan.Permission], plan.Action, plan.EffectiveDays is { } from ? now.AddDays(from) : null, plan.ExpiresDays is { } to ? now.AddDays(to) : null, plan.Reason, cancellationToken).ConfigureAwait(false);
            if (written.IsFailure)
            {
                return written;
            }
        }

        return Result.Success();
    }

    private static async Task<Result> WriteConditionsAsync(string owner, IServiceProvider services, Dictionary<string, SysUser> users, Dictionary<string, SysRole> roles, Func<string, bool> available, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<PermissionConditionService>();
        foreach (var plan in _conditions.Where(c => c.Owner == owner && available(c.Permission)))
        {
            Guid? subjectId = plan.Kind == GrantSubjectKind.Role ? roles.GetValueOrDefault(plan.Subject)?.Id : users.GetValueOrDefault(plan.Subject)?.Id;
            if (subjectId is not { } id)
            {
                continue;
            }

            var created = await service.CreateAsync(owner, new ConditionBinding(plan.Kind, id, plan.Permission, PermissionAction.Grant), new ConditionClauseDefinition(0, plan.Attribute, plan.Operator, plan.IsNegated, plan.Value, plan.Description, plan.Status), cancellationToken).ConfigureAwait(false);
            if (created.IsFailure)
            {
                return created.Error!;
            }
        }

        return Result.Success();
    }

    private static async Task<Result> WriteDataScopesAsync(string owner, InvocationContext context, Dictionary<string, SysUser> users)
    {
        var departments = (await (await TenantScopedQuery.ForAsync<SysDepartment>(context).ConfigureAwait(false)).ToListAsync(context.CancellationToken).ConfigureAwait(false))
            .ToDictionary(static d => d.Code, static d => d.Id, StringComparer.Ordinal);
        var service = context.Services.GetRequiredService<UserDataScopeService>();
        foreach (var (userName, scope, custom) in _dataScopes)
        {
            if (!users.TryGetValue(userName, out var user) || custom.Any(c => !departments.ContainsKey(c.Department)))
            {
                continue;
            }

            var set = await service.SetAsync(owner, user.Id, scope, [.. custom.Select(c => new DataScopeDepartmentRequest(departments[c.Department], c.IncludeChildren))], context.CancellationToken).ConfigureAwait(false);
            if (set.IsFailure)
            {
                return set;
            }
        }

        return Result.Success();
    }

    private sealed record DelegationPlan(string Owner, string Delegator, string Delegatee, string? Permission, string? RoleCode, int CreatedDaysAgo, int? EffectiveDays, int ExpiresDays, int? RevokedDaysAgo, string? RevokedBy, string Reason);

    private sealed record RequestPlan(string Owner, string UserName, string? RoleCode, string? Permission, string TargetName, PermissionRequestStatus Status, int CreatedHoursAgo, int? DecidedHoursAgo, int? EffectiveDays, int? ExpiresDays, string Reason, string? Remark);

    private sealed record GrantPlan(string Owner, GrantSubjectKind Kind, string Subject, string Permission, PermissionAction Action, int? EffectiveDays, int? ExpiresDays, string Reason);

    private sealed record ConditionPlan(string Owner, GrantSubjectKind Kind, string Subject, string Permission, string Attribute, ConditionOperator Operator, bool IsNegated, string? Value, string Description, ConditionStatus Status);
}
