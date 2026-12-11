// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Auditing.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Runtime.Clients;
using XiHan.Framework.Auditing.Database.Trail;
using XiHan.Framework.Hosting.AspNetCore;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Http;
using XiHan.Framework.Protocols.Http.Routing;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Network;

namespace XiHan.BasicApp.Auditing.Seeds;

/// <summary>
/// 演示日志的构建器
/// </summary>
/// <remarks>
/// 先排日程再按时间先后逐项执行：登录换会话，之后的调用沿用当前会话。每次调用一个 trace-id，访问日志与审计操作的操作日志一起记，
/// 数据变更、权限变更、条件命中、出站调用与异常挂在同一个 trace-id 上。路由、状态码、结果分类与提示文案取运行中的操作登记与本地化，与真实调用一致；
/// 宿主没登记的操作（可选模块关掉）整条跳过。匿名调用（登录、刷新、签名调用）的访问日志与真实的一样落在平台一侧
/// 访问策略照预置与演示租户的只记录策略逐次判定：非工作时间、境外地址（按地址库）、脚本客户端
/// </remarks>
internal sealed class DemoAuditLogBuilder
{
    /// <summary>
    /// 演示 trace-id 的前缀
    /// </summary>
    /// <remarks>
    /// 真实的 trace-id 是 32 位随机十六进制，撞上这个前缀的概率可以忽略；一侧有带这个前缀的访问日志即这批写过
    /// </remarks>
    public const string TracePrefix = "de30";

    /// <summary>
    /// 提示文案的区域
    /// </summary>
    public const string Locale = "zh-CN";

    /// <summary>
    /// 登录失败自动封禁的命中编码
    /// </summary>
    public const string AutoBanCode = "login-auto-ban";

    private const string Platform = TenantIds.Platform;

    private static readonly TimeSpan _offset = TimeSpan.FromHours(8);

    private static readonly string[] _machines = ["basicapp-api-01", "basicapp-api-02"];

    private static readonly string[] _scripts = ["curl", "python-requests", "Go-http-client", "Wget", "Scrapy", "HttpClient"];

    private readonly OperationRegistry _registry;
    private readonly HttpProtocolOptions _http;
    private readonly AuditedOperations _audited;
    private readonly AuditLogOptions _logOptions;
    private readonly IMessageLocalizer _localizer;
    private readonly IIpRegionResolver? _regions;
    private readonly IIdGenerator<Guid> _ids;
    private readonly string _environmentName;
    private readonly Dictionary<string, DemoAuditSide> _sides = new(StringComparer.Ordinal);
    private readonly List<(DateTime At, long Order, Action Act)> _agenda = [];
    private readonly Dictionary<string, UserAgentInfo> _agents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IpRegion?> _ipRegions = new(StringComparer.Ordinal);
    private readonly Dictionary<HitKey, SysConditionHit> _hits = [];
    private readonly List<DemoAuditPolicy> _policies = [];
    private long _order;
    private long _sequence;
    private int _traces;

    /// <summary>
    /// 创建构建器
    /// </summary>
    /// <param name="now">当前时间（UTC）</param>
    /// <param name="floor">最早可写的时间（UTC，保留期之内）</param>
    /// <param name="registry">操作登记</param>
    /// <param name="http">HTTP 协议配置（路由）</param>
    /// <param name="audited">记操作日志的操作</param>
    /// <param name="logOptions">日志配置（访问日志开关与排除项）</param>
    /// <param name="localizer">文案</param>
    /// <param name="regions">地址归属地（没装为空）</param>
    /// <param name="ids">标识生成器</param>
    /// <param name="environmentName">宿主环境名</param>
    public DemoAuditLogBuilder(DateTime now, DateTime floor, OperationRegistry registry, HttpProtocolOptions http, AuditedOperations audited, AuditLogOptions logOptions, IMessageLocalizer localizer, IIpRegionResolver? regions, IIdGenerator<Guid> ids, string? environmentName)
    {
        Now = DateTime.SpecifyKind(now, DateTimeKind.Utc);
        Floor = DateTime.SpecifyKind(floor, DateTimeKind.Utc);
        _registry = registry;
        _http = http;
        _audited = audited;
        _logOptions = logOptions;
        _localizer = localizer;
        _regions = regions;
        _ids = ids;
        _environmentName = string.IsNullOrWhiteSpace(environmentName) ? "Production" : environmentName;
    }

    /// <summary>
    /// 当前时间（UTC）
    /// </summary>
    public DateTime Now { get; }

    /// <summary>
    /// 最早可写的时间（UTC）
    /// </summary>
    public DateTime Floor { get; }

    /// <summary>
    /// 固定种子的随机数，同一时刻重建结果一样
    /// </summary>
    public Random Random { get; } = new(20261211);

    /// <summary>
    /// 写出的各侧
    /// </summary>
    public IReadOnlyCollection<DemoAuditSide> Sides => _sides.Values;

    /// <summary>
    /// 登记一条生效中的只记录策略
    /// </summary>
    public void Policy(string side, string code, string name, DemoAuditPolicyKind kind, ConditionHitPhase phase)
        => _policies.Add(new DemoAuditPolicy(side, code, name, kind, phase));

    /// <summary>
    /// 取一侧（没有即建）
    /// </summary>
    public DemoAuditSide Side(string tenantId)
    {
        if (!_sides.TryGetValue(tenantId, out var side))
        {
            side = new DemoAuditSide(tenantId);
            _sides.Add(tenantId, side);
        }

        return side;
    }

    /// <summary>
    /// 这个操作登记了没有
    /// </summary>
    public bool Has(string operationId) => _registry.Find(operationId).HasValue;

    /// <summary>
    /// 操作要求的权限码
    /// </summary>
    public IReadOnlyList<string> PermissionsOf(string operationId)
        => _registry.Find(operationId).TryGetValue(out var operation) && operation.Contract.Permission is { } permission ? [permission] : [];

    /// <summary>
    /// 排进日程
    /// </summary>
    /// <remarks>
    /// 早于保留期或晚于当前时间的不排
    /// </remarks>
    public void At(DateTime at, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (at >= Floor && at <= Now)
        {
            _agenda.Add((DateTime.SpecifyKind(at, DateTimeKind.Utc), _order++, action));
        }
    }

    /// <summary>
    /// 按时间先后执行日程
    /// </summary>
    public void Run()
    {
        foreach (var (_, _, act) in _agenda.OrderBy(static a => a.At).ThenBy(static a => a.Order).ToList())
        {
            act();
        }

        _agenda.Clear();
        foreach (var hit in _hits.Values)
        {
            Side(hit.TenantId).ConditionHits.Add(hit);
        }

        _hits.Clear();
    }

    /// <summary>
    /// 本地（UTC+8）某天某个钟点的 UTC 时间
    /// </summary>
    /// <param name="daysAgo">几天前（0 为今天）</param>
    /// <param name="hour">钟点（可带小数）</param>
    public DateTime Local(int daysAgo, double hour)
    {
        var today = (Now + _offset).Date;
        return DateTime.SpecifyKind(today.AddDays(-daysAgo).AddHours(hour) - _offset, DateTimeKind.Utc);
    }

    /// <summary>
    /// 一个 UTC 时间是本地的几天前
    /// </summary>
    public int DaysAgo(DateTime at) => ((Now + _offset).Date - (at + _offset).Date).Days;

    /// <summary>
    /// 本地钟点
    /// </summary>
    public static double HourOf(DateTime at) => (at + _offset).TimeOfDay.TotalHours;

    /// <summary>
    /// 本地的几天前是不是工作日
    /// </summary>
    public bool IsWorkday(int daysAgo) => (Now + _offset).Date.AddDays(-daysAgo).DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    /// <summary>
    /// 本地时间是不是非工作时间
    /// </summary>
    /// <remarks>
    /// 与访问策略模板「非工作时间访问」一致：周末全天，工作日 08:00–20:00 之外
    /// </remarks>
    public static bool IsOffHours(DateTime at)
    {
        var local = at + _offset;
        return local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || local.Hour < 8 || local.Hour >= 20;
    }

    /// <summary>
    /// 离几天前最近的工作日
    /// </summary>
    /// <remarks>
    /// 先往前找，十四天内没有再往后找
    /// </remarks>
    public int Workday(int daysAgo)
    {
        for (var day = daysAgo; day <= 13; day++)
        {
            if (IsWorkday(day))
            {
                return day;
            }
        }

        for (var day = daysAgo - 1; day >= 0; day--)
        {
            if (IsWorkday(day))
            {
                return day;
            }
        }

        return daysAgo;
    }

    /// <summary>
    /// 新的标识
    /// </summary>
    public Guid NewId() => _ids.NewId();

    /// <summary>
    /// 在区间里取一个整数（含两端）
    /// </summary>
    public int Between(int min, int max) => Random.Next(min, max + 1);

    /// <summary>
    /// 按概率为真
    /// </summary>
    public bool Chance(double probability) => Random.NextDouble() < probability;

    /// <summary>
    /// 随机取一个
    /// </summary>
    public T Pick<T>(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items[Random.Next(items.Count)];
    }

    /// <summary>
    /// 构造一条失败
    /// </summary>
    public static Error Fail(string code, string messageKey, params (string Name, object? Value)[] arguments)
        => new(code, messageKey, arguments.Length == 0 ? null : MessageArguments.Of(arguments));

    /// <summary>
    /// 未处理异常对应的失败
    /// </summary>
    public static Error Unexpected { get; } = Error.Unexpected(KernelErrors.Unexpected, KernelMessages.UnhandledException);

    /// <summary>
    /// 已登录的调用
    /// </summary>
    /// <param name="actor">调用方（用它当前所在的一侧与会话）</param>
    /// <param name="at">发生时间（UTC）</param>
    /// <param name="operationId">操作 ID</param>
    /// <param name="id">路由里的标识</param>
    /// <param name="error">失败；为空即成功</param>
    /// <param name="durationMs">耗时；为空按操作随机</param>
    public DemoAuditCall? Call(DemoAuditActor actor, DateTime at, string operationId, string? id = null, Error? error = null, long? durationMs = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return Request(actor.Side, actor, actor.Ip, actor.UserAgent, at, operationId, id, error, durationMs);
    }

    /// <summary>
    /// 匿名调用
    /// </summary>
    /// <remarks>
    /// 没有登录态即没有租户，访问日志落在平台一侧
    /// </remarks>
    public DemoAuditCall? Anonymous(string ip, string userAgent, DateTime at, string operationId, Error? error = null, long? durationMs = null)
        => Request(Platform, null, ip, userAgent, at, operationId, null, error, durationMs);

    /// <summary>
    /// 登录日志
    /// </summary>
    /// <remarks>
    /// 公共列取调用的地址与客户端；一侧、主体与会话按登录流程实际写入的值传
    /// </remarks>
    public void Login(DemoAuditCall? call, string side, LoginEvent loginEvent, Guid? userId, string? userName, Guid? sessionId, string? accountTenantId, Error? error = null, string? detail = null, Guid? impersonatorUserId = null)
    {
        if (call is not { } c)
        {
            return;
        }

        var agent = AgentOf(c.UserAgent);
        Side(side).Logins.Add(new SysLoginLog
        {
            Id = _ids.NewId(),
            OccurredAt = c.At,
            TraceId = c.TraceId,
            TenantId = side,
            UserId = userId,
            UserName = userName,
            SessionId = sessionId,
            ClientIp = c.Ip,
            UserAgent = c.UserAgent,
            Event = loginEvent,
            Succeeded = error is null,
            ErrorCode = error?.Code,
            ErrorMessage = error is null ? null : Message(error),
            AccountTenantId = accountTenantId,
            ImpersonatorUserId = impersonatorUserId,
            Detail = detail,
            Browser = agent.Browser,
            Os = agent.Os,
            Device = agent.Device,
        });
    }

    /// <summary>
    /// 已登录时发起的本人登录事件
    /// </summary>
    public void Event(DemoAuditCall? call, LoginEvent loginEvent, Error? error = null, string? detail = null)
    {
        if (call is { Actor: { } actor } c)
        {
            Login(c, c.Side, loginEvent, actor.Id, actor.UserName, actor.SessionId, actor.Home, error, detail);
        }
    }

    /// <summary>
    /// 一次成功登录：换一个新会话
    /// </summary>
    /// <param name="actor">登录的人（在它的注册地登录）</param>
    /// <param name="at">时间</param>
    /// <param name="operationId">登录方式的操作</param>
    /// <param name="detail">登录方式的说明</param>
    public DemoAuditCall? SignIn(DemoAuditActor actor, DateTime at, string operationId = "auth.login", string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var call = Anonymous(actor.Ip, actor.UserAgent, at, operationId, durationMs: Between(160, 520));
        if (call is not { } c)
        {
            return null;
        }

        actor.Side = actor.Home;
        actor.SessionId = NewId();
        if (operationId == "auth.login")
        {
            LoginPolicies(c, actor.Home);
        }

        Login(c, actor.Home, LoginEvent.Login, actor.Id, actor.UserName, actor.SessionId, actor.Home, detail: detail);
        return c;
    }

    /// <summary>
    /// 账号开了双因素：密码通过后先发起二次验证
    /// </summary>
    public DemoAuditCall? Challenge(DemoAuditActor actor, DateTime at)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var call = Anonymous(actor.Ip, actor.UserAgent, at, "auth.login", durationMs: Between(160, 420));
        if (call is { } c)
        {
            LoginPolicies(c, actor.Home);
            Login(c, actor.Home, LoginEvent.TwoFactorChallenge, actor.Id, actor.UserName, null, actor.Home);
        }

        return call;
    }

    /// <summary>
    /// 登录失败
    /// </summary>
    /// <param name="side">日志落在的一侧（租户核实前为平台）</param>
    /// <param name="ip">地址</param>
    /// <param name="userAgent">客户端</param>
    /// <param name="at">时间</param>
    /// <param name="error">失败</param>
    /// <param name="userName">输入的登录名</param>
    /// <param name="accountTenantId">输入的租户</param>
    /// <param name="userId">查到账号才有</param>
    /// <param name="operationId">登录方式的操作</param>
    public DemoAuditCall? FailedSignIn(string side, string ip, string userAgent, DateTime at, Error error, string userName, string accountTenantId, Guid? userId = null, string operationId = "auth.login")
    {
        ArgumentNullException.ThrowIfNull(error);
        var call = Anonymous(ip, userAgent, at, operationId, error, Between(40, 260));
        if (call is { } c && operationId == "auth.login" && !string.Equals(side, Platform, StringComparison.Ordinal))
        {
            LoginPolicies(c, side);
        }

        Login(call, side, LoginEvent.Login, userId, userName, null, accountTenantId, error);
        return call;
    }

    /// <summary>
    /// 续签：前端带刷新令牌换新的访问令牌
    /// </summary>
    public DemoAuditCall? Refresh(DemoAuditActor actor, DateTime at, Error? error = null, string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var call = Anonymous(actor.Ip, actor.UserAgent, at, "auth.refresh", error, Between(20, 90));
        Login(call, actor.Side, LoginEvent.Refresh, actor.Id, actor.UserName, actor.SessionId, actor.Home, error, detail);
        return call;
    }

    /// <summary>
    /// 访问令牌过期后的调用
    /// </summary>
    /// <remarks>
    /// 令牌无效即匿名，落在平台一侧，401
    /// </remarks>
    public DemoAuditCall? Expired(DemoAuditActor actor, DateTime at, string operationId = "auth.me")
    {
        ArgumentNullException.ThrowIfNull(actor);
        return Anonymous(actor.Ip, actor.UserAgent, at, operationId, Fail(SecurityErrors.InvalidCredential, SecurityMessages.InvalidToken), Between(2, 9));
    }

    /// <summary>
    /// 数据变更
    /// </summary>
    /// <remarks>
    /// 修改按前后值算出改动的列；前后值只写这次相关的列（真实日志是整行）
    /// </remarks>
    public void Diff(DemoAuditCall? call, DiffKind kind, string entityType, string table, Guid entityId, DemoRow? before, DemoRow? after)
    {
        if (call is not { } c)
        {
            return;
        }

        var changed = kind == DiffKind.Update && before is not null && after is not null ? string.Join(',', after.ChangedFrom(before)) : null;
        Side(c.Side).Diffs.Add(Stamp(new SysDiffLog
        {
            OperationId = c.OperationId,
            Kind = kind,
            EntityType = entityType,
            TableName = table,
            EntityId = entityId.ToString("D"),
            Before = before?.ToJson(),
            After = after?.ToJson(),
            ChangedFields = changed,
        }, c, c.Side));
    }

    /// <summary>
    /// 权限变更
    /// </summary>
    public void Change(DemoAuditCall? call, PermissionChangeType type, Guid? roleId = null, string? roleName = null, Guid? targetUserId = null, string? targetUserName = null, IReadOnlyList<string>? permissions = null, string? detail = null, Guid? editionId = null, string? editionCode = null, string? targetTenantId = null)
    {
        if (call is not { } c)
        {
            return;
        }

        Side(c.Side).PermissionChanges.Add(Stamp(new SysPermissionChangeLog
        {
            ChangeType = type,
            RoleId = roleId,
            RoleName = roleName,
            TargetUserId = targetUserId,
            TargetUserName = targetUserName,
            EditionId = editionId,
            EditionCode = editionCode,
            TargetTenantId = targetTenantId,
            PermissionCodes = permissions is { Count: > 0 } ? string.Join(',', permissions) : null,
            Detail = detail,
        }, c, c.Side));
    }

    /// <summary>
    /// 条件命中
    /// </summary>
    /// <remarks>
    /// 与写入器一样把同一分钟、同一地址与路径的同类命中合并，合并的只加次数
    /// </remarks>
    /// <param name="call">命中的调用</param>
    /// <param name="source">来源</param>
    /// <param name="policyCode">策略编码；权限条件为权限码</param>
    /// <param name="policyName">策略名称</param>
    /// <param name="action">动作</param>
    /// <param name="phase">时机</param>
    /// <param name="blocked">是否拦下</param>
    /// <param name="permissions">调用要求的权限码</param>
    /// <param name="side">记在的一侧；为空即调用所在的一侧</param>
    public void Hit(DemoAuditCall? call, ConditionHitSource source, string policyCode, string? policyName, ConditionHitAction action, ConditionHitPhase phase, bool blocked, IReadOnlyList<string>? permissions = null, string? side = null)
    {
        if (call is not { } c)
        {
            return;
        }

        var target = side ?? c.Side;
        var key = new HitKey(target, source, policyCode, action, phase, blocked, c.Ip, c.Method, c.Path, c.Actor?.Id, c.At.Ticks / TimeSpan.TicksPerMinute);
        if (_hits.TryGetValue(key, out var merged))
        {
            merged.HitCount++;
            return;
        }

        _hits.Add(key, Stamp(new SysConditionHit
        {
            Source = source,
            PolicyCode = policyCode,
            PolicyName = policyName,
            Action = action,
            Phase = phase,
            IsBlocked = blocked,
            OperationId = c.OperationId,
            Method = c.Method,
            Path = c.Path,
            PermissionCodes = permissions is { Count: > 0 } ? string.Join(',', permissions) : null,
            HitCount = 1,
        }, c, target));
    }

    /// <summary>
    /// 出站调用
    /// </summary>
    /// <param name="side">发起的一侧</param>
    /// <param name="call">发起它的调用；为空是后台作业发起的，另起一个 trace-id</param>
    /// <param name="at">开始时间</param>
    /// <param name="client">具名客户端</param>
    /// <param name="method">方法</param>
    /// <param name="url">地址</param>
    /// <param name="statusCode">状态码；没拿到响应为空</param>
    /// <param name="durationMs">耗时</param>
    /// <param name="error">异常摘要</param>
    /// <param name="businessKey">业务键</param>
    /// <param name="requestBody">请求摘要</param>
    /// <param name="responseBody">响应摘要</param>
    public void Outbound(string side, DemoAuditCall? call, DateTime at, string client, string method, string url, int? statusCode, long durationMs, string? error = null, string? businessKey = null, string? requestBody = null, string? responseBody = null)
    {
        if (at < Floor || at > Now)
        {
            return;
        }

        var uri = new Uri(url);
        Side(side).OutboundCalls.Add(new SysOutboundCallLog
        {
            Id = _ids.NewId(),
            OccurredAt = DateTime.SpecifyKind(at, DateTimeKind.Utc),
            TraceId = call?.TraceId ?? NewTrace(),
            TenantId = side,
            UserId = call?.Actor?.Id,
            UserName = call?.Actor?.UserName,
            SessionId = call?.Actor?.SessionId,
            Client = client,
            Method = method,
            Host = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}",
            Url = uri.AbsoluteUri,
            StatusCode = statusCode,
            Succeeded = statusCode is >= 200 and < 300,
            DurationMs = durationMs,
            Error = error,
            BusinessKey = businessKey,
            RequestBody = requestBody,
            ResponseBody = responseBody,
        });
    }

    /// <summary>
    /// 开放接口的签名调用
    /// </summary>
    /// <remarks>
    /// 签名调用的调用方是匿名的，访问日志落在平台一侧；开放接口日志认出凭证后落在归属人的注册地，认不出（缺签名头、AppKey 不存在）落在平台一侧
    /// </remarks>
    /// <param name="client">调用方</param>
    /// <param name="at">时间</param>
    /// <param name="operationId">开放接口操作</param>
    /// <param name="error">失败</param>
    /// <param name="known">认出了凭证</param>
    /// <param name="signatureValid">验签通过</param>
    /// <param name="requestBody">请求摘要</param>
    /// <param name="responseBody">响应摘要</param>
    /// <param name="durationMs">耗时</param>
    /// <param name="clientId">日志的客户端 ID；为空取 AppKey</param>
    public DemoAuditCall? OpenApi(DemoAuditClient client, DateTime at, string operationId, Error? error, bool known, bool signatureValid, string? requestBody, string? responseBody, long? durationMs = null, string? clientId = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        var ms = durationMs ?? Between(12, 140);
        var call = Request(Platform, null, client.Ip, client.UserAgent, at, operationId, null, error, ms);
        if (call is not { } c)
        {
            return null;
        }

        var side = known ? client.Side : Platform;
        Side(side).OpenApiCalls.Add(new SysOpenApiLog
        {
            Id = _ids.NewId(),
            OccurredAt = c.At,
            TraceId = c.TraceId,
            TenantId = side,
            UserId = known ? client.OwnerId : null,
            UserName = known ? client.OwnerName : null,
            ClientIp = c.Ip,
            UserAgent = c.UserAgent,
            ClientId = clientId ?? client.AppKey,
            AppName = known ? client.AppName : null,
            OperationId = operationId,
            Method = c.Method,
            Path = c.Path,
            SignatureAlgorithm = known ? client.Algorithm : null,
            SignatureValid = signatureValid,
            StatusCode = c.StatusCode,
            Succeeded = error is null,
            ErrorCode = error?.Code,
            ErrorMessage = error is null ? null : Message(error),
            DurationMs = ms,
            RequestSize = requestBody is null ? 0 : Encoding.UTF8.GetByteCount(requestBody),
            ResponseSize = responseBody is null ? 0 : Encoding.UTF8.GetByteCount(responseBody),
            RequestBody = requestBody,
            ResponseBody = responseBody,
        });
        return call;
    }

    /// <summary>
    /// 调用里抛出的未处理异常
    /// </summary>
    /// <param name="call">以未处理异常结束的调用</param>
    /// <param name="exceptionType">异常类型全名</param>
    /// <param name="message">异常消息</param>
    /// <param name="source">异常来源（程序集名）</param>
    /// <param name="frames">堆栈帧，每行一个</param>
    public void Crash(DemoAuditCall? call, string exceptionType, string message, string source, params string[] frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (call is not { } c)
        {
            return;
        }

        var location = frames.Length == 0 ? null : frames[0][..(frames[0].IndexOf('(', StringComparison.Ordinal) is > 0 and var cut ? cut : frames[0].Length)];
        Side(c.Side).Exceptions.Add(Stamp(new SysExceptionLog
        {
            OperationId = c.OperationId,
            Protocol = "http",
            Method = c.Method,
            Path = c.Path,
            ExceptionType = exceptionType,
            Message = message,
            StackTrace = $"{exceptionType}: {message}" + string.Concat(frames.Select(static f => "\n   at " + f)),
            Source = source,
            Location = location,
            MachineName = Pick(_machines),
            EnvironmentName = _environmentName,
            AppVersion = AppInfo.Version,
        }, c, c.Side));
    }

    private DemoAuditCall? Request(string side, DemoAuditActor? actor, string ip, string userAgent, DateTime at, string operationId, string? id, Error? error, long? durationMs)
    {
        at = DateTime.SpecifyKind(at, DateTimeKind.Utc);
        if (at < Floor || at > Now || !_registry.Find(operationId).TryGetValue(out var operation))
        {
            return null;
        }

        var route = _http.RouteFor(operation);
        if (route.Template.Contains("{id}", StringComparison.Ordinal) && id is null)
        {
            throw new InvalidOperationException($"The demo call to '{operationId}' needs an id for '{route.Template}'.");
        }

        var path = id is null ? route.Template : route.Template.Replace("{id}", id, StringComparison.Ordinal);
        var statusCode = error is null ? HttpRouteConvention.SuccessStatusCode(operation.Contract) : ProblemResponse.StatusCodeFor(error);
        var ms = durationMs ?? DurationOf(operation);
        var trace = NewTrace();
        var agent = AgentOf(userAgent);
        var message = error is null ? null : Message(error);
        var call = new DemoAuditCall(side, trace, at, operationId, route.Method, path, statusCode, ip, userAgent, actor);
        if (_logOptions.AccessLogEnabled && !_logOptions.AccessLogExclusions.Contains(operationId))
        {
            Side(side).Accesses.Add(new SysAccessLog
            {
                Id = _ids.NewId(),
                OccurredAt = at,
                TraceId = trace,
                TenantId = side,
                UserId = actor?.Id,
                UserName = actor?.UserName,
                SessionId = actor?.SessionId,
                ClientIp = ip,
                UserAgent = userAgent,
                OperationId = operationId,
                Protocol = "http",
                Method = route.Method,
                Path = path,
                Result = ResultOf(error),
                StatusCode = statusCode,
                ErrorCode = error?.Code,
                ErrorMessage = message,
                DurationMs = ms,
                Browser = agent.Browser,
                Os = agent.Os,
                Device = agent.Device,
            });
        }

        // 自动封禁中的地址在策略之前就被拦下
        if (error?.Code != "ACCESS_UNAVAILABLE_001")
        {
            Policies(call, operation);
        }

        if (actor is not null && _audited.IsAudited(operation))
        {
            Side(side).Operations.Add(new AuditRecord
            {
                Id = _ids.NewId(),
                Sequence = _sequence = Math.Max(_sequence + 1, at.Ticks),
                Timestamp = new DateTimeOffset(at),
                Action = operationId,
                Succeeded = error is null,
                ErrorCode = error?.Code,
                ErrorMessageKey = error?.MessageKey,
                ErrorMessage = message,
                ErrorDetailsJson = error?.Details is { Count: > 0 } details ? JsonOf(details.Select(static p => (p.Key, p.Value))) : null,
                TraceId = trace,
                PrincipalId = actor.Id.ToString("D"),
                TenantId = string.Equals(side, Platform, StringComparison.Ordinal) ? null : side,
                DetailsJson = JsonOf([
                    ("durationMs", ms),
                    ("userName", actor.UserName),
                    ("sessionId", actor.SessionId?.ToString("D")),
                    ("clientIp", ip),
                    ("userAgent", userAgent),
                    ("browser", agent.Browser),
                    ("os", agent.Os),
                    ("device", agent.Device),
                    ("location", RegionOf(ip)?.Location is { Length: > 0 } location ? Clip(location, 128) : null),
                ]),
            });
        }

        return call;
    }

    // 平台一侧的策略对每个外部请求判定；租户的策略只对登录后的本租户调用判定
    private void Policies(DemoAuditCall call, OperationDescriptor operation)
    {
        var permissions = operation.Contract.Permission is { } permission ? new[] { permission } : [];
        foreach (var policy in _policies)
        {
            var applies = string.Equals(policy.Side, Platform, StringComparison.Ordinal)
                ? policy.Kind != DemoAuditPolicyKind.Scripts || !OperationId.ResourceOf(call.OperationId).Equals("open", StringComparison.Ordinal)
                : call.Actor is not null && string.Equals(policy.Side, call.Side, StringComparison.Ordinal);
            if (applies && Matches(policy, call))
            {
                Hit(call, ConditionHitSource.AccessPolicy, policy.Code, policy.Name, ConditionHitAction.LogOnly, policy.Phase, false, permissions, policy.Side);
            }
        }
    }

    // 登录时按要登录的租户的策略判定，时机记为登录时
    private void LoginPolicies(DemoAuditCall call, string tenantId)
    {
        foreach (var policy in _policies.Where(p => string.Equals(p.Side, tenantId, StringComparison.Ordinal) && !string.Equals(tenantId, Platform, StringComparison.Ordinal)))
        {
            if (Matches(policy, call))
            {
                Hit(call, ConditionHitSource.AccessPolicy, policy.Code, policy.Name, ConditionHitAction.LogOnly, ConditionHitPhase.Login, false, null, tenantId);
            }
        }
    }

    private bool Matches(DemoAuditPolicy policy, DemoAuditCall call) => policy.Kind switch
    {
        DemoAuditPolicyKind.OffHours => IsOffHours(call.At),
        DemoAuditPolicyKind.Overseas => RegionOf(call.Ip)?.Country is { Length: > 0 } country && !string.Equals(country, "中国", StringComparison.Ordinal),
        DemoAuditPolicyKind.Scripts => call.UserAgent.Length == 0 || _scripts.Any(s => call.UserAgent.Contains(s, StringComparison.OrdinalIgnoreCase)),
        _ => false,
    };

    private TRecord Stamp<TRecord>(TRecord record, DemoAuditCall call, string side)
        where TRecord : AuditLogRecord
    {
        record.Id = _ids.NewId();
        record.OccurredAt = call.At;
        record.TraceId = call.TraceId;
        record.TenantId = side;
        record.UserId = call.Actor?.Id;
        record.UserName = call.Actor?.UserName;
        record.SessionId = call.Actor?.SessionId;
        record.ClientIp = call.Ip;
        record.UserAgent = call.UserAgent;
        return record;
    }

    private string NewTrace()
    {
        Span<byte> random = stackalloc byte[10];
        Random.NextBytes(random);
        return string.Create(CultureInfo.InvariantCulture, $"{TracePrefix}{_traces++:x8}{Convert.ToHexStringLower(random)}");
    }

    private long DurationOf(OperationDescriptor operation)
    {
        var slow = Chance(0.04);
        return operation.Contract.IsReadOnly
            ? slow ? Between(800, 2600) : Between(6, 140)
            : slow ? Between(900, 3200) : Between(24, 380);
    }

    private string Message(Error error) => Clip(_localizer.Localize(error, Locale), 1024);

    private UserAgentInfo AgentOf(string userAgent)
    {
        if (!_agents.TryGetValue(userAgent, out var agent))
        {
            agent = UserAgentInfo.Parse(userAgent);
            _agents.Add(userAgent, agent);
        }

        return agent;
    }

    private IpRegion? RegionOf(string ip)
    {
        if (!_ipRegions.TryGetValue(ip, out var region))
        {
            region = _regions is not null && IPAddress.TryParse(ip, out var address) && _regions.Resolve(address).TryGetValue(out var found) ? found : null;
            _ipRegions.Add(ip, region);
        }

        return region;
    }

    private static AccessResult ResultOf(Error? error)
    {
        if (error is null)
        {
            return AccessResult.Success;
        }

        return error.Kind switch
        {
            "DENIED" when error.Code is SecurityErrors.NotAuthenticated or SecurityErrors.InvalidCredential => AccessResult.Unauthorized,
            "DENIED" => AccessResult.Forbidden,
            "NOTFOUND" => AccessResult.NotFound,
            "VALIDATION" or "CONFLICT" or "TIMEOUT" or "CANCELLED" => AccessResult.Failed,
            _ => AccessResult.ServerError,
        };
    }

    /// <summary>
    /// 手写的 JSON 对象，空值不写
    /// </summary>
    internal static string JsonOf(IEnumerable<(string Name, object? Value)> values)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            foreach (var (name, value) in values)
            {
                if (value is not null)
                {
                    writer.WritePropertyName(name);
                    DemoRow.WriteValue(writer, value);
                }
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];

    private readonly record struct HitKey(string Side, ConditionHitSource Source, string Code, ConditionHitAction Action, ConditionHitPhase Phase, bool Blocked, string Ip, string Method, string Path, Guid? UserId, long Minute);
}

/// <summary>
/// 演示环境里生效中的只记录策略
/// </summary>
/// <param name="Side">策略所在的一侧</param>
/// <param name="Code">策略编码</param>
/// <param name="Name">策略名称</param>
/// <param name="Kind">判定的条件</param>
/// <param name="Phase">求值时机</param>
internal sealed record DemoAuditPolicy(string Side, string Code, string Name, DemoAuditPolicyKind Kind, ConditionHitPhase Phase);

/// <summary>
/// 演示策略判定的条件
/// </summary>
internal enum DemoAuditPolicyKind
{
    /// <summary>
    /// 非工作时间
    /// </summary>
    OffHours,

    /// <summary>
    /// 境外地址
    /// </summary>
    Overseas,

    /// <summary>
    /// 脚本客户端
    /// </summary>
    Scripts,
}

/// <summary>
/// 一次演示调用
/// </summary>
/// <param name="Side">落在的一侧</param>
/// <param name="TraceId">trace-id</param>
/// <param name="At">发生时间（UTC）</param>
/// <param name="OperationId">操作 ID</param>
/// <param name="Method">HTTP 方法</param>
/// <param name="Path">请求路径</param>
/// <param name="StatusCode">状态码</param>
/// <param name="Ip">客户端地址</param>
/// <param name="UserAgent">客户端</param>
/// <param name="Actor">调用方；匿名为空</param>
internal readonly record struct DemoAuditCall(string Side, string TraceId, DateTime At, string OperationId, string Method, string Path, int StatusCode, string Ip, string UserAgent, DemoAuditActor? Actor);

/// <summary>
/// 演示日志的一侧
/// </summary>
/// <param name="tenantId">租户；平台一侧为 <see cref="TenantIds.Platform"/></param>
internal sealed class DemoAuditSide(string tenantId)
{
    /// <summary>
    /// 租户
    /// </summary>
    public string TenantId { get; } = tenantId;

    /// <summary>
    /// 访问日志
    /// </summary>
    public List<SysAccessLog> Accesses { get; } = [];

    /// <summary>
    /// 异常日志
    /// </summary>
    public List<SysExceptionLog> Exceptions { get; } = [];

    /// <summary>
    /// 登录日志
    /// </summary>
    public List<SysLoginLog> Logins { get; } = [];

    /// <summary>
    /// 数据变更日志
    /// </summary>
    public List<SysDiffLog> Diffs { get; } = [];

    /// <summary>
    /// 权限变更日志
    /// </summary>
    public List<SysPermissionChangeLog> PermissionChanges { get; } = [];

    /// <summary>
    /// 条件命中
    /// </summary>
    public List<SysConditionHit> ConditionHits { get; } = [];

    /// <summary>
    /// 开放接口日志
    /// </summary>
    public List<SysOpenApiLog> OpenApiCalls { get; } = [];

    /// <summary>
    /// 出站调用日志
    /// </summary>
    public List<SysOutboundCallLog> OutboundCalls { get; } = [];

    /// <summary>
    /// 操作日志
    /// </summary>
    public List<AuditRecord> Operations { get; } = [];

    /// <summary>
    /// 合计条数
    /// </summary>
    public int Count => Accesses.Count + Exceptions.Count + Logins.Count + Diffs.Count + PermissionChanges.Count + ConditionHits.Count + OpenApiCalls.Count + OutboundCalls.Count + Operations.Count;
}

/// <summary>
/// 演示日志里的一个人
/// </summary>
/// <param name="id">用户 ID</param>
/// <param name="userName">登录名</param>
/// <param name="home">注册地</param>
/// <param name="ip">常用地址</param>
/// <param name="userAgent">常用客户端</param>
internal sealed class DemoAuditActor(Guid id, string userName, string home, string ip, string userAgent)
{
    /// <summary>
    /// 用户 ID
    /// </summary>
    public Guid Id { get; } = id;

    /// <summary>
    /// 登录名
    /// </summary>
    public string UserName { get; } = userName;

    /// <summary>
    /// 注册地
    /// </summary>
    public string Home { get; } = home;

    /// <summary>
    /// 当前所在的一侧（切换租户后是目标租户）
    /// </summary>
    public string Side { get; set; } = home;

    /// <summary>
    /// 当前地址
    /// </summary>
    public string Ip { get; set; } = ip;

    /// <summary>
    /// 当前客户端
    /// </summary>
    public string UserAgent { get; set; } = userAgent;

    /// <summary>
    /// 当前会话
    /// </summary>
    public Guid? SessionId { get; set; }
}

/// <summary>
/// 开放接口的调用方
/// </summary>
/// <param name="AppKey">AppKey（日志的客户端 ID）</param>
/// <param name="AppName">凭证名称</param>
/// <param name="Side">凭证归属人的注册地</param>
/// <param name="OwnerId">凭证归属人</param>
/// <param name="OwnerName">凭证归属人的登录名</param>
/// <param name="Algorithm">签名算法</param>
/// <param name="Ip">调用方出口地址</param>
/// <param name="UserAgent">调用方客户端</param>
internal sealed record DemoAuditClient(string AppKey, string AppName, string Side, Guid? OwnerId, string? OwnerName, string Algorithm, string Ip, string UserAgent);

/// <summary>
/// 数据变更的一行（列名到值）
/// </summary>
internal sealed class DemoRow
{
    private readonly List<(string Column, object? Value)> _columns = [];

    /// <summary>
    /// 按列创建
    /// </summary>
    public DemoRow(params (string Column, object? Value)[] columns) => _columns.AddRange(columns);

    /// <summary>
    /// 复制一行并改写几列
    /// </summary>
    public DemoRow With(params (string Column, object? Value)[] changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var copy = new DemoRow([.. _columns]);
        foreach (var (column, value) in changes)
        {
            var index = copy._columns.FindIndex(c => string.Equals(c.Column, column, StringComparison.Ordinal));
            if (index >= 0)
            {
                copy._columns[index] = (column, value);
            }
            else
            {
                copy._columns.Add((column, value));
            }
        }

        return copy;
    }

    /// <summary>
    /// 与另一行相比改过的列
    /// </summary>
    public IEnumerable<string> ChangedFrom(DemoRow before)
    {
        ArgumentNullException.ThrowIfNull(before);
        var previous = before._columns.ToDictionary(static c => c.Column, static c => Text(c.Value), StringComparer.Ordinal);
        return _columns.Where(c => !previous.TryGetValue(c.Column, out var value) || !string.Equals(value, Text(c.Value), StringComparison.Ordinal)).Select(static c => c.Column);
    }

    /// <summary>
    /// 写成 JSON 对象（空值写 null）
    /// </summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            foreach (var (column, value) in _columns)
            {
                writer.WritePropertyName(column);
                WriteValue(writer, value);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// 按值的类型写一个 JSON 值
    /// </summary>
    internal static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case bool flag:
                writer.WriteBooleanValue(flag);
                break;
            case int or long or short or byte or Enum:
                writer.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                break;
            default:
                writer.WriteStringValue(Text(value));
                break;
        }
    }

    private static string Text(object? value) => value switch
    {
        null => string.Empty,
        Guid id => id.ToString("D"),
        DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset at => at.ToString("O", CultureInfo.InvariantCulture),
        Enum item => Convert.ToInt64(item, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}
