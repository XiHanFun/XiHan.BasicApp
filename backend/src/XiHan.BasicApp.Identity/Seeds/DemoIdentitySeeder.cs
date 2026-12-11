// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Security.Cryptography;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Operations.Auth;
using XiHan.BasicApp.Runtime.Clients;
using XiHan.BasicApp.Runtime.Security;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Seeds;

/// <summary>
/// 演示身份种子：账号安全、会话与设备、开放接口凭证、外部主体
/// </summary>
/// <remarks>
/// 号段 900 + 15（排在演示租户之后、演示组织之前），<c>BasicApp:Seed:EnableDemoData</c> 打开才写，人都取 <see cref="DemoRoster"/> 与演示租户种子写下的账号
/// 账号安全：几人开了双因素（认证器，部分带恢复码与邮箱）、一人临时锁定、几人有未到阈值的失败计数、几人设了多端登录限制；常用演示账号（各租户管理员、平台演示人员、<c>manager</c> 等）一概不动，访客照常用密码登录
/// 会话与设备覆盖平台与各正常租户、多种浏览器与系统、锁屏、模仿登录与运维支持，以及已吊销、已过期的历史会话；刷新令牌只存随机值的散列，登不进去。用户的最近登录随最新一次会话改写
/// 开放接口凭证覆盖启用、停用、限流覆盖与从未调用；外部主体覆盖三种示例类别与启停，各带外部账号（第一个是主账号），另有几条第三方账号绑定
/// 运营数据只首写：会话、设备、安全设置与最近登录按「这个人还没有任何会话」才写，凭证与接口设置按「这个人还没有任何凭证」，主体按编码、外部账号按注册地与登录名、绑定按用户与提供方（都含已删除的）
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="securities">账号安全仓储</param>
/// <param name="sessions">会话仓储</param>
/// <param name="devices">设备仓储</param>
/// <param name="credentials">开放接口凭证仓储</param>
/// <param name="parties">外部主体仓储</param>
/// <param name="externalLogins">第三方账号绑定仓储</param>
/// <param name="accounts">账号域服务（外部账号的初始密码）</param>
/// <param name="secrets">密文保护（认证器密钥与凭证密钥）</param>
/// <param name="identity">身份配置（锁定阈值与会话时长）</param>
/// <param name="unitOfWork">工作单元（回填时间）</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoIdentitySeeder(
    IRepository<SysUser, Guid> users,
    IRepository<SysUserSecurity, Guid> securities,
    IRepository<SysUserSession, Guid> sessions,
    IRepository<SysUserDevice, Guid> devices,
    IRepository<SysUserApiCredential, Guid> credentials,
    IRepository<SysExternalParty, Guid> parties,
    IRepository<SysUserExternalLogin, Guid> externalLogins,
    UserAccountService accounts,
    ISecretProtector secrets,
    IdentityOptions identity,
    SqlSugarUnitOfWork unitOfWork,
    SeedOptions options,
    TimeProvider clock,
    IIdGenerator<Guid> ids) : ISeeder
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    // 访客常用的演示账号：不开双因素、不锁、不限多端，也不登记设备（真实登录记成首台设备，不触发新设备提醒）
    private static readonly HashSet<string> _guestAccounts = new(StringComparer.Ordinal)
    {
        SeedOptions.SuperAdminUserName, DemoRoster.AdminUserName, "platform.ops", "platform.support", "platform.audit", "manager", "lead", "hr",
    };

    // 登录过的客户端：办公网地址查不到属地，公网地址带属地；最后一个是出差时的境外访问
    private static readonly DemoClient[] _clients =
    [
        new("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36", "10.20.1.15", null),
        new("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0", "10.20.3.42", null),
        new("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Safari/605.1.15", "116.228.10.66", "中国 上海 电信"),
        new("Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1", "183.62.14.200", "中国 广东 深圳 移动"),
        new("Mozilla/5.0 (Linux; Android 15; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36", "58.248.31.20", "中国 广东 广州 联通"),
        new("Mozilla/5.0 (X11; Ubuntu; Linux x86_64; rv:133.0) Gecko/20100101 Firefox/133.0", "10.20.8.21", null),
        new("Mozilla/5.0 (iPad; CPU OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1", "115.236.20.88", "中国 浙江 杭州 电信"),
        new("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36", "123.125.71.40", "中国 北京 联通"),
        new("Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:133.0) Gecko/20100101 Firefox/133.0", "182.150.27.6", "中国 四川 成都 电信"),
        new("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 OPR/115.0.0.0", "180.110.4.73", "中国 江苏 南京 电信"),
        new("Mozilla/5.0 (Linux; Android 14; HUAWEI Mate 60) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36", "58.33.104.12", "中国 上海 联通"),
        new("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36", "198.51.100.23", "日本 东京"),
    ];

    // 时间以小时计、从此刻往前推；第一条是这个人最近的一次登录
    private static readonly SessionPlan[] _sessions =
    [
        new(TenantIds.Platform, "platform.ops", 0, 3, 0.2),
        new(TenantIds.Platform, "platform.ops", 5, 27, 5),
        new(TenantIds.Platform, "platform.ops", 0, 2, 0.4, Side: DemoRoster.TenantId),
        new(TenantIds.Platform, "platform.support", 2, 26, 1),
        new(TenantIds.Platform, "platform.support", 2, 8, 0.5, Side: "sample-tech"),
        new(TenantIds.Platform, "platform.audit", 7, 74, 50),
        new(TenantIds.Platform, "platform.dev", 8, 1440, 1439, SessionEnd.Revoked, "disabled"),
        new(TenantIds.Platform, "agent.huangwei", 9, 30, 6),
        new(DemoRoster.TenantId, "zhangwei", 0, 2.5, 0.1),
        new(DemoRoster.TenantId, "zhangwei", 3, 26, 3),
        new(DemoRoster.TenantId, "zhangwei", 0, 230, 226, SessionEnd.Revoked, "logout"),
        new(DemoRoster.TenantId, "wangfang", 1, 28, 1.5),
        new(DemoRoster.TenantId, "wangfang", 4, 120, 30),
        new(DemoRoster.TenantId, "wangfang", 1, 400, 380, SessionEnd.Expired),
        new(DemoRoster.TenantId, "lina", 2, 75, 2, SessionEnd.Locked),
        new(DemoRoster.TenantId, "lina", 6, 150, 148, SessionEnd.Revoked, "self-revoked"),
        new(DemoRoster.TenantId, "zhaolei", 0, 50, 4),
        new(DemoRoster.TenantId, "liuyang", 7, 5, 0.3),
        new(DemoRoster.TenantId, "liuyang", 7, 500, 470, SessionEnd.Revoked, "password-changed"),
        new(DemoRoster.TenantId, "sunhao", 5, 1, 0.05),
        new(DemoRoster.TenantId, "sunhao", 3, 30, 6),
        new(DemoRoster.TenantId, "sunhao", 0, 60, 1.1, SessionEnd.Revoked, "login-policy"),
        new(DemoRoster.TenantId, "zhoujie", 0, 150, 145, SessionEnd.Revoked, "locked"),
        new(DemoRoster.TenantId, "wuting", 0, 27, 2),
        new(DemoRoster.TenantId, "wuting", 0, 300, 290, SessionEnd.Expired),
        new(DemoRoster.TenantId, "chenjing", 8, 6, 0.5),
        new(DemoRoster.TenantId, "xuming", 0, 98, 85),
        new(DemoRoster.TenantId, "huangli", 7, 4, 0.2),
        new(DemoRoster.TenantId, "huangli", 3, 20, 1),
        new(DemoRoster.TenantId, "zhengkai", 1, 52, 8),
        new(DemoRoster.TenantId, "maxiaoyu", 9, 30, 5),
        new(DemoRoster.TenantId, "maxiaoyu", 11, 36, 35.5, SessionEnd.Revoked, "not-me"),
        new(DemoRoster.TenantId, "hejun", 4, 25, 2.5),
        new(DemoRoster.TenantId, "luoqian", 1, 122, 100),
        new(DemoRoster.TenantId, "luoqian", 0, 1.5, 0.3, Impersonator: "platform.ops"),
        new(DemoRoster.TenantId, "guoqiang", 4, 49, 10),
        new(DemoRoster.TenantId, "linxue", 1, 960, 959, SessionEnd.Revoked, "disabled"),
        new(DemoRoster.TenantId, "songtao", 0, 3, 0.1),
        new(DemoRoster.TenantId, "songtao", 3, 9, 0.6),
        new(DemoRoster.TenantId, "songtao", 6, 70, 12),
        new(DemoRoster.TenantId, "tangmin", 2, 2, 0.4),
        new(DemoRoster.TenantId, "tangmin", 4, 46, 20),
        new(DemoRoster.TenantId, "hanbing", 3, 26, 4),
        new(DemoRoster.TenantId, "yangqing", 2, 1.5, 0.1),
        new(DemoRoster.TenantId, "caixin", 1, 74, 60),
        new(DemoRoster.TenantId, "denghui", 0, 4, 0.3),
        new(DemoRoster.TenantId, "denghui", 2, 620, 600.1, SessionEnd.Revoked, "two-factor-enabled"),
        new(DemoRoster.TenantId, "xiaoyan", 1, 28, 3),
        new(DemoRoster.TenantId, "pengfei", 1, 170, 168.5, SessionEnd.Expired),
        new(DemoRoster.TenantId, "jiangbo", 5, 2, 0.05),
        new(DemoRoster.TenantId, "jiangbo", 2, 30, 2.1, SessionEnd.Revoked, "login-policy"),
        new(DemoRoster.TenantId, "yuhang", 5, 6, 0.2),
        new(DemoRoster.TenantId, "yuhang", 4, 15, 2),
        new(DemoRoster.TenantId, "huaxin.zhangtao", 8, 5, 1),
        new(DemoRoster.TenantId, "huaxin.liumei", 10, 200, 190, SessionEnd.Expired),
        new("sample-tech", "zhoumin", 0, 3, 0.2),
        new("sample-tech", "qianlei", 2, 30, 2),
        new("sample-tech", "sunli", 3, 8, 1),
        new("sample-tech", "sunli", 0, 50, 20),
        new("sample-tech", "wuqiang", 1, 100, 99, SessionEnd.Revoked, "logout"),
        new("sample-tech", "zhenglin", 4, 400, 390, SessionEnd.Expired),
        new("startup", "lixiao", 7, 6, 0.5),
        new("startup", "wangpeng", 3, 75, 30),
        new("trial", "chenhao", 0, 10, 1),
        new("edu", "liuqing", 1, 320, 310, SessionEnd.Expired),
        new("retail", "huangbin", 0, 500, 300, SessionEnd.Expired),
    ];

    // 受信任的设备：开了双因素的人在常用设备上勾了「记住这台设备」，其中一台的信任已到期
    private static readonly (string UserName, int Client, int TrustedDaysAgo, int TrustedForDays)[] _trusted =
    [
        ("denghui", 0, 20, 30),
        ("yangqing", 2, 3, 30),
        ("jiangbo", 5, 12, 30),
        ("chenjing", 8, 40, 30),
    ];

    private static readonly (string UserName, TwoFactorMethods Methods, int EnabledDaysAgo, bool RecoveryCodes)[] _twoFactor =
    [
        ("denghui", TwoFactorMethods.Totp, 25, true),
        ("yangqing", TwoFactorMethods.Totp, 90, false),
        ("jiangbo", TwoFactorMethods.Totp | TwoFactorMethods.Email, 160, true),
        ("xiaoyan", TwoFactorMethods.Totp, 12, true),
        ("chenjing", TwoFactorMethods.Totp, 200, false),
    ];

    // 失败计数：未到阈值的几次输错，阈值见 IdentityOptions.MaxFailedAccessAttempts（-1 即到阈值）
    private static readonly (string UserName, int Failures, double HoursAgo)[] _failures =
    [
        ("wuting", 2, 0.8),
        ("luoqian", 1, 26),
        ("hanbing", 3, 3),
        ("xuming", -1, 0.05),
        ("zhoujie", -1, 144),
    ];

    private static readonly (string UserName, bool DenyMultiLogin, int MaxLoginDevices)[] _loginPolicies =
    [
        ("jiangbo", true, 0),
        ("sunhao", false, 2),
        ("songtao", false, 3),
    ];

    private static readonly CredentialPlan[] _credentials =
    [
        new(DemoRoster.TenantId, "wuting", "订单同步服务", true, 0.2, 60, (1200, 60)),
        new(DemoRoster.TenantId, "wuting", "测试环境联调", false, 480, 90, null),
        new(DemoRoster.TenantId, "sunhao", "CI 部署流水线", true, 20, 120, (300, 60)),
        new(DemoRoster.TenantId, "sunhao", "BI 报表同步", true, 10, 300, null, DemoRoster.BiAppKey),
        new(DemoRoster.TenantId, "yuhang", "监控告警推送", true, 2, 45, null),
        new(DemoRoster.TenantId, "yuhang", "备份巡检脚本", true, null, 3, null),
        new(DemoRoster.TenantId, "xiaoyan", "ERP 集成", true, 70, 25, null, DemoRoster.ErpAppKey),
        new(DemoRoster.TenantId, "tangmin", "客户门户", true, 5, 14, (60, 60), DemoRoster.PortalAppKey),
        new(DemoRoster.TenantId, "jiangbo", "旧版 OA 对接", true, null, 400, null, DemoRoster.LegacyAppKey),
        new(DemoRoster.TenantId, "linxue", "市场活动表单回传", false, 980, 200, null),
        new(TenantIds.Platform, "platform.ops", "租户巡检脚本", true, 1, 30, null),
        new(TenantIds.Platform, "platform.dev", "外包对接（已停用）", false, 1450, 100, null),
        new("sample-tech", "qianlei", "ERP 对接", true, 3, 40, (600, 60)),
    ];

    // 开放接口的签名算法与 IP 白名单（按人设，随这个人的凭证一起首写）
    private static readonly (string TenantId, string UserName, string Algorithm, string[] AllowList)[] _apiSettings =
    [
        (DemoRoster.TenantId, "wuting", ApiSignatureAlgorithms.HmacSha512, ["10.20.0.0/16", "116.228.10.66"]),
        (DemoRoster.TenantId, "yuhang", ApiSignatureAlgorithms.HmacSha256, ["10.20.8.0/24"]),
        ("sample-tech", "qianlei", ApiSignatureAlgorithms.HmacSha256, ["203.0.113.40"]),
    ];

    private static readonly PartyPlan[] _parties =
    [
        new(DemoRoster.TenantId, "huaxin", "华信物流有限公司", "supplier", true, 120, "干线运输与仓储外包，对接人可查看发货单。",
        [
            new("huaxin.zhangtao", "张涛（华信物流）", "zhangtao@huaxin.example.com", UserGender.Male, UserStatus.Active, 5, "华信物流的业务对接人"),
            new("huaxin.liumei", "刘梅（华信物流）", "liumei@huaxin.example.com", UserGender.Female, UserStatus.Active, 150, null),
        ]),
        new(DemoRoster.TenantId, "jinding", "金鼎贸易有限公司", "customer", true, 95, "华东大区重点客户。",
        [
            new("jinding.wanghai", "王海（金鼎贸易）", "wanghai@jinding.example.com", UserGender.Male, UserStatus.Active, 50, null),
            new("jinding.chenxi", "陈曦（金鼎贸易）", "chenxi@jinding.example.com", UserGender.Female, UserStatus.Disabled, 900, "对方人员已离职，账号停用。"),
        ]),
        new(DemoRoster.TenantId, "lantu", "蓝图设计工作室", "partner", true, 40, "品牌视觉外包合作方。",
        [
            new("lantu.zhouyi", "周毅（蓝图设计）", "zhouyi@lantu.example.com", UserGender.Male, UserStatus.Active, null, "账号已开通，尚未登录。"),
        ]),
        new(DemoRoster.TenantId, "beichen", "北辰咨询", "partner", true, 70, "管理咨询项目组。",
        [
            new("beichen.lijia", "李佳（北辰咨询）", "lijia@beichen.example.com", UserGender.Female, UserStatus.Locked, 300, "连续输错密码，已锁定。"),
        ]),
        new(DemoRoster.TenantId, "kaiyuan", "开元建材", "supplier", false, 400, "合作已终止，主体停用。",
        [
            new("kaiyuan.sunpeng", "孙鹏（开元建材）", "sunpeng@kaiyuan.example.com", UserGender.Male, UserStatus.Disabled, 2000, null),
        ]),
        new(DemoRoster.TenantId, "yunfan", "云帆科技", "customer", true, 6, "新签客户，待开通外部账号。", []),
        new(TenantIds.Platform, "channel-south", "华南渠道代理商", "partner", true, 150, "负责华南区域的租户签约与续费。",
        [
            new("agent.huangwei", "黄伟（华南渠道）", "huangwei@channel-south.example.com", UserGender.Male, UserStatus.Active, 30, null),
        ]),
        new(TenantIds.Platform, "legacy-isv", "旧版集成服务商", "supplier", false, 700, "集成合同到期，不再续约。", []),
        new("sample-tech", "tianhe", "天河软件", "customer", true, 20, null, []),
    ];

    private static readonly (string TenantId, string UserName, string Provider, string ProviderKey, string DisplayName, double? LastLoginHours, int BoundDaysAgo)[] _externalLogins =
    [
        (DemoRoster.TenantId, "lead", "github", "48213907", "lmx-dev", 30, 200),
        (DemoRoster.TenantId, "manager", "microsoft", "8f0c1d2e-5a6b-4c7d-9e8f-0a1b2c3d4e5f", "王建国", null, 60),
        (DemoRoster.TenantId, "zhangwei", "github", "50331846", "zhangwei-fe", 26, 400),
        (DemoRoster.TenantId, "zhangwei", "gitee", "7712345", "张伟", null, 380),
        (DemoRoster.TenantId, "huangli", "microsoft", "3c9e7a51-2b84-4f60-a1d3-6e5f7b8c9d0a", "黄丽", 4, 150),
        (DemoRoster.TenantId, "liuyang", "gitlab", "1093", "liuyang", 120, 300),
        (TenantIds.Platform, "platform.ops", "gitlab", "2047", "platform-ops", 27, 500),
    ];

    /// <summary>
    /// 一侧的演示外部账号
    /// </summary>
    /// <param name="tenantId">外部主体所在的一侧</param>
    /// <returns>账号名与账号状态</returns>
    public static IEnumerable<(string UserName, UserStatus Status)> ExternalAccountsOf(string tenantId)
        => _parties.Where(p => p.TenantId == tenantId).SelectMany(static p => p.Accounts).Select(static a => (a.UserName, a.Status));

    /// <inheritdoc />
    public string Name => "identity.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 15;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var now = clock.GetUtcNow();
        var cancellationToken = context.CancellationToken;
        var partiesWritten = await EnsurePartiesAsync(now, cancellationToken).ConfigureAwait(false);
        if (partiesWritten.IsFailure)
        {
            return partiesWritten;
        }

        string[] tenants = [TenantIds.Platform, DemoRoster.TenantId, .. DemoRoster.OtherTenants.Select(static t => t.TenantId)];
        var people = (await users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => tenants.Contains(u.HomeTenantId))), cancellationToken).ConfigureAwait(false))
            .ToDictionary(static u => Key(u.HomeTenantId, u.UserName), StringComparer.Ordinal);
        var userIds = people.Values.Select(static u => u.Id).ToList();
        var securityOf = (await securities.ListAsync(EntityQuery.All<SysUserSecurity>().Where(new Specification<SysUserSecurity>(s => userIds.Contains(s.UserId))), cancellationToken).ConfigureAwait(false))
            .ToDictionary(static s => s.UserId);

        // 有过会话的人（真实登录过或种子写过）不再动：会话、设备、安全设置与最近登录都按它首写
        var used = (await unitOfWork.ConnectionFor(typeof(SysUserSession)).Queryable<SysUserSession>()
                .Where(s => userIds.Contains(s.UserId))
                .Select(s => s.UserId)
                .Distinct()
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToHashSet();
        var changed = new HashSet<SysUserSecurity>();
        SysUser? Fresh(string tenantId, string userName)
            => people.TryGetValue(Key(tenantId, userName), out var user) && !used.Contains(user.Id) && securityOf.ContainsKey(user.Id) ? user : null;

        SysUser? Tunable(string tenantId, string userName)
            => _guestAccounts.Contains(userName) ? null : Fresh(tenantId, userName);

        TuneSecurity(Tunable, securityOf, changed, now);
        var credentialsWritten = await EnsureCredentialsAsync(people, securityOf, changed, now, cancellationToken).ConfigureAwait(false);
        if (credentialsWritten.IsFailure)
        {
            return credentialsWritten;
        }

        var sessionsWritten = await WriteSessionsAsync(people, Fresh, securityOf, now, cancellationToken).ConfigureAwait(false);
        if (sessionsWritten.IsFailure)
        {
            return sessionsWritten;
        }

        if (changed.Count > 0)
        {
            foreach (var outcome in await securities.UpdateRangeAsync([.. changed], cancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome;
                }
            }
        }

        return await EnsureExternalLoginsAsync(people, now, cancellationToken).ConfigureAwait(false);
    }

    private static string Key(string tenantId, string userName) => $"{tenantId}/{userName}";

    private static DateTimeOffset HoursAgo(DateTimeOffset now, double hours) => now.AddMinutes(-Math.Round(hours * 60));

    private void TuneSecurity(Func<string, string, SysUser?> fresh, Dictionary<Guid, SysUserSecurity> securityOf, HashSet<SysUserSecurity> changed, DateTimeOffset now)
    {
        foreach (var (userName, methods, enabledDaysAgo, recovery) in _twoFactor)
        {
            if (fresh(DemoRoster.TenantId, userName) is not { } user)
            {
                continue;
            }

            var security = securityOf[user.Id];
            var enabledAt = now.AddDays(-enabledDaysAgo);
            security.TwoFactorEnabled = true;
            security.TwoFactorMethods = methods;
            security.TwoFactorSecret = secrets.Protect(VerifyTwoFactor.SecretPurpose, Totp.GenerateSecret());
            security.TwoFactorLastStep = Totp.StepOf(enabledAt);
            security.SecurityStamp = UserAccountService.NewStamp();
            if (recovery)
            {
                RecoveryCodes.Regenerate(security, enabledAt);
            }

            changed.Add(security);
        }

        foreach (var (userName, failures, hoursAgo) in _failures)
        {
            if (fresh(DemoRoster.TenantId, userName) is not { } user)
            {
                continue;
            }

            var security = securityOf[user.Id];
            var failedAt = HoursAgo(now, hoursAgo);
            security.FailedAccessCount = failures < 0 ? identity.MaxFailedAccessAttempts : failures;
            security.LastFailedLoginAt = failedAt;
            security.LockoutEndAt = failures < 0 ? failedAt.Add(identity.LockoutDuration) : null;
            changed.Add(security);
        }

        foreach (var (userName, denyMultiLogin, maxLoginDevices) in _loginPolicies)
        {
            if (fresh(DemoRoster.TenantId, userName) is not { } user)
            {
                continue;
            }

            var security = securityOf[user.Id];
            security.DenyMultiLogin = denyMultiLogin;
            security.MaxLoginDevices = maxLoginDevices;
            changed.Add(security);
        }
    }

    private async Task<Result> WriteSessionsAsync(Dictionary<string, SysUser> people, Func<string, string, SysUser?> fresh, Dictionary<Guid, SysUserSecurity> securityOf, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var rows = new List<SysUserSession>();
        var deviceRows = new Dictionary<(Guid UserId, int Client), SysUserDevice>();
        var latest = new Dictionary<Guid, SysUserSession>();
        var impersonated = new List<(SysUserSession Session, string Impersonator)>();
        foreach (var plan in _sessions)
        {
            if (fresh(plan.TenantId, plan.UserName) is not { } user)
            {
                continue;
            }

            var security = securityOf[user.Id];
            var client = _clients[plan.Client];
            var agent = UserAgentInfo.Parse(client.Agent);
            var issuedAt = HoursAgo(now, plan.IssuedHours);
            var seenAt = HoursAgo(now, plan.SeenHours);
            var family = RefreshTokens.Generate();
            var expiresAt = Min(seenAt.Add(identity.RefreshTokenLifetime), issuedAt.Add(identity.SessionMaxLifetime));
            var session = new SysUserSession
            {
                Id = ids.NewId(),
                UserId = user.Id,
                ActiveTenantId = plan.Side ?? (user.HomeTenantId == TenantIds.Platform ? null : user.HomeTenantId),
                RefreshFamily = family,
                RefreshTokenHash = RefreshTokens.Hash($"{family}.{RefreshTokens.Generate()}"),
                RefreshRotatedAt = seenAt,
                IssuedAt = issuedAt,
                LastSeenAt = seenAt,
                RefreshExpiresAt = plan.End == SessionEnd.Expired && expiresAt > now ? now.AddHours(-1) : expiresAt,
                ClientInfo = client.Agent,
                IpAddress = client.Ip,
                Browser = agent.Browser,
                Os = agent.Os,
                Device = agent.Device,
                Location = client.Location,
                AuthenticatedAt = plan.Impersonator is null ? issuedAt : null,
                SecurityStamp = plan.Reason is "two-factor-enabled" or "password-changed" ? UserAccountService.NewStamp() : security.SecurityStamp,
            };
            switch (plan.End)
            {
                case SessionEnd.Locked:
                    session.LockReason = SessionLockReasons.ScreenLock;
                    session.LockedAt = seenAt;
                    break;
                case SessionEnd.Revoked:
                    session.RevokedAt = seenAt.AddMinutes(3);
                    session.RevokeReason = plan.Reason;
                    break;
            }

            rows.Add(session);
            if (plan.Impersonator is { } impersonator)
            {
                impersonated.Add((session, impersonator));
                continue;
            }

            if (!latest.TryGetValue(user.Id, out var last) || last.IssuedAt < issuedAt)
            {
                latest[user.Id] = session;
            }

            if (_guestAccounts.Contains(user.UserName))
            {
                continue;
            }

            if (!deviceRows.TryGetValue((user.Id, plan.Client), out var device))
            {
                device = new SysUserDevice
                {
                    Id = ids.NewId(),
                    UserId = user.Id,
                    TokenHash = RefreshTokens.Hash(RefreshTokens.Generate()),
                    Browser = agent.Browser,
                    Os = agent.Os,
                    Device = agent.Device,
                    IpAddress = client.Ip,
                    Location = client.Location,
                    LastSeenAt = seenAt,
                };
                deviceRows[(user.Id, plan.Client)] = device;
            }
            else if (device.LastSeenAt < seenAt)
            {
                device.LastSeenAt = seenAt;
            }
        }

        // 模仿会话挂在发起人此刻在平台一侧的会话上
        foreach (var (session, impersonator) in impersonated)
        {
            if (people.TryGetValue(Key(TenantIds.Platform, impersonator), out var by)
                && rows.FirstOrDefault(s => s.UserId == by.Id && s.ActiveTenantId is null && s.RevokedAt is null && s.RefreshExpiresAt > now) is { } source)
            {
                session.ImpersonatorUserId = by.Id;
                session.ImpersonatorSessionId = source.Id;
            }
            else
            {
                rows.Remove(session);
            }
        }

        foreach (var (userName, clientIndex, trustedDaysAgo, trustedForDays) in _trusted)
        {
            if (people.TryGetValue(Key(DemoRoster.TenantId, userName), out var user) && deviceRows.TryGetValue((user.Id, clientIndex), out var device))
            {
                device.TrustedAt = now.AddDays(-trustedDaysAgo);
                device.TrustedUntil = device.TrustedAt.Value.AddDays(trustedForDays);
                device.TrustStamp = securityOf[user.Id].SecurityStamp;
            }
        }

        if (rows.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await sessions.AddRangeAsync(rows, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        foreach (var outcome in deviceRows.Count == 0 ? [] : await devices.AddRangeAsync([.. deviceRows.Values], cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        // 最近登录随最新一次会话：模仿登录不算本人登录
        var logins = new List<SysUser>();
        foreach (var user in people.Values)
        {
            if (latest.TryGetValue(user.Id, out var session))
            {
                user.LastLoginAt = session.IssuedAt;
                user.LastLoginIp = session.IpAddress;
                logins.Add(user);
            }
        }

        foreach (var outcome in logins.Count == 0 ? [] : await users.UpdateRangeAsync(logins, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        return Result.Success();
    }

    private async Task<Result> EnsureCredentialsAsync(Dictionary<string, SysUser> people, Dictionary<Guid, SysUserSecurity> securityOf, HashSet<SysUserSecurity> changed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var owners = _credentials.Select(c => people.GetValueOrDefault(Key(c.TenantId, c.UserName))).OfType<SysUser>().Select(static u => u.Id).Distinct().ToList();
        if (owners.Count == 0)
        {
            return Result.Success();
        }

        var holding = (await credentials.ListAsync(EntityQuery.All<SysUserApiCredential>().Where(new Specification<SysUserApiCredential>(c => owners.Contains(c.UserId))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false))
            .Select(static c => c.UserId)
            .ToHashSet();
        var rows = new List<(SysUserApiCredential Row, DateTimeOffset CreatedAt)>();
        foreach (var plan in _credentials)
        {
            if (!people.TryGetValue(Key(plan.TenantId, plan.UserName), out var user) || holding.Contains(user.Id))
            {
                continue;
            }

            var createdAt = now.AddDays(-plan.CreatedDaysAgo);
            rows.Add((new SysUserApiCredential
            {
                Id = ids.NewId(),
                UserId = user.Id,
                Name = plan.Name,
                AppKey = plan.AppKey ?? "ak_" + RandomNumberGenerator.GetString(Alphabet, 24),
                SecretCipher = secrets.Protect(ApiCredentialService.SecretPurpose, "sk_" + RandomNumberGenerator.GetString(Alphabet, 43)),
                IsEnabled = plan.Enabled,
                LastUsedAt = plan.LastUsedHours is { } hours ? HoursAgo(now, hours) : null,
                RateLimitPermits = plan.RateLimit?.Permits,
                RateLimitPeriodSeconds = plan.RateLimit?.PeriodSeconds,
            }, createdAt));
        }

        foreach (var (tenantId, userName, algorithm, allowList) in _apiSettings)
        {
            if (people.TryGetValue(Key(tenantId, userName), out var user) && !holding.Contains(user.Id) && securityOf.TryGetValue(user.Id, out var security))
            {
                var applied = ApiCredentialService.ApplySettings(security, algorithm, allowList);
                if (applied.IsFailure)
                {
                    return applied;
                }

                changed.Add(security);
            }
        }

        if (rows.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await credentials.AddRangeAsync([.. rows.Select(static r => r.Row)], cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        await DemoTimeline.BackdateAsync<SysUserApiCredential>(unitOfWork, [.. rows.Select(static r => (r.Row.Id, r.CreatedAt))], cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    // 主体按所属侧与编码只首写；外部账号只随新写的主体一起建，注册地与登录名已占用的跳过
    private async Task<Result> EnsurePartiesAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        string[] owners = [.. _parties.Select(static p => p.TenantId).Distinct()];
        var written = (await parties.ListAsync(EntityQuery.All<SysExternalParty>().Where(new Specification<SysExternalParty>(p => owners.Contains(p.OwnerTenantId))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false))
            .Select(static p => Key(p.OwnerTenantId, p.Code))
            .ToHashSet(StringComparer.Ordinal);
        var plans = _parties.Where(p => !written.Contains(Key(p.TenantId, p.Code))).ToList();
        if (plans.Count == 0)
        {
            return Result.Success();
        }

        string[] names = [.. plans.SelectMany(static p => p.Accounts).Select(static a => a.UserName)];
        var taken = (await users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => owners.Contains(u.HomeTenantId) && names.Contains(u.UserName))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false))
            .Select(static u => Key(u.HomeTenantId, u.UserName))
            .ToHashSet(StringComparer.Ordinal);
        var partyRows = new List<(SysExternalParty Row, DateTimeOffset CreatedAt)>();
        var accountRows = new List<(SysUser Row, DateTimeOffset CreatedAt)>();
        var phone = 0;
        foreach (var plan in plans)
        {
            var createdAt = now.AddDays(-plan.CreatedDaysAgo);
            var party = new SysExternalParty
            {
                Id = ids.NewId(),
                OwnerTenantId = plan.TenantId,
                Code = plan.Code,
                Name = plan.Name,
                Category = plan.Category,
                Status = plan.Active ? ExternalPartyStatus.Active : ExternalPartyStatus.Disabled,
                Remark = plan.Remark ?? DemoRoster.Remark,
            };
            partyRows.Add((party, createdAt));
            foreach (var account in plan.Accounts)
            {
                phone++;
                if (taken.Contains(Key(plan.TenantId, account.UserName)))
                {
                    continue;
                }

                var user = new SysUser
                {
                    Id = ids.NewId(),
                    UserName = account.UserName,
                    DisplayName = account.DisplayName,
                    Email = account.Email,
                    EmailVerified = account.Status == UserStatus.Active,
                    PhoneNumber = $"1390013{phone:D4}",
                    Gender = account.Gender,
                    Country = "CN",
                    HomeTenantId = plan.TenantId,
                    Status = account.Status,
                    ExternalPartyId = party.Id,
                    LastLoginAt = account.LastLoginHours is { } hours ? HoursAgo(now, hours) : null,
                    LastLoginIp = account.LastLoginHours is null ? null : _clients[8].Ip,
                    Remark = account.Remark,
                };
                party.MasterUserId ??= user.Id;
                accountRows.Add((user, createdAt.AddDays(1)));
            }
        }

        foreach (var outcome in await parties.AddRangeAsync([.. partyRows.Select(static p => p.Row)], cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        await DemoTimeline.BackdateAuditedAsync<SysExternalParty>(unitOfWork, [.. partyRows.Select(static p => (p.Row.Id, p.CreatedAt, (DateTimeOffset?)null))], cancellationToken).ConfigureAwait(false);
        if (accountRows.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await users.AddRangeAsync([.. accountRows.Select(static a => a.Row)], cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        await DemoTimeline.BackdateAuditedAsync<SysUser>(unitOfWork, [.. accountRows.Select(static a => (a.Row.Id, a.CreatedAt, (DateTimeOffset?)null))], cancellationToken).ConfigureAwait(false);
        return await accounts.AddInitialPasswordsAsync([.. accountRows.Select(static a => a.Row.Id)], DemoRoster.Password, mustChange: true, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result> EnsureExternalLoginsAsync(Dictionary<string, SysUser> people, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var holders = _externalLogins.Select(l => people.GetValueOrDefault(Key(l.TenantId, l.UserName))).OfType<SysUser>().Select(static u => u.Id).Distinct().ToList();
        if (holders.Count == 0)
        {
            return Result.Success();
        }

        var bound = (await externalLogins.ListAsync(EntityQuery.All<SysUserExternalLogin>().Where(new Specification<SysUserExternalLogin>(l => holders.Contains(l.UserId))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false))
            .Select(static l => (l.UserId, l.Provider))
            .ToHashSet();
        var rows = new List<(SysUserExternalLogin Row, DateTimeOffset CreatedAt)>();
        foreach (var (tenantId, userName, provider, providerKey, displayName, lastLoginHours, boundDaysAgo) in _externalLogins)
        {
            if (!people.TryGetValue(Key(tenantId, userName), out var user) || bound.Contains((user.Id, provider)))
            {
                continue;
            }

            rows.Add((new SysUserExternalLogin
            {
                Id = ids.NewId(),
                UserId = user.Id,
                HomeTenantId = tenantId,
                Provider = provider,
                ProviderKey = providerKey,
                DisplayName = displayName,
                Email = user.Email,
                LastLoginAt = lastLoginHours is { } hours ? HoursAgo(now, hours) : null,
            }, now.AddDays(-boundDaysAgo)));
        }

        if (rows.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await externalLogins.AddRangeAsync([.. rows.Select(static r => r.Row)], cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        await DemoTimeline.BackdateAuditedAsync<SysUserExternalLogin>(unitOfWork, [.. rows.Select(static r => (r.Row.Id, r.CreatedAt, (DateTimeOffset?)null))], cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private static DateTimeOffset Min(DateTimeOffset left, DateTimeOffset right) => left <= right ? left : right;

    private enum SessionEnd
    {
        Active,
        Locked,
        Revoked,
        Expired,
    }

    private sealed record DemoClient(string Agent, string Ip, string? Location);

    private sealed record SessionPlan(string TenantId, string UserName, int Client, double IssuedHours, double SeenHours, SessionEnd End = SessionEnd.Active, string? Reason = null, string? Side = null, string? Impersonator = null);

    private sealed record CredentialPlan(string TenantId, string UserName, string Name, bool Enabled, double? LastUsedHours, int CreatedDaysAgo, (int Permits, int PeriodSeconds)? RateLimit, string? AppKey = null);

    private sealed record PartyPlan(string TenantId, string Code, string Name, string Category, bool Active, int CreatedDaysAgo, string? Remark, IReadOnlyList<AccountPlan> Accounts);

    private sealed record AccountPlan(string UserName, string DisplayName, string Email, UserGender Gender, UserStatus Status, double? LastLoginHours, string? Remark);
}
