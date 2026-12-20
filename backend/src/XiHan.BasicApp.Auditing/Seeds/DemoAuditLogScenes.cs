// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Organization;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Auditing.Seeds;

/// <summary>
/// 演示日志引用的现有数据
/// </summary>
internal sealed class DemoAuditDirectory
{
    /// <summary>
    /// 名册上的账号（按注册地与登录名）
    /// </summary>
    public Dictionary<(string Home, string UserName), SysUser> Users { get; } = [];

    /// <summary>
    /// 角色（按一侧与编码）
    /// </summary>
    public Dictionary<(string Side, string Code), RoleOption> Roles { get; } = [];

    /// <summary>
    /// 部门（按一侧与编码）
    /// </summary>
    public Dictionary<(string Side, string Code), DepartmentOption> Departments { get; } = [];

    /// <summary>
    /// 职位（按一侧与编码）
    /// </summary>
    public Dictionary<(string Side, string Code), PositionOption> Positions { get; } = [];

    /// <summary>
    /// 启用中的租户
    /// </summary>
    public Dictionary<string, TenantEntry> Tenants { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// 已登记的开放接口凭证（按 AppKey）
    /// </summary>
    public Dictionary<string, ApiCredentialRecord> Credentials { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// 演示日志的情节
/// </summary>
/// <remarks>
/// 名册上每个人按角色在最近两周的工作日上班时段登录与访问，最后一次成功登录正好是账号上记的最后登录时间与地址；
/// 另有一组串起多类日志的情节：锁定与停用、二次验证、模仿登录、切换租户、组织与授权调整、权限条件拦截、境外与深夜访问、暴力破解与封禁、
/// 开放接口签名调用、Webhook 投递、AI 回复与邮件网关
/// </remarks>
internal sealed partial class DemoAuditLogScenes
{
    private const string Platform = TenantIds.Platform;
    private const string Demo = DemoRoster.TenantId;
    private const string Admin = DemoRoster.AdminUserName;
    private const string WebhookClient = "openplatform.webhooks";
    private const string AiClient = "xihan.ai.openai";
    private const string HttpCallClient = "XiHan.BasicApp.Maintenance.HttpCall";
    private const string ErpHook = "https://hooks.erp.example.com/xihan/events";
    private const string CrmHook = "https://crm.example.com/webhooks/basicapp";
    private const string LlmEndpoint = "https://llm.example.com/v1/chat/completions";
    private const string MailGateway = "https://mail-gateway.example.com/api/v1/messages/digest";
    private const string IPhone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1";
    private const string Android = "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36";

    private static readonly string[] _browsers =
    [
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0",
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Safari/605.1.15",
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:133.0) Gecko/20100101 Firefox/133.0",
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
    ];

    private static readonly string[] _offices = ["10.20.1.15", "10.20.3.42", "192.168.31.8", "172.16.8.21", "116.228.10.66", "183.62.14.200", "58.33.104.12"];

    // 只要求登录的操作
    private static readonly string[] _selfReads = ["inbox.list", "approvals.list-started", "tasks.list", "my-login-logs.list", "my-activity.summary", "profile.get"];

    private static readonly string[] _employeeReads = ["chat-conversations.mine", "chat-messages.history", "workflow-instances.list", "workflow-launches.list", "reports.browse", "files.list"];

    private static readonly string[] _managerReads = ["users.list", "departments.tree", "memberships.list", "positions.list", "login-logs.list", "operation-logs.list", "workflow-assignees.users", "reports.list"];

    private static readonly string[] _financeReads = ["reports.list", "print-templates.list", "numbering-rules.list"];

    private static readonly string[] _salesReads = ["form-templates.list", "print-templates.list", "notifications.list"];

    private static readonly string[] _auditorReads = ["access-logs.list", "login-logs.list", "operation-logs.list", "diff-logs.list", "permission-change-logs.list", "condition-hits.list", "open-api-logs.list", "exception-logs.list", "traces.timeline", "chat-audit.list", "roles.list", "sessions.list"];

    private static readonly string[] _hrReads = ["users.list", "departments.tree", "memberships.list", "positions.list", "tenant-members.list"];

    private static readonly string[] _ownerReads = ["users.list", "departments.tree", "roles.list", "policies.list", "configs.list", "access-logs.list", "login-logs.list", "operation-logs.list", "diff-logs.list", "permission-change-logs.list", "condition-hits.list", "webhook-subscriptions.list", "sessions.list"];

    private static readonly string[] _operatorReads = ["tenants.list", "editions.list", "users.list", "sessions.list", "jobs.list", "job-runs.list", "caches.namespaces", "server.get", "notifications.list", "configs.list", "dicts.list", "storage-configs.list"];

    private static readonly string[] _observerReads = ["access-logs.list", "login-logs.list", "operation-logs.list", "exception-logs.list", "outbound-call-logs.list", "open-api-logs.list", "traces.timeline", "tenants.list", "users.list", "roles.list"];

    private static readonly string[] _employeeWrites = ["chat-messages.send", "workflow-instances.start", "files.start-upload"];

    // 常在线的人：几乎每个工作日都有访问
    private static readonly HashSet<string> _core = new(StringComparer.Ordinal) { Admin, "manager", "hr", "yangqing", "denghui", "songtao", "jiangbo", "chenjing", "liuyang", "zhangwei", "huangli", "platform.ops" };

    private readonly DemoAuditLogBuilder _b;
    private readonly DemoAuditDirectory _d;
    private readonly Dictionary<(string Home, string UserName), DemoAuditActor> _actors = [];

    /// <summary>
    /// 创建情节
    /// </summary>
    /// <param name="builder">构建器</param>
    /// <param name="directory">引用的现有数据</param>
    public DemoAuditLogScenes(DemoAuditLogBuilder builder, DemoAuditDirectory directory)
    {
        _b = builder;
        _d = directory;
    }

    /// <summary>
    /// 排好全部情节并执行
    /// </summary>
    public void Build()
    {
        // 先登记平台预置与演示租户的只记录策略，后面的每次调用都按它们判定命中
        _b.Policy(Platform, "preset.off-hours", "非工作时间访问", DemoAuditPolicyKind.OffHours, ConditionHitPhase.BeforeAuthentication);
        _b.Policy(Platform, "preset.overseas", "境外访问", DemoAuditPolicyKind.Overseas, ConditionHitPhase.BeforeAuthentication);
        _b.Policy(Platform, "preset.block-scripts", "爬虫与脚本访问", DemoAuditPolicyKind.Scripts, ConditionHitPhase.BeforeAuthentication);
        _b.Policy(Demo, "demo.off-hours", "非工作时间访问", DemoAuditPolicyKind.OffHours, ConditionHitPhase.AfterAuthentication);
        _b.Policy(Demo, "demo.overseas", "境外访问", DemoAuditPolicyKind.Overseas, ConditionHitPhase.AfterAuthentication);

        // 给每个账号定下常用的地址与客户端：地址取账号上记的最后登录地址，没有就轮流分一个
        var index = 0;
        foreach (var ((home, userName), user) in _d.Users.OrderBy(static u => u.Key.Home, StringComparer.Ordinal).ThenBy(static u => u.Key.UserName, StringComparer.Ordinal))
        {
            var i = index++;
            var ip = user.LastLoginIp ?? _offices[i % _offices.Length];
            var agent = i % 7 == 6 ? Android : _browsers[i % _browsers.Length];
            _actors.Add((home, userName), new DemoAuditActor(user.Id, userName, home, ip, agent) { SessionId = _b.NewId() });
        }

        // 排日程：先是每个人的日常（超级管理员不算，只在情节里出现），再是串起多类日志的情节
        foreach (var actor in _actors.Values.Where(static a => a.UserName != "superadmin"))
        {
            Daily(actor);
        }

        DemoStories();
        PlatformStories();
        OtherTenantStories();
        OpenApiCalls();
        MailDigests();
        // 全部排完才按时间先后执行，换会话与切换租户才对得上
        _b.Run();
    }

    /// <summary>
    /// 排一个人最近两周的日常登录与访问
    /// </summary>
    /// <remarks>
    /// 工作日上午到岗（有时重新登录、有时令牌过期续签），上午与下午各一段访问；最后一次登录与账号上记的一致
    /// </remarks>
    /// <param name="actor">排给谁</param>
    private void Daily(DemoAuditActor actor)
    {
        var user = _d.Users[(actor.Home, actor.UserName)];
        // 从没登录成功过的账号没有日常
        if (user.LastLoginAt is not { } last)
        {
            return;
        }

        var final = DateTime.SpecifyKind(last.UtcDateTime, DateTimeKind.Utc);
        var finalDay = _b.DaysAgo(final);
        // 到岗概率分三档：常在线的人最高，演示租户、平台与各租户管理员其次，其余最低
        var active = actor.Home is Demo or Platform || actor.UserName == Admin;
        var core = _core.Contains(actor.UserName) && actor.Home is Demo or Platform;
        var (reads, writes) = PersonaOf(actor);
        // 今天才登录、账号又已停用或锁定的，只留那次登录，不排别的访问
        var routine = user.Status == UserStatus.Active || finalDay > 0;
        for (var day = 13; routine && day > finalDay; day--)
        {
            // 最后一次登录之前的日子：只排工作日，并按概率挑着来
            if (!_b.IsWorkday(day) || !_b.Chance(core ? 0.45 : active ? 0.22 : 0.15))
            {
                continue;
            }

            var start = _b.Local(day, 8.6 + (_b.Random.NextDouble() * 1.4));
            // 有时重新登录，有时令牌过期先续签，其余沿用现有会话
            if (_b.Chance(core ? 0.12 : 0.25))
            {
                start = Enter(actor, start);
            }
            else if (_b.Chance(0.15))
            {
                var at = start;
                _b.At(at, () =>
                {
                    _b.Expired(actor, at);
                    _b.Refresh(actor, at.AddSeconds(1));
                });
                start = Shell(actor, at.AddSeconds(2), false);
            }

            Routine(actor, start, reads, writes, _b.Between(2, 3));
            if (_b.Chance(core ? 0.35 : 0.15))
            {
                Routine(actor, _b.Local(day, 14 + (_b.Random.NextDouble() * 3)), reads, writes, _b.Between(1, 2));
            }
        }

        // 最后一次登录照账号上记的时间来；非工作时间登录的只取当前用户，不加载整个壳层
        var offHours = DemoAuditLogBuilder.IsOffHours(final);
        var next = Enter(actor, final, !offHours);
        // 最后登录早于两周或不排日常的，到这次登录为止
        if (finalDay > 13 || !routine)
        {
            return;
        }

        if (offHours)
        {
            // 深夜或清早登录只看一眼，上班后接着用这个会话
            if (DemoAuditLogBuilder.HourOf(final) >= 8 || !_b.IsWorkday(finalDay))
            {
                return;
            }

            next = _b.Local(finalDay, 8.7 + _b.Random.NextDouble());
        }

        // 登录当天接着访问一段，下午可能再来一段
        next = Routine(actor, next, reads, writes, _b.Between(2, 3));
        var afternoon = _b.Local(finalDay, 14 + (_b.Random.NextDouble() * 3));
        if (afternoon > next && _b.Chance(0.4))
        {
            next = Routine(actor, afternoon, reads, writes, _b.Between(1, 2));
        }

        // 不是今天登录的人下班时退出，之后没再来
        var leave = next.AddMinutes(_b.Between(3, 40));
        if (finalDay > 0 && _b.Chance(0.6) && _b.DaysAgo(leave) == finalDay && !DemoAuditLogBuilder.IsOffHours(leave))
        {
            Logout(actor, leave);
        }
    }

    /// <summary>
    /// 一个人平时会调用哪些操作
    /// </summary>
    /// <param name="actor">调用方</param>
    /// <returns>读操作与写操作的清单；只有演示租户的员工角色有写操作</returns>
    private static (IReadOnlyList<string> Reads, IReadOnlyList<string> Writes) PersonaOf(DemoAuditActor actor)
    {
        // 平台的账号按岗位给
        if (actor.Home == Platform)
        {
            return actor.UserName switch
            {
                "platform.ops" or "platform.dev" => (_operatorReads, []),
                "platform.audit" => (_observerReads, []),
                _ => ([.. _selfReads, "tenants.list"], []),
            };
        }

        // 别的租户：管理员多看用户、组织与日志，其余人只看自己的
        if (actor.Home != Demo)
        {
            return actor.UserName == Admin ? ([.. _selfReads, "users.list", "departments.tree", "roles.list", "login-logs.list", "operation-logs.list"], []) : (_selfReads, []);
        }

        // 演示租户的管理员：所有者与部门经理的读操作合在一起
        if (actor.UserName == Admin)
        {
            return ([.. _ownerReads, .. _managerReads.Except(_ownerReads, StringComparer.Ordinal)], []);
        }

        // 演示租户的其他人：按名册上的角色累加，兼几个角色就都有
        var roles = DemoRoster.Find(actor.UserName)?.Roles ?? [];
        var reads = new List<string>(_selfReads);
        var writes = new List<string>();
        if (roles.Contains(DemoRoster.EmployeeRole))
        {
            reads.AddRange(_employeeReads);
            writes.AddRange(_employeeWrites);
        }

        if (roles.Contains(DemoRoster.DepartmentManagerRole))
        {
            reads.AddRange(_managerReads);
        }

        if (roles.Contains(DemoRoster.FinanceRole))
        {
            reads.AddRange(_financeReads);
        }

        if (roles.Contains(DemoRoster.SalesRole))
        {
            reads.AddRange(_salesReads);
        }

        if (roles.Contains(DemoRoster.AuditorRole))
        {
            reads.AddRange(_auditorReads);
        }

        if (roles.Contains(DemoRoster.HrSpecialistRole))
        {
            reads.AddRange(_hrReads);
        }

        return ([.. reads.Distinct(StringComparer.Ordinal)], writes);
    }

    /// <summary>
    /// 登录，随后发出前端的壳层请求
    /// </summary>
    /// <remarks>
    /// 开了双因素的先过二次验证
    /// </remarks>
    /// <param name="actor">登录的人</param>
    /// <param name="at">登录成功的时间（UTC）</param>
    /// <param name="shell">是否加载整个壳层；为假只取当前用户</param>
    /// <param name="detail">登录方式的说明</param>
    /// <returns>可以开始访问的时间</returns>
    private DateTime Enter(DemoAuditActor actor, DateTime at, bool shell = true, string? detail = null)
    {
        // 开了双因素：密码在前十几到几十秒通过，登录时间记在二次验证通过的那一刻
        if (TwoFactorOn(actor, at))
        {
            var challenge = at.AddSeconds(-_b.Between(15, 40));
            _b.At(challenge, () => _b.Challenge(actor, challenge));
            _b.At(at, () => _b.SignIn(actor, at, "auth.verify-two-factor", detail));
        }
        else
        {
            _b.At(at, () => _b.SignIn(actor, at, detail: detail));
        }

        return Shell(actor, at.AddSeconds(1), shell);
    }

    /// <summary>
    /// 这个人在这个时间是否已开启双因素
    /// </summary>
    /// <remarks>
    /// 名单与身份的演示种子同一份；邓辉的开启写在情节里（审计员角色要求双因素），按情节里的时间算，其余人在日志开始之前就开了
    /// </remarks>
    /// <param name="actor">登录的人</param>
    /// <param name="at">时间（UTC）</param>
    /// <returns>已开启为真</returns>
    private bool TwoFactorOn(DemoAuditActor actor, DateTime at)
        => actor.Home == Demo
            && DemoRoster.TwoFactorEnabledDaysAgo.ContainsKey(actor.UserName)
            && (actor.UserName != "denghui" || at > TwoFactorEnabledAt);

    /// <summary>
    /// 邓辉头一次开启双因素的时间
    /// </summary>
    private DateTime TwoFactorEnabledAt => _b.Local(_b.Workday(12), 11.2);

    /// <summary>
    /// 排前端进入时的壳层请求
    /// </summary>
    /// <param name="actor">调用方</param>
    /// <param name="at">第一个请求的时间（UTC）</param>
    /// <param name="full">是否加载整个壳层；为假只取当前用户</param>
    /// <returns>可以开始访问的时间</returns>
    private DateTime Shell(DemoAuditActor actor, DateTime at, bool full = true)
    {
        string[] ops = full ? ["auth.me", "auth.permissions", "workbench.widgets", "inbox.popups"] : ["auth.me"];
        foreach (var op in ops)
        {
            // at 会接着往后推，日程里的动作要晚些才执行，先把这次的时间定下来
            var t = at;
            _b.At(t, () => _b.Call(actor, t, op, durationMs: _b.Between(3, 60)));
            at = at.AddSeconds(_b.Between(1, 3));
        }

        return at.AddMinutes(_b.Between(1, 4));
    }

    /// <summary>
    /// 从某个时间起随机访问一段
    /// </summary>
    /// <param name="actor">调用方</param>
    /// <param name="start">开始时间（UTC）</param>
    /// <param name="reads">可选的读操作</param>
    /// <param name="writes">可能发生的写操作</param>
    /// <param name="count">抽几次读操作，抽到重复的只访问一次</param>
    /// <returns>访问结束的时间</returns>
    private DateTime Routine(DemoAuditActor actor, DateTime start, IReadOnlyList<string> reads, IReadOnlyList<string> writes, int count)
    {
        var at = start;
        var picked = new List<string>();
        for (var i = 0; i < count; i++)
        {
            picked.Add(_b.Pick(reads));
        }

        foreach (var op in picked.Distinct(StringComparer.Ordinal))
        {
            var t = at;
            _b.At(t, () => _b.Call(actor, t, op));
            at = t.AddMinutes(1 + (_b.Random.NextDouble() * 8));
        }

        foreach (var write in writes)
        {
            // 写操作按概率发生：发消息较常见，发起流程与上传文件偶尔才有
            if (!_b.Chance(write == "chat-messages.send" ? 0.25 : 0.06))
            {
                continue;
            }

            var t = at;
            // 上传是两步：开始上传，传完再确认
            if (write == "files.start-upload")
            {
                _b.At(t, () => _b.Call(actor, t, "files.start-upload"));
                var done = t.AddSeconds(_b.Between(3, 20));
                _b.At(done, () => _b.Call(actor, done, "files.complete-upload"));
            }
            else
            {
                _b.At(t, () => _b.Call(actor, t, write));
            }

            at = t.AddMinutes(1 + (_b.Random.NextDouble() * 5));
        }

        return at;
    }

    /// <summary>
    /// 排一次主动退出登录
    /// </summary>
    /// <param name="actor">退出的人</param>
    /// <param name="at">时间（UTC）</param>
    private void Logout(DemoAuditActor actor, DateTime at) => _b.At(at, () => _b.Event(_b.Call(actor, at, "auth.logout"), LoginEvent.Logout));

    /// <summary>
    /// 按登录名取情节里的人
    /// </summary>
    /// <param name="userName">登录名</param>
    /// <param name="home">注册地</param>
    /// <returns>没有这个账号为空</returns>
    private DemoAuditActor? A(string userName, string home = Demo) => _actors.GetValueOrDefault((home, userName));

    /// <summary>
    /// 按登录名取账号
    /// </summary>
    /// <param name="userName">登录名</param>
    /// <param name="home">注册地</param>
    /// <returns>没有这个账号为空</returns>
    private SysUser? U(string userName, string home = Demo) => _d.Users.GetValueOrDefault((home, userName));

    /// <summary>
    /// 按编码取角色
    /// </summary>
    /// <param name="code">角色编码</param>
    /// <param name="side">角色所在的一侧</param>
    /// <returns>没有这个角色为空</returns>
    private RoleOption? Role(string code, string side = Demo) => _d.Roles.GetValueOrDefault((side, code));

    /// <summary>
    /// 按编码取部门
    /// </summary>
    /// <param name="code">部门编码</param>
    /// <param name="side">部门所在的一侧</param>
    /// <returns>没有这个部门为空</returns>
    private DepartmentOption? Department(string code, string side = Demo) => _d.Departments.GetValueOrDefault((side, code));

    /// <summary>
    /// 按编码取职位
    /// </summary>
    /// <param name="code">职位编码</param>
    /// <param name="side">职位所在的一侧</param>
    /// <returns>没有这个职位为空</returns>
    private PositionOption? Position(string code, string side = Demo) => _d.Positions.GetValueOrDefault((side, code));

    /// <summary>
    /// 这个人的情节排在几天前
    /// </summary>
    /// <remarks>
    /// 取这个人最后一次登录之前的最近工作日：最后登录之后就没再来过，排在后面会与账号上记的对不上
    /// </remarks>
    /// <param name="userName">登录名</param>
    /// <param name="preferred">想排在几天前</param>
    /// <param name="home">注册地</param>
    /// <returns>几天前</returns>
    private int StoryDay(string userName, int preferred, string home = Demo)
    {
        var final = U(userName, home)?.LastLoginAt is { } last ? _b.DaysAgo(last.UtcDateTime) : 0;
        return _b.Workday(Math.Max(preferred, final + 1));
    }

    /// <summary>
    /// 排一次带数据变更的调用
    /// </summary>
    /// <param name="actor">调用方</param>
    /// <param name="at">时间（UTC）</param>
    /// <param name="operationId">操作 ID</param>
    /// <param name="routeId">路由里的标识；路由不带标识为空</param>
    /// <param name="entityType">实体类型全名</param>
    /// <param name="table">表名</param>
    /// <param name="entityId">实体主键</param>
    /// <param name="kind">变更类型</param>
    /// <param name="before">改前的列；新增为空</param>
    /// <param name="after">改后的列；删除为空</param>
    /// <param name="also">同一次调用里还要记的日志；没有为空</param>
    private void Change(DemoAuditActor actor, DateTime at, string operationId, string? routeId, string entityType, string table, Guid entityId, DiffKind kind, DemoRow? before, DemoRow? after, Action<DemoAuditCall?>? also = null)
        => _b.At(at, () =>
        {
            var call = _b.Call(actor, at, operationId, routeId);
            _b.Diff(call, kind, entityType, table, entityId, before, after);
            also?.Invoke(call);
        });

    /// <summary>
    /// 排一次没成功的调用
    /// </summary>
    /// <param name="actor">调用方</param>
    /// <param name="at">时间（UTC）</param>
    /// <param name="operationId">操作 ID</param>
    /// <param name="error">失败</param>
    /// <param name="routeId">路由里的标识；路由不带标识为空</param>
    /// <param name="durationMs">耗时；为空按操作随机</param>
    private void Reject(DemoAuditActor actor, DateTime at, string operationId, Error error, string? routeId = null, long? durationMs = null)
        => _b.At(at, () => _b.Call(actor, at, operationId, routeId, error, durationMs));

    /// <summary>
    /// 排一次以未处理异常结束的调用
    /// </summary>
    /// <param name="actor">调用方</param>
    /// <param name="at">时间（UTC）</param>
    /// <param name="operationId">操作 ID</param>
    /// <param name="routeId">路由里的标识；路由不带标识为空</param>
    /// <param name="exceptionType">异常类型全名</param>
    /// <param name="message">异常消息</param>
    /// <param name="source">异常来源（程序集名）</param>
    /// <param name="frames">堆栈帧，每行一个</param>
    private void Crash(DemoAuditActor actor, DateTime at, string operationId, string? routeId, string exceptionType, string message, string source, params string[] frames)
        => _b.At(at, () => _b.Crash(_b.Call(actor, at, operationId, routeId, DemoAuditLogBuilder.Unexpected, _b.Between(40, 1800)), exceptionType, message, source, frames));

    /// <summary>
    /// 排一次领域事件的 Webhook 投递
    /// </summary>
    /// <remarks>
    /// 投递给 ERP 与 CRM 两个订阅方，每次投递一条出站调用，失败的过几分钟重试
    /// </remarks>
    /// <param name="at">事件发生的时间（UTC）</param>
    /// <param name="topic">事件主题</param>
    /// <param name="data">事件数据（JSON 文本）</param>
    /// <param name="attempts">每次投递的地址、状态码、异常、耗时、响应与距事件发生的秒数</param>
    private void Webhook(DateTime at, string topic, string data, params (string Url, int? Status, string? Error, long DurationMs, string? Response, double AfterSeconds)[] attempts)
    {
        // 事件 ID 与正文只生成一次：重试发的是同一个事件
        var eventId = _b.NewId().ToString("D");
        var body = string.Create(CultureInfo.InvariantCulture, $"{{\"id\":\"{eventId}\",\"type\":\"{topic}\",\"time\":\"{at:O}\",\"data\":{data}}}");
        foreach (var attempt in attempts)
        {
            var t = at.AddSeconds(attempt.AfterSeconds);
            _b.At(t, () => _b.Outbound(Demo, null, t, WebhookClient, "POST", attempt.Url, attempt.Status, attempt.DurationMs, attempt.Error, eventId, body, attempt.Response));
        }
    }

    /// <summary>
    /// 时间的 ISO 8601 文本
    /// </summary>
    /// <param name="at">时间</param>
    /// <returns>往返格式的文本</returns>
    private static string Iso(DateTime at) => at.ToString("O", CultureInfo.InvariantCulture);

    /// <summary>
    /// 带时区偏移的时间的 ISO 8601 文本
    /// </summary>
    /// <param name="at">时间</param>
    /// <returns>往返格式的文本</returns>
    private static string Iso(DateTimeOffset at) => at.ToString("O", CultureInfo.InvariantCulture);
}
