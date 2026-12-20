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
/// 运营数据只首写：按侧判定，这一侧计划里的委托人名下已有任何委托（含手工建的与已删除的）即整侧跳过，写过的不动、删掉的不补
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

    /// <summary>
    /// 写入一侧的演示授权
    /// </summary>
    /// <param name="owner">所属侧：平台或演示租户</param>
    /// <param name="context">这一侧的调用上下文</param>
    /// <returns>哪一批写入失败就返回那个失败，这一侧写过时直接成功</returns>
    private async Task<Result> SeedSideAsync(string owner, InvocationContext context)
    {
        var services = context.Services;
        var cancellationToken = context.CancellationToken;
        var now = clock.GetUtcNow();
        // 取这一侧的用户与角色，按登录名与编码索引，各批计划都照它们找人找角色
        var users = (await services.GetRequiredService<IRepository<SysUser, Guid>>().ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == owner)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(static u => u.UserName, StringComparer.Ordinal);
        var roles = (await services.GetRequiredService<IRepository<SysRole, Guid>>().ListAsync(EntityQuery.All<SysRole>().Where(new Specification<SysRole>(r => r.OwnerTenantId == owner)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(static r => r.Code, StringComparer.Ordinal);
        var delegations = services.GetRequiredService<IRepository<SysPermissionDelegation, Guid>>();
        // 首写判定：计划里的委托人名下已有委托（含已删除的）就是写过，整侧跳过
        var delegators = _delegations.Where(d => d.Owner == owner).Select(d => users.GetValueOrDefault(d.Delegator)?.Id).OfType<Guid>().Distinct().ToList();
        if (delegators.Count > 0 && await delegations.CountAsync(EntityQuery.All<SysPermissionDelegation>().Where(new Specification<SysPermissionDelegation>(d => d.OwnerTenantId == owner && delegators.Contains(d.DelegatorId))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false) > 0)
        {
            return Result.Success();
        }

        var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
        var catalog = services.GetRequiredService<PermissionCatalog>();
        // 权限码能不能在这一侧用：在目录里且作用侧相符。所属模块关掉的不在目录里，引用它的计划跟着跳过
        bool Available(string code) => catalog.Find(code) is { } descriptor && PermissionCatalog.AllowsSide(descriptor, owner == Platform);

        // 先写委托与授权申请，带回已通过的申请，接着写授予时要用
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

        // 再写直授、拒绝与限时授予，通过的权限码申请也在这里落成直授
        var granted = await WriteGrantsAsync(owner, services, users, roles, approvals, Available, now, cancellationToken).ConfigureAwait(false);
        if (granted.IsFailure)
        {
            return granted;
        }

        // 条件挂在授予上，所以排在授予之后。最后是数据范围覆盖，只有租户侧有
        var conditioned = await WriteConditionsAsync(owner, services, users, roles, Available, cancellationToken).ConfigureAwait(false);
        return conditioned.IsFailure || owner == Platform ? conditioned : await WriteDataScopesAsync(owner, context, users).ConfigureAwait(false);
    }

    /// <summary>
    /// 写入这一侧的演示委托
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="services">当前作用域的服务</param>
    /// <param name="unitOfWork">当前工作单元（回填时间用）</param>
    /// <param name="users">这一侧的用户，按登录名索引</param>
    /// <param name="roles">这一侧的角色，按编码索引</param>
    /// <param name="available">权限码能不能在这一侧用</param>
    /// <param name="now">当前时间，计划里的天数都从它推算</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一条写入失败就返回那个失败</returns>
    private static async Task<Result> WriteDelegationsAsync(string owner, IServiceProvider services, SqlSugarUnitOfWork unitOfWork, Dictionary<string, SysUser> users, Dictionary<string, SysRole> roles, Func<string, bool> available, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ids = services.GetRequiredService<IIdGenerator<Guid>>();
        var rows = new List<(SysPermissionDelegation Row, DateTimeOffset CreatedAt, DateTimeOffset? ModifiedAt)>();
        foreach (var plan in _delegations.Where(d => d.Owner == owner))
        {
            // 委托人或被委托人已不在，这一条写不了，跳过
            if (!users.TryGetValue(plan.Delegator, out var delegator) || !users.TryGetValue(plan.Delegatee, out var delegatee))
            {
                continue;
            }

            Guid? roleId = null;
            // 委托角色的要角色还在，委托权限码的要在这一侧能用，否则跳过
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

            // 创建与撤销的时间随行带着，写入之后再回填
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

        // 委托服务只收还没到期的，演示要有已过期与已收回的，所以直接写仓储
        foreach (var outcome in await services.GetRequiredService<IRepository<SysPermissionDelegation, Guid>>().AddRangeAsync([.. rows.Select(static r => r.Row)], cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        // 仓储把创建时间写成此刻，改回计划里的时间
        await DemoTimeline.BackdateAuditedAsync<SysPermissionDelegation>(unitOfWork, [.. rows.Select(static r => (r.Row.Id, r.CreatedAt, r.ModifiedAt))], cancellationToken).ConfigureAwait(false);
        // 没经委托服务，被委托人的委托缓存要自己失效
        var cache = services.GetRequiredService<Delegations>();
        foreach (var delegatee in rows.Select(static r => r.Row.DelegateeId).Distinct())
        {
            await cache.InvalidateAsync(owner, delegatee, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 写入这一侧的演示授权申请
    /// </summary>
    /// <remarks>
    /// 终态的申请直接写；待审批的先写单据、再经审批业务服务发起流程并回填实例（与提交申请同一做法）
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="unitOfWork">当前工作单元</param>
    /// <param name="users">这一侧的用户，按登录名索引</param>
    /// <param name="roles">这一侧的角色，按编码索引</param>
    /// <param name="available">权限码能不能在这一侧用</param>
    /// <param name="now">当前时间，计划里的时间都从它推算</param>
    /// <returns>已通过的申请 ID，按申请人的登录名索引。发起流程失败时返回那个失败</returns>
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
            // 申请人已不在就跳过。没装审批模块时也不写待审批的：没有流程，永远等不到结论
            if (!users.TryGetValue(plan.UserName, out var user) || (plan.Status == PermissionRequestStatus.Pending && workflow is null))
            {
                continue;
            }

            // 申请角色的要角色还在，申请权限码的要在这一侧能用，否则跳过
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
            // 待审批的留到单据落库后发起流程，已通过的记下 ID 给授予引用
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

        // 直接用连接插入：时间按计划给，经仓储会被写成此刻。先确保已在事务里
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var client = unitOfWork.ConnectionFor(typeof(SysPermissionRequest));
        await client.Insertable(rows).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        foreach (var (row, plan, role) in pending)
        {
            // 流程变量与正常提交申请时一样，流程定义按它们路由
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

            // 把流程实例回填到单据上，两边对得起来
            row.WorkflowInstanceId = instance.InstanceId;
            await client.Updateable<SysPermissionRequest>()
                .SetColumns(r => new SysPermissionRequest { WorkflowInstanceId = instance.InstanceId })
                .Where(r => r.Id == row.Id)
                .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        }

        return approved;
    }

    /// <summary>
    /// 写入直授、拒绝与限时授予
    /// </summary>
    /// <remarks>
    /// 通过的申请按申请生效：角色走限时指派（名册种子已写），单项权限走直授
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="services">当前作用域的服务</param>
    /// <param name="users">这一侧的用户，按登录名索引</param>
    /// <param name="roles">这一侧的角色，按编码索引</param>
    /// <param name="approvals">已通过的申请 ID，按申请人的登录名索引</param>
    /// <param name="available">权限码能不能在这一侧用</param>
    /// <param name="now">当前时间，计划里的天数都从它推算</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一条写入失败就返回那个失败</returns>
    private static async Task<Result> WriteGrantsAsync(string owner, IServiceProvider services, Dictionary<string, SysUser> users, Dictionary<string, SysRole> roles, Dictionary<string, Guid> approvals, Func<string, bool> available, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var plans = _grants.Where(g => g.Owner == owner).ToList();
        // 已通过的权限码申请补成一条直授，原因里写明是哪张申请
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
            // 角色都是授予；用户授予就写授予，拒绝则先撤掉同码的授予。主体已不在就跳过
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

            // 只有授予看结果：拒绝时撤的授予本来就可能没有
            if (plan.Action == PermissionAction.Grant && outcomes.FirstOrDefault(static o => o.Outcome.IsFailure) is { } failed)
            {
                return failed.Outcome;
            }

            // 有效期与原因写在规则行上，拒绝本身也是一条规则
            var written = await rules.SetAsync(owner, plan.Kind, subjectId, [plan.Permission], plan.Action, plan.EffectiveDays is { } from ? now.AddDays(from) : null, plan.ExpiresDays is { } to ? now.AddDays(to) : null, plan.Reason, cancellationToken).ConfigureAwait(false);
            if (written.IsFailure)
            {
                return written;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 给授予挂上演示条件
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="services">当前作用域的服务</param>
    /// <param name="users">这一侧的用户，按登录名索引</param>
    /// <param name="roles">这一侧的角色，按编码索引</param>
    /// <param name="available">权限码能不能在这一侧用</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一条写入失败就返回那个失败</returns>
    private static async Task<Result> WriteConditionsAsync(string owner, IServiceProvider services, Dictionary<string, SysUser> users, Dictionary<string, SysRole> roles, Func<string, bool> available, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<PermissionConditionService>();
        foreach (var plan in _conditions.Where(c => c.Owner == owner && available(c.Permission)))
        {
            // 角色按编码、用户按登录名找，已不在就跳过
            Guid? subjectId = plan.Kind == GrantSubjectKind.Role ? roles.GetValueOrDefault(plan.Subject)?.Id : users.GetValueOrDefault(plan.Subject)?.Id;
            if (subjectId is not { } id)
            {
                continue;
            }

            // 经条件服务写：它会核对主体确实有这个授予，再编译条件
            var created = await service.CreateAsync(owner, new ConditionBinding(plan.Kind, id, plan.Permission, PermissionAction.Grant), new ConditionClauseDefinition(0, plan.Attribute, plan.Operator, plan.IsNegated, plan.Value, plan.Description, plan.Status), cancellationToken).ConfigureAwait(false);
            if (created.IsFailure)
            {
                return created.Error!;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 写入成员的演示数据范围覆盖
    /// </summary>
    /// <param name="owner">所属侧（演示租户）</param>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="users">这一侧的用户，按登录名索引</param>
    /// <returns>哪一条写入失败就返回那个失败</returns>
    private static async Task<Result> WriteDataScopesAsync(string owner, InvocationContext context, Dictionary<string, SysUser> users)
    {
        var departments = (await (await TenantScopedQuery.ForAsync<SysDepartment>(context).ConfigureAwait(false)).ToListAsync(context.CancellationToken).ConfigureAwait(false))
            .ToDictionary(static d => d.Code, static d => d.Id, StringComparer.Ordinal);
        var service = context.Services.GetRequiredService<UserDataScopeService>();
        foreach (var (userName, scope, custom) in _dataScopes)
        {
            // 成员已不在，或自定义范围里有部门已不在，这一条跳过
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

    /// <summary>
    /// 一条演示委托的计划
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="Delegator">委托人的登录名</param>
    /// <param name="Delegatee">被委托人的登录名</param>
    /// <param name="Permission">委托的权限码（与角色二选一）</param>
    /// <param name="RoleCode">委托的角色码</param>
    /// <param name="CreatedDaysAgo">几天前创建</param>
    /// <param name="EffectiveDays">几天后生效，负数是已经过去，为空即创建即生效</param>
    /// <param name="ExpiresDays">几天后到期，负数是已过期</param>
    /// <param name="RevokedDaysAgo">几天前撤销，为空即没撤销</param>
    /// <param name="RevokedBy">撤销人的登录名</param>
    /// <param name="Reason">委托原因</param>
    private sealed record DelegationPlan(string Owner, string Delegator, string Delegatee, string? Permission, string? RoleCode, int CreatedDaysAgo, int? EffectiveDays, int ExpiresDays, int? RevokedDaysAgo, string? RevokedBy, string Reason);

    /// <summary>
    /// 一条演示授权申请的计划
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="UserName">申请人的登录名</param>
    /// <param name="RoleCode">申请的角色码（与权限码二选一）</param>
    /// <param name="Permission">申请的权限码</param>
    /// <param name="TargetName">申请对象的显示名，写进审批标题</param>
    /// <param name="Status">申请状态</param>
    /// <param name="CreatedHoursAgo">几小时前提交</param>
    /// <param name="DecidedHoursAgo">几小时前有结果，待审批的为空</param>
    /// <param name="EffectiveDays">期望几天后生效，负数是已经过去，为空即通过后立即生效</param>
    /// <param name="ExpiresDays">期望几天后到期，负数是已过期，为空即长期有效</param>
    /// <param name="Reason">申请原因</param>
    /// <param name="Remark">处理结果的说明</param>
    private sealed record RequestPlan(string Owner, string UserName, string? RoleCode, string? Permission, string TargetName, PermissionRequestStatus Status, int CreatedHoursAgo, int? DecidedHoursAgo, int? EffectiveDays, int? ExpiresDays, string Reason, string? Remark);

    /// <summary>
    /// 一条演示授予或拒绝的计划
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="Kind">主体是角色还是用户</param>
    /// <param name="Subject">角色码或登录名</param>
    /// <param name="Permission">权限码</param>
    /// <param name="Action">授予还是拒绝</param>
    /// <param name="EffectiveDays">几天后生效，负数是已经过去，为空即立即生效</param>
    /// <param name="ExpiresDays">几天后到期，为空即长期有效</param>
    /// <param name="Reason">原因</param>
    private sealed record GrantPlan(string Owner, GrantSubjectKind Kind, string Subject, string Permission, PermissionAction Action, int? EffectiveDays, int? ExpiresDays, string Reason);

    /// <summary>
    /// 一条演示授权条件的计划
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="Kind">主体是角色还是用户</param>
    /// <param name="Subject">角色码或登录名</param>
    /// <param name="Permission">条件挂在哪个权限码的授予上</param>
    /// <param name="Attribute">属性名</param>
    /// <param name="Operator">运算符</param>
    /// <param name="IsNegated">是否取反</param>
    /// <param name="Value">条件值</param>
    /// <param name="Description">说明</param>
    /// <param name="Status">启停状态</param>
    private sealed record ConditionPlan(string Owner, GrantSubjectKind Kind, string Subject, string Permission, string Attribute, ConditionOperator Operator, bool IsNegated, string? Value, string Description, ConditionStatus Status);
}
