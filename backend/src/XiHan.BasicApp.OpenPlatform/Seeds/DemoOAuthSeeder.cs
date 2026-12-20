// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Security.Cryptography;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.BasicApp.OpenPlatform.Infrastructure.OAuth;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Seeds;

/// <summary>
/// 演示 OAuth 种子
/// </summary>
/// <remarks>
/// 号段 900 + 55，<c>BasicApp:Seed:EnableDemoData</c> 打开才写。平台建的应用覆盖机密与公开客户端、四种应用类型、启停、跳过同意页与只读范围，另有几名演示人员的「我的应用」；
/// 授权同意挂在主演示租户与平台人员名下；签名密钥只在表里一把都没有时写，已停用、保留、签名中与待接替各一把
/// 回调地址都在 <c>example.com</c> 下（原生应用用自定义协议与本机回环），机密客户端只存随机密钥的散列、原文不留；令牌与授权码没有页面显示，不写
/// 创建时间按演示时间线回写，所以经工作单元的连接直接插入；运营数据只首写：应用按 ClientId、同意按用户与 ClientId（都含已删除的），写过就不再碰
/// </remarks>
/// <param name="apps">应用仓储</param>
/// <param name="consents">同意记录仓储</param>
/// <param name="keys">签名密钥仓储</param>
/// <param name="users">用户仓储</param>
/// <param name="signing">签名密钥</param>
/// <param name="unitOfWork">工作单元</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoOAuthSeeder(
    IRepository<SysOAuthApp, Guid> apps,
    IRepository<SysOAuthConsent, Guid> consents,
    IRepository<SysOAuthSigningKey, Guid> keys,
    IRepository<SysUser, Guid> users,
    OAuthSigningKeys signing,
    SqlSugarUnitOfWork unitOfWork,
    SeedOptions options,
    TimeProvider clock,
    IIdGenerator<Guid> ids) : ISeeder
{
    private const string Both = OAuthAppService.AuthorizationCode + " " + OAuthAppService.RefreshToken;

    // 平台建的应用与几名演示人员的「我的应用」；归属人为空的是平台建的
    private static readonly DemoApp[] _apps =
    [
        new("demo-portal", "客户门户", "面向客户的自助服务门户，客户用平台账号单点登录后查看合同、工单与账单。", OAuthClientType.Confidential, OAuthAppType.Web, Both,
            "https://portal.example.com/oauth/callback\nhttps://portal.example.com/oauth/silent-renew", "openid profile email phone", SkipConsent: false, Enabled: true, CreatedDaysAgo: 29, Homepage: "https://portal.example.com"),
        new("demo-erp", "ERP 集成", "财务与供应链系统接入统一登录，内部系统免同意页。", OAuthClientType.Confidential, OAuthAppType.Service, Both,
            "https://erp.example.com/sso/callback", "openid profile email", SkipConsent: true, Enabled: true, CreatedDaysAgo: 28, Homepage: "https://erp.example.com", AccessTokenLifetime: 7200, RefreshTokenLifetime: 604800),
        new("demo-bi", "数据看板", "经营数据看板，只读取登录人的基本身份，不申请刷新令牌。", OAuthClientType.Confidential, OAuthAppType.Web, OAuthAppService.AuthorizationCode,
            "https://bi.example.com/auth/callback", "openid profile", SkipConsent: false, Enabled: true, CreatedDaysAgo: 27, Homepage: "https://bi.example.com", AccessTokenLifetime: 1800),
        new("demo-legacy", "旧版对接", "旧版业务系统的登录对接，已由 ERP 集成取代。", OAuthClientType.Confidential, OAuthAppType.Web, OAuthAppService.AuthorizationCode,
            "https://legacy.example.com/callback", "openid", SkipConsent: false, Enabled: false, CreatedDaysAgo: 30, Remark: "已迁移到 ERP 集成，停用待下线"),
        new("demo-mobile", "移动办公 App", "员工移动端，原生应用走授权码 + PKCE，回调用自定义协议。", OAuthClientType.Public, OAuthAppType.Mobile, Both,
            "com.example.xihan://oauth/callback", "openid profile email phone", SkipConsent: false, Enabled: true, CreatedDaysAgo: 25, Homepage: "https://m.example.com"),
        new("demo-desktop", "桌面同步客户端", "桌面端文件同步工具，回调到本机回环地址。", OAuthClientType.Public, OAuthAppType.Desktop, Both,
            "http://127.0.0.1:53682/callback\nhttp://localhost:53682/callback", "openid profile", SkipConsent: false, Enabled: true, CreatedDaysAgo: 22),
        new("demo-wiki", "知识库 Wiki", "内部知识库，登录后按部门显示空间。", OAuthClientType.Confidential, OAuthAppType.Web, Both,
            "https://wiki.example.com/oauth2/callback", "openid profile email", SkipConsent: true, Enabled: true, CreatedDaysAgo: 20, Homepage: "https://wiki.example.com"),
        new("demo-helpdesk", "工单客服台", "客服坐席系统，按登录人的邮箱与手机号匹配客户档案。", OAuthClientType.Confidential, OAuthAppType.Web, Both,
            "https://helpdesk.example.com/login/oauth/callback", "openid profile email phone", SkipConsent: false, Enabled: true, CreatedDaysAgo: 16, Homepage: "https://helpdesk.example.com"),
        new("demo-lead-blog", "技术博客评论登录", "个人技术博客的评论区用平台账号登录。", OAuthClientType.Confidential, OAuthAppType.Web, Both,
            "https://lead-blog.example.com/auth/callback", "openid profile email", SkipConsent: false, Enabled: true, CreatedDaysAgo: 18, Owner: "lead", OwnerTenant: DemoRoster.TenantId, Homepage: "https://lead-blog.example.com"),
        new("demo-weekly-report", "周报小工具", "个人用的周报汇总脚本，试用后停用。", OAuthClientType.Confidential, OAuthAppType.Web, Both,
            "https://weekly.example.com/callback", "openid profile email", SkipConsent: false, Enabled: false, CreatedDaysAgo: 12, Owner: "zhangwei", OwnerTenant: DemoRoster.TenantId, Remark: "试用结束"),
        new("demo-ops-board", "运维值班看板", "值班人员登录查看告警与工单。", OAuthClientType.Confidential, OAuthAppType.Web, Both,
            "https://ops-board.example.com/oauth/callback", "openid profile email", SkipConsent: false, Enabled: true, CreatedDaysAgo: 15, Owner: "platform.ops", OwnerTenant: TenantIds.Platform),
        new("demo-probe", "平台巡检脚本", "开发同事写的巡检脚本，人已停用，应用随之停用。", OAuthClientType.Confidential, OAuthAppType.Web, Both,
            "https://probe.example.com/callback", "openid profile email", SkipConsent: false, Enabled: false, CreatedDaysAgo: 24, Owner: "platform.dev", OwnerTenant: TenantIds.Platform, Remark: "归属人已停用"),
    ];

    // 谁在什么时候授权过哪个应用（范围是当时同意的那些）
    private static readonly (string Tenant, string UserName, string ClientId, string Scopes, int DaysAgo)[] _consents =
    [
        (DemoRoster.TenantId, DemoRoster.AdminUserName, "demo-portal", "openid profile email phone", 21),
        (DemoRoster.TenantId, DemoRoster.AdminUserName, "demo-bi", "openid profile", 9),
        (DemoRoster.TenantId, DemoRoster.AdminUserName, "demo-mobile", "openid profile email", 3),
        (DemoRoster.TenantId, DemoRoster.AdminUserName, "demo-helpdesk", "openid profile email phone", 6),
        (DemoRoster.TenantId, "manager", "demo-portal", "openid profile email", 19),
        (DemoRoster.TenantId, "manager", "demo-bi", "openid profile", 8),
        (DemoRoster.TenantId, "lead", "demo-lead-blog", "openid profile email", 17),
        (DemoRoster.TenantId, "lead", "demo-desktop", "openid profile", 11),
        (DemoRoster.TenantId, "hr", "demo-portal", "openid profile email", 14),
        (DemoRoster.TenantId, "zhangwei", "demo-mobile", "openid profile email phone", 5),
        (DemoRoster.TenantId, "zhangwei", "demo-weekly-report", "openid profile", 12),
        (DemoRoster.TenantId, "wangfang", "demo-legacy", "openid", 29),
        (TenantIds.Platform, SeedOptions.SuperAdminUserName, "demo-bi", "openid profile", 7),
        (TenantIds.Platform, SeedOptions.SuperAdminUserName, "demo-ops-board", "openid profile email", 13),
        (TenantIds.Platform, "platform.ops", "demo-ops-board", "openid profile email", 14),
        (TenantIds.Platform, "platform.support", "demo-helpdesk", "openid profile email", 10),
    ];

    /// <inheritdoc />
    public string Name => "openplatform.demo-oauth";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 55;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没开演示数据，什么也不写
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var ct = context.CancellationToken;
        var now = clock.GetUtcNow();
        var people = await UsersOfAsync(ct).ConfigureAwait(false);
        await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);

        // 应用：写过的不再碰，连已删除的一起查，运营删掉的就不会再长回来
        var written = (await apps.ListAsync(EntityQuery.All<SysOAuthApp>() with { IncludeDeleted = true }, ct).ConfigureAwait(false))
            .Select(static a => a.ClientId).ToHashSet(StringComparer.Ordinal);
        var freshApps = new List<SysOAuthApp>();
        foreach (var app in _apps.Where(a => !written.Contains(a.ClientId)))
        {
            Guid? owner = null;
            // 「我的应用」挂在演示人员名下，人不在库里就跳过这个应用
            if (app.Owner is not null)
            {
                if (!people.TryGetValue((app.OwnerTenant!, app.Owner), out var ownerId))
                {
                    continue;
                }

                owner = ownerId;
            }

            freshApps.Add(new SysOAuthApp
            {
                Id = ids.NewId(),
                ConcurrencyStamp = Stamp(),
                CreatedAt = now.AddDays(-app.CreatedDaysAgo),
                AppName = app.Name,
                AppDescription = app.Description,
                ClientId = app.ClientId,
                ClientType = app.ClientType,
                ClientSecretHash = app.ClientType == OAuthClientType.Confidential ? OAuthAppService.HashSecret(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))) : null,
                AppType = app.AppType,
                GrantTypes = app.GrantTypes,
                RedirectUris = app.RedirectUris,
                Scopes = app.Scopes,
                AccessTokenLifetime = app.AccessTokenLifetime,
                RefreshTokenLifetime = app.RefreshTokenLifetime,
                Homepage = app.Homepage,
                SkipConsent = app.SkipConsent,
                IsEnabled = app.Enabled,
                OwnerUserId = owner,
                OwnerUserName = owner is null ? null : app.Owner,
                Remark = app.Remark,
            });
        }

        if (freshApps.Count > 0)
        {
            await unitOfWork.ConnectionFor(typeof(SysOAuthApp)).Insertable(freshApps).ExecuteCommandAsync(ct).ConfigureAwait(false);
        }

        // 授权同意：按用户与 ClientId 认，写过的（含已撤销的）与找不到人的都跳过
        var granted = (await consents.ListAsync(EntityQuery.All<SysOAuthConsent>() with { IncludeDeleted = true }, ct).ConfigureAwait(false))
            .Select(static c => (c.UserId, c.ClientId)).ToHashSet();
        var freshConsents = new List<SysOAuthConsent>();
        foreach (var (tenant, userName, clientId, scopes, daysAgo) in _consents)
        {
            if (people.TryGetValue((tenant, userName), out var userId) && granted.Add((userId, clientId)))
            {
                var at = now.AddDays(-daysAgo).AddHours(-2);
                freshConsents.Add(new SysOAuthConsent { Id = ids.NewId(), ConcurrencyStamp = Stamp(), CreatedAt = at, UserId = userId, ClientId = clientId, Scopes = scopes, GrantedAt = at });
            }
        }

        if (freshConsents.Count > 0)
        {
            await unitOfWork.ConnectionFor(typeof(SysOAuthConsent)).Insertable(freshConsents).ExecuteCommandAsync(ct).ConfigureAwait(false);
        }

        // 一把都没有时才写：之后的轮换与停用归运营，签名中的那把由签名服务自行接着用
        if (await keys.CountAsync(EntityQuery.All<SysOAuthSigningKey>() with { IncludeDeleted = true }, ct).ConfigureAwait(false) == 0)
        {
            await unitOfWork.ConnectionFor(typeof(SysOAuthSigningKey)).Insertable(SigningKeys(now)).ExecuteCommandAsync(ct).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 新的并发戳
    /// </summary>
    /// <remarks>
    /// 直接插入不经仓储，并发戳要自己填
    /// </remarks>
    /// <returns>并发戳</returns>
    private static string Stamp() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// 停用、保留、签名中与待接替的密钥各一把
    /// </summary>
    /// <remarks>
    /// 每把都在上一把签名之后轮换出来，过了接替间隔开始签名
    /// </remarks>
    /// <param name="now">此刻，各把的时间由它倒推</param>
    /// <returns>还没写库的四把密钥</returns>
    private List<SysOAuthSigningKey> SigningKeys(DateTimeOffset now)
    {
        var retired = Key(now.AddDays(-28), null);
        retired.IsActive = false;
        retired.RetiredAt = now.AddDays(-12);
        var retained = Key(now.AddDays(-14), now.AddDays(-14) + OAuthSigningKeys.RotationLead);
        var current = Key(now.AddDays(-3), now.AddDays(-3) + OAuthSigningKeys.RotationLead);
        var pending = Key(now, now + OAuthSigningKeys.RotationLead);
        return [retired, retained, current, pending];
    }

    /// <summary>
    /// 生成一把密钥，创建时间改成指定的
    /// </summary>
    /// <param name="createdAt">创建时间</param>
    /// <param name="signsFrom">开始签名的时间；为空即一建好就签</param>
    /// <returns>还没写库的密钥</returns>
    private SysOAuthSigningKey Key(DateTimeOffset createdAt, DateTimeOffset? signsFrom)
    {
        var key = signing.NewKey(signsFrom);
        key.ConcurrencyStamp = Stamp();
        key.CreatedAt = createdAt;
        return key;
    }

    /// <summary>
    /// 主演示租户与平台的账号
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>注册地与登录名到用户 ID</returns>
    private async Task<Dictionary<(string Tenant, string UserName), Guid>> UsersOfAsync(CancellationToken cancellationToken)
    {
        var found = await users.ListAsync(
            EntityQuery.All<SysUser>().Where(new Specification<SysUser>(static u => u.HomeTenantId == DemoRoster.TenantId || u.HomeTenantId == TenantIds.Platform)),
            cancellationToken).ConfigureAwait(false);
        return found.ToDictionary(static u => (u.HomeTenantId, u.UserName), static u => u.Id);
    }

    /// <summary>
    /// 一个演示应用
    /// </summary>
    /// <param name="ClientId">ClientId</param>
    /// <param name="Name">应用名称</param>
    /// <param name="Description">描述</param>
    /// <param name="ClientType">客户端类型</param>
    /// <param name="AppType">应用类型</param>
    /// <param name="GrantTypes">授权类型（空格分隔）</param>
    /// <param name="RedirectUris">回调地址（换行分隔）</param>
    /// <param name="Scopes">授权范围（空格分隔）</param>
    /// <param name="SkipConsent">跳过同意页</param>
    /// <param name="Enabled">是否启用</param>
    /// <param name="CreatedDaysAgo">创建于几天前</param>
    /// <param name="Owner">归属人的登录名；为空即平台建的</param>
    /// <param name="OwnerTenant">归属人的注册地；平台建的为空</param>
    /// <param name="Homepage">主页</param>
    /// <param name="Remark">备注</param>
    /// <param name="AccessTokenLifetime">访问令牌有效期（秒）</param>
    /// <param name="RefreshTokenLifetime">刷新令牌有效期（秒）</param>
    private sealed record DemoApp(
        string ClientId,
        string Name,
        string Description,
        OAuthClientType ClientType,
        OAuthAppType AppType,
        string GrantTypes,
        string RedirectUris,
        string Scopes,
        bool SkipConsent,
        bool Enabled,
        int CreatedDaysAgo,
        string? Owner = null,
        string? OwnerTenant = null,
        string? Homepage = null,
        string? Remark = null,
        int AccessTokenLifetime = 3600,
        int RefreshTokenLifetime = 2592000);
}
