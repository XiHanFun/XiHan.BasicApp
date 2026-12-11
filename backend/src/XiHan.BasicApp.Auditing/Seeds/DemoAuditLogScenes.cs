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
        _b.Policy(Platform, "preset.off-hours", "非工作时间访问", DemoAuditPolicyKind.OffHours, ConditionHitPhase.BeforeAuthentication);
        _b.Policy(Platform, "preset.overseas", "境外访问", DemoAuditPolicyKind.Overseas, ConditionHitPhase.BeforeAuthentication);
        _b.Policy(Platform, "preset.block-scripts", "爬虫与脚本访问", DemoAuditPolicyKind.Scripts, ConditionHitPhase.BeforeAuthentication);
        _b.Policy(Demo, "demo.off-hours", "非工作时间访问", DemoAuditPolicyKind.OffHours, ConditionHitPhase.AfterAuthentication);
        _b.Policy(Demo, "demo.overseas", "境外访问", DemoAuditPolicyKind.Overseas, ConditionHitPhase.AfterAuthentication);

        var index = 0;
        foreach (var ((home, userName), user) in _d.Users.OrderBy(static u => u.Key.Home, StringComparer.Ordinal).ThenBy(static u => u.Key.UserName, StringComparer.Ordinal))
        {
            var i = index++;
            var ip = user.LastLoginIp ?? _offices[i % _offices.Length];
            var agent = i % 7 == 6 ? Android : _browsers[i % _browsers.Length];
            _actors.Add((home, userName), new DemoAuditActor(user.Id, userName, home, ip, agent) { SessionId = _b.NewId() });
        }

        foreach (var actor in _actors.Values.Where(static a => a.UserName != "superadmin"))
        {
            Daily(actor);
        }

        DemoStories();
        PlatformStories();
        OtherTenantStories();
        OpenApiCalls();
        MailDigests();
        _b.Run();
    }

    // 每天的上下班：工作日上午到岗（有时重新登录、有时令牌过期续签），上午与下午各一段访问；最后一次登录与账号上记的一致
    private void Daily(DemoAuditActor actor)
    {
        var user = _d.Users[(actor.Home, actor.UserName)];
        if (user.LastLoginAt is not { } last)
        {
            return;
        }

        var final = DateTime.SpecifyKind(last.UtcDateTime, DateTimeKind.Utc);
        var finalDay = _b.DaysAgo(final);
        var active = actor.Home is Demo or Platform || actor.UserName == Admin;
        var core = _core.Contains(actor.UserName) && actor.Home is Demo or Platform;
        var (reads, writes) = PersonaOf(actor);
        var routine = user.Status == UserStatus.Active || finalDay > 0;
        for (var day = 13; routine && day > finalDay; day--)
        {
            if (!_b.IsWorkday(day) || !_b.Chance(core ? 0.45 : active ? 0.22 : 0.15))
            {
                continue;
            }

            var start = _b.Local(day, 8.6 + (_b.Random.NextDouble() * 1.4));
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

        var offHours = DemoAuditLogBuilder.IsOffHours(final);
        var next = Enter(actor, final, !offHours);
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

    private static (IReadOnlyList<string> Reads, IReadOnlyList<string> Writes) PersonaOf(DemoAuditActor actor)
    {
        if (actor.Home == Platform)
        {
            return actor.UserName switch
            {
                "platform.ops" or "platform.dev" => (_operatorReads, []),
                "platform.audit" => (_observerReads, []),
                _ => ([.. _selfReads, "tenants.list"], []),
            };
        }

        if (actor.Home != Demo)
        {
            return actor.UserName == Admin ? ([.. _selfReads, "users.list", "departments.tree", "roles.list", "login-logs.list", "operation-logs.list"], []) : (_selfReads, []);
        }

        if (actor.UserName == Admin)
        {
            return ([.. _ownerReads, .. _managerReads.Except(_ownerReads, StringComparer.Ordinal)], []);
        }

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

    // 登录（开了双因素的先过二次验证），随后前端的壳层请求
    private DateTime Enter(DemoAuditActor actor, DateTime at, bool shell = true, string? detail = null)
    {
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

    // 邓辉（审计员角色要求双因素）十二天前开启了双因素
    private bool TwoFactorOn(DemoAuditActor actor, DateTime at) => actor.Home == Demo && actor.UserName == "denghui" && at > TwoFactorEnabledAt;

    private DateTime TwoFactorEnabledAt => _b.Local(_b.Workday(12), 11.2);

    private DateTime Shell(DemoAuditActor actor, DateTime at, bool full = true)
    {
        string[] ops = full ? ["auth.me", "auth.permissions", "workbench.widgets", "inbox.popups"] : ["auth.me"];
        foreach (var op in ops)
        {
            var t = at;
            _b.At(t, () => _b.Call(actor, t, op, durationMs: _b.Between(3, 60)));
            at = at.AddSeconds(_b.Between(1, 3));
        }

        return at.AddMinutes(_b.Between(1, 4));
    }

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
            if (!_b.Chance(write == "chat-messages.send" ? 0.25 : 0.06))
            {
                continue;
            }

            var t = at;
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

    private void Logout(DemoAuditActor actor, DateTime at) => _b.At(at, () => _b.Event(_b.Call(actor, at, "auth.logout"), LoginEvent.Logout));

    private DemoAuditActor? A(string userName, string home = Demo) => _actors.GetValueOrDefault((home, userName));

    private SysUser? U(string userName, string home = Demo) => _d.Users.GetValueOrDefault((home, userName));

    private RoleOption? Role(string code, string side = Demo) => _d.Roles.GetValueOrDefault((side, code));

    private DepartmentOption? Department(string code, string side = Demo) => _d.Departments.GetValueOrDefault((side, code));

    private PositionOption? Position(string code, string side = Demo) => _d.Positions.GetValueOrDefault((side, code));

    // 情节当天：这个人最后一次登录之前（之后他没再来）的最近工作日
    private int StoryDay(string userName, int preferred, string home = Demo)
    {
        var final = U(userName, home)?.LastLoginAt is { } last ? _b.DaysAgo(last.UtcDateTime) : 0;
        return _b.Workday(Math.Max(preferred, final + 1));
    }

    // 一次带数据变更的调用
    private void Change(DemoAuditActor actor, DateTime at, string operationId, string? routeId, string entityType, string table, Guid entityId, DiffKind kind, DemoRow? before, DemoRow? after, Action<DemoAuditCall?>? also = null)
        => _b.At(at, () =>
        {
            var call = _b.Call(actor, at, operationId, routeId);
            _b.Diff(call, kind, entityType, table, entityId, before, after);
            also?.Invoke(call);
        });

    private void Reject(DemoAuditActor actor, DateTime at, string operationId, Error error, string? routeId = null, long? durationMs = null)
        => _b.At(at, () => _b.Call(actor, at, operationId, routeId, error, durationMs));

    private void Crash(DemoAuditActor actor, DateTime at, string operationId, string? routeId, string exceptionType, string message, string source, params string[] frames)
        => _b.At(at, () => _b.Crash(_b.Call(actor, at, operationId, routeId, DemoAuditLogBuilder.Unexpected, _b.Between(40, 1800)), exceptionType, message, source, frames));

    // 领域事件投递给两个订阅方：每次投递一条出站调用，失败的过几分钟重试
    private void Webhook(DateTime at, string topic, string data, params (string Url, int? Status, string? Error, long DurationMs, string? Response, double AfterSeconds)[] attempts)
    {
        var eventId = _b.NewId().ToString("D");
        var body = string.Create(CultureInfo.InvariantCulture, $"{{\"id\":\"{eventId}\",\"type\":\"{topic}\",\"time\":\"{at:O}\",\"data\":{data}}}");
        foreach (var attempt in attempts)
        {
            var t = at.AddSeconds(attempt.AfterSeconds);
            _b.At(t, () => _b.Outbound(Demo, null, t, WebhookClient, "POST", attempt.Url, attempt.Status, attempt.DurationMs, attempt.Error, eventId, body, attempt.Response));
        }
    }

    private static string Iso(DateTime at) => at.ToString("O", CultureInfo.InvariantCulture);

    private static string Iso(DateTimeOffset at) => at.ToString("O", CultureInfo.InvariantCulture);
}
