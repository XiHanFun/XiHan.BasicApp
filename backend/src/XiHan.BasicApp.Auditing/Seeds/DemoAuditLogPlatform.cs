// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Kernel;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;
using static XiHan.BasicApp.Auditing.Seeds.DemoAuditLogBuilder;

namespace XiHan.BasicApp.Auditing.Seeds;

internal sealed partial class DemoAuditLogScenes
{
    private const string SuperAdmin = "superadmin";
    private const string Attacker = "185.220.101.47";
    private const string AttackerAgent = "python-requests/2.32.3";

    // 平台：夜里来自境外的暴力破解与自动封禁、登录到过期或暂停的租户、平台运维与审计的日常、超级管理员停用外包账号
    private void PlatformStories()
    {
        BruteForce();
        TenantLoginFailures();
        PlatformOperations();
        SupportSwitch();
    }

    private void BruteForce()
    {
        var day = Math.Min(13, _b.Workday(10) + 1);
        var start = _b.Local(day, 3.2);
        var superId = U(SuperAdmin, Platform)?.Id;
        var attempts = new (string UserName, Guid? UserId)[] { (SuperAdmin, superId), ("administrator", null), (SuperAdmin, superId), ("root", null), (SuperAdmin, superId), ("test", null), (SuperAdmin, superId), ("admin", null) };
        var invalid = Fail(IdentityErrors.InvalidCredentials, IdentityMessages.InvalidCredentials);
        for (var i = 0; i < attempts.Length; i++)
        {
            var (userName, userId) = attempts[i];
            var at = start.AddSeconds(i * 7.5);
            _b.At(at, () => _b.FailedSignIn(Platform, Attacker, AttackerAgent, at, invalid, userName, Platform, userId));
        }

        foreach (var (seconds, retryAfter) in new[] { (95, 1780), (186, 1690) })
        {
            var at = start.AddSeconds(seconds);
            _b.At(at, () => _b.Hit(_b.Anonymous(Attacker, AttackerAgent, at, "auth.login", Fail("ACCESS_UNAVAILABLE_001", "access.login_ban.banned", ("retryAfter", retryAfter)), 3), ConditionHitSource.AccessPolicy, AutoBanCode, null, ConditionHitAction.Deny, ConditionHitPhase.BeforeAuthentication, true));
        }
    }

    private void TenantLoginFailures()
    {
        var cases = new (string Tenant, string UserName, int Day, double Hour, Error Error)[]
        {
            ("edu", "liuqing", 11, 9.4, Fail(IdentityErrors.TenantExpired, IdentityMessages.TenantExpired, ("tenantId", "edu"))),
            ("edu", "liuqing", 6, 9.5, Fail(IdentityErrors.TenantExpired, IdentityMessages.TenantExpired, ("tenantId", "edu"))),
            ("retail", "huangbin", 9, 10.1, Fail(IdentityErrors.TenantUnavailable, IdentityMessages.TenantUnavailable, ("tenantId", "retail"))),
            ("retail", "huangbin", 9, 10.15, Fail(IdentityErrors.TenantUnavailable, IdentityMessages.TenantUnavailable, ("tenantId", "retail"))),
            ("dmeo", "tangmin", 7, 8.9, Fail(IdentityErrors.TenantUnavailable, IdentityMessages.TenantUnavailable, ("tenantId", "dmeo"))),
            (Demo, "xuming", 12, 9.2, Fail(IdentityErrors.CaptchaInvalid, IdentityMessages.CaptchaInvalid)),
            (Demo, "luoqian", 5, 13.4, Fail(IdentityErrors.LoginThrottled, IdentityMessages.LoginThrottled, ("retryAfter", 60))),
        };
        foreach (var (tenant, userName, day, hour, error) in cases)
        {
            var at = _b.Local(_b.Workday(day), hour);
            var agent = A(userName)?.UserAgent ?? _browsers[2];
            var ip = A(userName)?.Ip ?? "183.62.14.200";
            _b.At(at, () => _b.FailedSignIn(Platform, ip, agent, at, error, userName, tenant));
        }
    }

    private void PlatformOperations()
    {
        var ops = A("platform.ops", Platform);
        var super = A(SuperAdmin, Platform);
        if (ops is not null)
        {
            if (_d.Tenants.GetValueOrDefault("sample-tech") is { } sample)
            {
                var row = new DemoRow(("tenant_id", sample.TenantId), ("name", sample.Name), ("status", 0));
                Change(ops, _b.Local(_b.Workday(12), 10.6), "tenants.update", sample.Id.ToString("D"), TenantEntity, "sys_tenant", sample.Id, DiffKind.Update,
                    row.With(("domain", null), ("description", DemoRoster.Remark + "专业版客户。")),
                    row.With(("domain", "sample-tech.example.com"), ("description", DemoRoster.Remark + "专业版客户，绑定了自有域名。")));
            }

            if (_d.Tenants.GetValueOrDefault("trial") is { EditionId: { } basic } trial && _d.Tenants.GetValueOrDefault("startup") is { EditionId: { } free })
            {
                var at = _b.Local(_b.Workday(8), 14.4);
                var row = new DemoRow(("tenant_id", trial.TenantId), ("name", trial.Name));
                _b.At(at, () =>
                {
                    var call = _b.Call(ops, at, "tenants.change-edition", trial.Id.ToString("D"));
                    _b.Diff(call, DiffKind.Update, TenantEntity, "sys_tenant", trial.Id, row.With(("edition_id", free)), row.With(("edition_id", basic)));
                    _b.Change(call, PermissionChangeType.TenantEdition, editionId: basic, editionCode: "basic", targetTenantId: trial.TenantId);
                });
            }

            // 零售集团欠费：运维没有暂停权限，由超级管理员暂停
            var suspend = _b.Local(_b.Workday(10), 17.6);
            Reject(ops, suspend, "tenants.suspend", Fail(SecurityErrors.PermissionMissing, SecurityMessages.PermissionMissing, ("permission", "tenancy.tenants.suspend")));
            if (super is not null)
            {
                _b.At(suspend.AddMinutes(12), () => _b.Call(super, suspend.AddMinutes(12), "tenants.suspend"));
            }

            var member = _b.Local(_b.Workday(11), 9.9);
            _b.At(member, () => _b.Call(ops, member, "tenant-members.create"));
            var pause = _b.Local(_b.Workday(6), 22.4);
            _b.At(pause, () => _b.Call(ops, pause, "jobs.pause"));
            _b.At(pause.AddMinutes(38), () => _b.Call(ops, pause.AddMinutes(38), "jobs.resume"));
            var notice = _b.Local(_b.Workday(6), 17.5);
            _b.At(notice, () => _b.Call(ops, notice, "notifications.create"));
            Reject(ops, _b.Local(_b.Workday(7), 11.1), "jobs.trigger", Fail(SecurityErrors.PermissionMissing, SecurityMessages.PermissionMissing, ("permission", "maintenance.jobs.trigger")), _b.NewId().ToString("D"));
            if (_d.Tenants.GetValueOrDefault("startup") is { } startup)
            {
                Reject(ops, _b.Local(_b.Workday(4), 15.6), "tenants.transfer-owner", Fail(SecurityErrors.PermissionMissing, SecurityMessages.PermissionMissing, ("permission", "tenancy.tenants.transfer-owner")), startup.Id.ToString("D"));
            }

            // 平台的几次故障
            Crash(ops, _b.Local(_b.Workday(9), 9.15), "caches.namespaces", null, "StackExchange.Redis.RedisConnectionException", "No connection is active/available to service this operation: INFO; It was not possible to connect to the redis server(s). ConnectTimeout", "StackExchange.Redis",
                "StackExchange.Redis.ConnectionMultiplexer.ThrowFailed[T](TaskCompletionSource`1 source, Exception unthrownException)", "XiHan.BasicApp.Maintenance.Infrastructure.CacheInspector.NamespacesAsync(CancellationToken cancellationToken)");
            Crash(ops, _b.Local(_b.Workday(5), 10.4), "job-runs.list", null, "System.TimeoutException", "A task was canceled while waiting for the job store query to complete.", "XiHan.Framework.Jobs",
                "XiHan.Framework.Jobs.Stores.DatabaseJobRunStore.ListAsync(JobRunQuery query, CancellationToken cancellationToken)", "XiHan.BasicApp.Maintenance.Queries.JobRunQueries.ListAsync(PageRequest request, InvocationContext context)");
            Crash(ops, _b.Local(_b.Workday(2), 9.6), "server.get", null, "System.ComponentModel.Win32Exception", "Access is denied.", "System.Diagnostics.Process",
                "System.Diagnostics.Process.get_StartTime()", "XiHan.BasicApp.Maintenance.Infrastructure.ServerProbe.ReadAsync(CancellationToken cancellationToken)");
        }

        if (A("platform.audit", Platform) is { } audit)
        {
            Crash(audit, _b.Local(StoryDay("platform.audit", 8, Platform), 14.7), "tenants.list", null, "SqlSugar.SqlSugarException", "connection is busy executing another command", "SqlSugar",
                "SqlSugar.AdoProvider.GetDataReaderAsync(String sql, SugarParameter[] parameters)", "XiHan.BasicApp.Tenancy.Queries.TenantQueries.ListAsync(PageRequest request, InvocationContext context)");
        }

        if (super is null)
        {
            return;
        }

        if (A("platform.dev", Platform) is { } dev && U("platform.dev", Platform) is { } devUser)
        {
            var at = _b.Local(_b.Workday(13), 11.3);
            var row = new DemoRow(("user_name", devUser.UserName), ("display_name", devUser.DisplayName), ("home_tenant_id", Platform), ("status", UserStatus.Active));
            Change(super, at, "users.disable", null, UserEntity, "sys_user", devUser.Id, DiffKind.Update, row, row.With(("status", UserStatus.Disabled)));
            foreach (var day in new[] { 9, 2 })
            {
                var t = _b.Local(_b.Workday(day), 21.3);
                _b.At(t, () => _b.FailedSignIn(Platform, "58.33.104.12", dev.UserAgent, t, Fail(IdentityErrors.AccountDisabled, IdentityMessages.AccountDisabled), dev.UserName, Platform, dev.Id));
            }
        }

        if (U("platform.audit", Platform) is { } auditor && Role("observer", Platform) is { } observer)
        {
            var at = _b.Local(_b.Workday(13), 11.6);
            _b.At(at, () => _b.Change(_b.Call(super, at, "roles.assign", observer.Id.ToString("D")), PermissionChangeType.RoleAssign, observer.Id, observer.Name, auditor.Id, auditor.UserName));
        }

        Routine(super, _b.Local(_b.Workday(13), 11.0), ["tenants.list", "users.list", "roles.list"], [], 3);
    }

    // 客户支持以运维支持成员进示例科技排查，再试零售集团时它已暂停
    private void SupportSwitch()
    {
        if (A("platform.support", Platform) is not { } support)
        {
            return;
        }

        var at = _b.Local(StoryDay("platform.support", 5, Platform), 10.8);
        _b.At(at, () =>
        {
            var call = _b.Call(support, at, "auth.switch-tenant");
            support.Side = "sample-tech";
            _b.Login(call, "sample-tech", LoginEvent.SwitchTenant, support.Id, support.UserName, support.SessionId, Platform, detail: "platform");
        });
        var t = at.AddSeconds(2);
        foreach (var op in new[] { "auth.me", "auth.permissions", "users.list", "roles.list", "login-logs.list" })
        {
            var c = t;
            _b.At(c, () => _b.Call(support, c, op));
            t = t.AddMinutes(_b.Between(1, 3));
        }

        var back = t.AddMinutes(4);
        _b.At(back, () =>
        {
            var call = _b.Call(support, back, "auth.switch-tenant");
            support.Side = Platform;
            _b.Login(call, Platform, LoginEvent.SwitchTenant, support.Id, support.UserName, support.SessionId, Platform, detail: "sample-tech");
        });
        var retail = back.AddMinutes(2);
        var error = Fail(IdentityErrors.TenantUnavailable, IdentityMessages.TenantUnavailable, ("tenantId", "retail"));
        _b.At(retail, () => _b.Login(_b.Call(support, retail, "auth.switch-tenant", error: error), Platform, LoginEvent.SwitchTenant, support.Id, support.UserName, support.SessionId, Platform, error, "retail"));
    }

    // 其他租户：管理员调整成员资料与授权，各有一次故障
    private void OtherTenantStories()
    {
        foreach (var (tenant, staff, day) in new[] { ("sample-tech", "zhoumin", 9), ("startup", "wangpeng", 6), ("trial", "chenhao", 3) })
        {
            if (A(Admin, tenant) is not { } admin || U(staff, tenant) is not { } user)
            {
                continue;
            }

            var (before, after) = UserColumn(user, day % 2 == 0 ? "email" : "phone_number");
            Change(admin, _b.Local(_b.Workday(day), 10.5), "users.update", user.Id.ToString("D"), UserEntity, "sys_user", user.Id, DiffKind.Update, before, after);
        }

        if (A(Admin, "sample-tech") is { } sampleAdmin)
        {
            var role = _d.Roles.Where(static r => r.Key.Side == "sample-tech" && r.Key.Code != Admin).Select(static r => r.Value).OrderBy(static r => r.Code, StringComparer.Ordinal).FirstOrDefault();
            if (role is not null && U("qianlei", "sample-tech") is { } qianlei)
            {
                var at = _b.Local(_b.Workday(10), 15.2);
                _b.At(at, () => _b.Change(_b.Call(sampleAdmin, at, "roles.assign", role.Id.ToString("D")), PermissionChangeType.RoleAssign, role.Id, role.Name, qianlei.Id, qianlei.UserName));
                _b.At(at.AddMinutes(3), () => _b.Change(_b.Call(sampleAdmin, at.AddMinutes(3), "roles.grant", role.Id.ToString("D")), PermissionChangeType.RoleGrant, role.Id, role.Name, permissions: ["identity.users.read", "organization.departments.read"]));
            }

            Crash(sampleAdmin, _b.Local(_b.Workday(7), 16.1), "users.list", null, "System.InvalidOperationException", "The connection was not closed. The connection's current state is open.", "Npgsql",
                "Npgsql.ThrowHelper.ThrowInvalidOperationException_ConnectionAlreadyOpen()", "XiHan.BasicApp.Identity.Queries.UserQueries.ListAsync(PageRequest request, InvocationContext context)");
        }

        if (A(Admin, "startup") is { } startupAdmin)
        {
            Crash(startupAdmin, _b.Local(_b.Workday(4), 11.7), "files.list", null, "System.IO.DirectoryNotFoundException", "Could not find a part of the path '/data/blobs/startup'.", "System.Private.CoreLib",
                "System.IO.Enumeration.FileSystemEnumerator`1.CreateDirectoryHandle(String path, Boolean ignoreNotFound)", "XiHan.BasicApp.Files.Infrastructure.LocalBlobStore.ListAsync(String prefix, CancellationToken cancellationToken)");
        }

        if (A(Admin, "trial") is { } trialAdmin)
        {
            Crash(trialAdmin, _b.Local(_b.Workday(2), 14.9), "workbench.widget-data", null, "System.NullReferenceException", "Object reference not set to an instance of an object.", "XiHan.BasicApp.Workbench",
                "XiHan.BasicApp.Workbench.Domain.Services.WidgetDataResolver.ResolveAsync(String widget, InvocationContext context)");
        }
    }

    // 开放接口：四个对接方按各自的节奏调用，覆盖验签通过与各种签名失败
    private void OpenApiCalls()
    {
        var erp = Client(DemoRoster.ErpAppKey, "ERP 集成", "HmacSHA512", "10.30.0.21", "Apache-HttpClient/4.5.14 (Java/17.0.12)");
        var bi = Client(DemoRoster.BiAppKey, "BI 报表同步", "HmacSHA256", "172.16.20.8", "okhttp/4.12.0");
        var portal = Client(DemoRoster.PortalAppKey, "客户门户", "HmacSHA256", "47.100.12.34", "axios/1.7.9");
        var legacy = Client(DemoRoster.LegacyAppKey, "旧版 OA 对接", "HmacSHA256", "192.168.50.17", "Java/1.8.0_392");
        const string Ping = "open.ping";
        const string Echo = "open.echo";

        void Ok(DemoAuditClient client, DateTime at, string operationId)
        {
            var request = operationId == Echo ? $"{{\"message\":\"sync {at:yyyyMMddHHmm}\",\"number\":{_b.Between(1, 500)}}}" : null;
            _b.At(at, () =>
            {
                var response = operationId == Echo
                    ? $"{{\"ok\":true,\"message\":\"开放接口签名校验通过\",\"appKey\":\"{client.AppKey}\",\"echo\":{request},\"serverTime\":\"{Iso(new DateTimeOffset(at))}\"}}"
                    : $"{{\"ok\":true,\"message\":\"开放接口签名校验通过\",\"appKey\":\"{client.AppKey}\",\"ownerUserId\":\"{client.OwnerId?.ToString("D")}\",\"serverTime\":\"{Iso(new DateTimeOffset(at))}\"}}";
                _b.OpenApi(client, at, operationId, null, true, true, request, response);
            });
        }

        void Bad(DemoAuditClient client, DateTime at, string operationId, Error error, bool known, bool signatureValid, string? clientId = null)
            => _b.At(at, () => _b.OpenApi(client, at, operationId, error, known, signatureValid, operationId == Echo ? "{\"message\":\"sync\"}" : null, null, clientId: clientId));

        // ERP 每个工作日两次同步
        for (var day = 13; day >= 0; day -= 2)
        {
            if (_b.IsWorkday(day))
            {
                Ok(erp, _b.Local(day, 9.0 + (_b.Random.NextDouble() * 0.3)), Echo);
                Ok(erp, _b.Local(day, 15.0 + (_b.Random.NextDouble() * 0.3)), Ping);
            }
        }

        var replay = _b.Local(_b.Workday(6), 9.05);
        Bad(erp, replay, Echo, Fail("OPENPLATFORM_CONFLICT_001", "openplatform.signing.nonce_replayed"), true, true);
        var burst = _b.Local(_b.Workday(3), 15.2);
        Bad(erp, burst, Echo, Fail(KernelErrors.RateLimited, KernelMessages.RateLimited, ("id", Echo), ("retryAfter", 30)), true, true);

        // BI 每天清早抽一次数
        for (var day = 12; day >= 0; day -= 3)
        {
            Ok(bi, _b.Local(day, 8.25), Ping);
        }

        Bad(bi, _b.Local(_b.Workday(8), 8.26), Echo, Fail("OPENPLATFORM_DENIED_002", "openplatform.signing.timestamp_expired", ("seconds", 300)), false, false);

        // 客户门户白天零散调用，配置变更后几次签名问题
        foreach (var (day, hour) in new[] { (11, 10.3), (9, 14.1), (7, 11.6), (4, 16.2), (1, 10.7) })
        {
            Ok(portal, _b.Local(_b.Workday(day), hour), day % 2 == 0 ? Ping : Echo);
        }

        Bad(portal, _b.Local(_b.Workday(10), 13.3), Echo, Fail("OPENPLATFORM_DENIED_004", "openplatform.signing.ip_not_allowed", ("ip", portal.Ip)), true, false);
        Bad(portal, _b.Local(_b.Workday(5), 10.9), Echo, Fail("OPENPLATFORM_VALIDATION_003", "openplatform.signing.algorithm_mismatch", ("value", "HmacSHA1"), ("expected", portal.Algorithm)), true, false);
        Bad(portal, _b.Local(_b.Workday(5), 10.95), Echo, Fail("OPENPLATFORM_DENIED_006", "openplatform.signing.content_sign_mismatch"), true, false);

        // 旧版 OA：签名实现有问题，一直在失败
        foreach (var (day, hour) in new[] { (12, 9.7), (8, 9.7), (2, 9.7) })
        {
            Bad(legacy, _b.Local(_b.Workday(day), hour), Ping, Fail("OPENPLATFORM_DENIED_007", "openplatform.signing.signature_mismatch"), true, false);
        }

        Bad(legacy, _b.Local(_b.Workday(10), 9.71), Ping, Fail("OPENPLATFORM_VALIDATION_001", "openplatform.signing.timestamp_invalid"), false, false);
        Bad(legacy, _b.Local(_b.Workday(6), 9.72), Ping, Fail("OPENPLATFORM_DENIED_001", "openplatform.signing.headers_missing", ("headers", "X-Signature")), false, false);
        Bad(legacy, _b.Local(_b.Workday(4), 9.73), Ping, Fail("OPENPLATFORM_VALIDATION_002", "openplatform.signing.nonce_invalid"), false, false);

        // 已下线的 CRM 对接还在用旧 AppKey
        Bad(portal with { Ip = "203.0.113.77", UserAgent = "python-requests/2.31.0" }, _b.Local(_b.Workday(7), 2.4), Ping, Fail("OPENPLATFORM_DENIED_003", "openplatform.signing.access_key_invalid"), false, false, "ak_demoCrmRetired0000000001");
    }

    private DemoAuditClient Client(string appKey, string appName, string algorithm, string ip, string userAgent)
    {
        if (_d.Credentials.GetValueOrDefault(appKey) is { } credential)
        {
            return new DemoAuditClient(appKey, credential.Name, credential.HomeTenantId, credential.UserId, credential.UserName, credential.SignatureAlgorithm, ip, userAgent);
        }

        var owner = A(Admin);
        return new DemoAuditClient(appKey, appName, Demo, owner?.Id, owner?.UserName, algorithm, ip, userAgent);
    }

    // 邮件网关：每个工作日早上发前一天的待办摘要，一次 503 后重试成功、一次超时
    private void MailDigests()
    {
        for (var day = 13; day >= 0; day--)
        {
            if (!_b.IsWorkday(day))
            {
                continue;
            }

            var at = _b.Local(day, 8.5);
            var body = string.Create(CultureInfo.InvariantCulture, $"{{\"template\":\"daily-digest\",\"tenant\":\"{Demo}\",\"date\":\"{at.AddDays(-1):yyyy-MM-dd}\",\"recipients\":{_b.Between(18, 31)}}}");
            if (day == _b.Workday(9))
            {
                _b.At(at, () => _b.Outbound(Platform, null, at, HttpCallClient, "POST", MailGateway, 503, 1210, null, null, body, "{\"error\":\"service_unavailable\",\"retryAfter\":60}"));
                var retry = at.AddMinutes(1.2);
                _b.At(retry, () => _b.Outbound(Platform, null, retry, HttpCallClient, "POST", MailGateway, 200, 342, null, null, body, "{\"accepted\":true}"));
            }
            else if (day == _b.Workday(4))
            {
                _b.At(at, () => _b.Outbound(Platform, null, at, HttpCallClient, "POST", MailGateway, null, 10004, "TaskCanceledException: The request was canceled due to the configured HttpClient.Timeout of 10 seconds elapsing.", null, body, null));
            }
            else
            {
                _b.At(at, () => _b.Outbound(Platform, null, at, HttpCallClient, "POST", MailGateway, 200, _b.Between(180, 460), null, null, body, "{\"accepted\":true}"));
            }
        }
    }
}
