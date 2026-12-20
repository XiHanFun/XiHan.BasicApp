// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Kernel;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;
using static XiHan.BasicApp.Auditing.Seeds.DemoAuditLogBuilder;

namespace XiHan.BasicApp.Auditing.Seeds;

/// <summary>
/// 演示日志的情节：演示租户
/// </summary>
internal sealed partial class DemoAuditLogScenes
{
    private const string UserEntity = "XiHan.BasicApp.Identity.Domain.Entities.SysUser";
    private const string DepartmentEntity = "XiHan.BasicApp.Organization.Domain.Entities.SysDepartment";
    private const string PositionEntity = "XiHan.BasicApp.Organization.Domain.Entities.SysPosition";
    private const string MembershipEntity = "XiHan.BasicApp.Organization.Domain.Entities.SysUserDepartment";
    private const string RoleEntity = "XiHan.BasicApp.Access.Domain.Entities.SysRole";
    private const string TenantEntity = "XiHan.BasicApp.Tenancy.Domain.Entities.SysTenant";
    private const string UserStatusChanged = "basicapp.identity.user-status-changed";
    private const string ReportsRead = "reporting.reports.read";

    /// <summary>
    /// 排演示租户的全部情节
    /// </summary>
    private void DemoStories()
    {
        Lockout();
        Departure();
        TwoFactor();
        StepUpAndImpersonation();
        TenantSwitches();
        PeopleChanges();
        OrganizationChanges();
        RoleChanges();
        ReportCondition();
        Travel();
        OffHoursWork();
        Assistants();
        Approvals();
        Failures();
        Crashes();
    }

    /// <summary>
    /// 排周杰连输密码、被锁定账号的情节
    /// </summary>
    /// <remarks>
    /// 最后一次登录后的那个工作日连输五次密码被锁 15 分钟，管理员随即锁定账号，之后再登录提示账号已锁定
    /// </remarks>
    private void Lockout()
    {
        if (A("zhoujie") is not { } zhoujie || U("zhoujie") is not { LastLoginAt: { } last } user || A(Admin) is not { } admin)
        {
            return;
        }

        // 从最后一次登录的第二天往今天找第一个工作日，找不到就不排
        var finalDay = _b.DaysAgo(last.UtcDateTime);
        var day = Enumerable.Range(0, Math.Max(0, finalDay)).Reverse().FirstOrDefault(_b.IsWorkday, -1);
        if (day < 0)
        {
            return;
        }

        // 前四次提示密码不对，第五次触发 15 分钟的临时锁定
        var start = _b.Local(day, 9.05);
        for (var i = 0; i < 5; i++)
        {
            var at = start.AddSeconds(i * 24);
            var error = i < 4 ? Fail(IdentityErrors.InvalidCredentials, IdentityMessages.InvalidCredentials) : Fail(IdentityErrors.AccountUnavailable, IdentityMessages.LockedOut, ("seconds", 900));
            _b.At(at, () => _b.FailedSignIn(Demo, zhoujie.Ip, zhoujie.UserAgent, at, error, zhoujie.UserName, Demo, zhoujie.Id));
        }

        // 临时锁定期间再试，提示里的剩余时间变短
        var retry = start.AddMinutes(4);
        _b.At(retry, () => _b.FailedSignIn(Demo, zhoujie.Ip, zhoujie.UserAgent, retry, Fail(IdentityErrors.AccountUnavailable, IdentityMessages.LockedOut, ("seconds", 680)), zhoujie.UserName, Demo, zhoujie.Id));

        // 管理员把账号改成锁定；状态变更投递给两个订阅方，CRM 第一次返回 500、五分钟后重试成功
        var locked = start.AddMinutes(22);
        var row = new DemoRow(("user_name", user.UserName), ("display_name", user.DisplayName), ("home_tenant_id", Demo), ("status", UserStatus.Active));
        Change(admin, locked, "users.lock", null, UserEntity, "sys_user", user.Id, DiffKind.Update, row, row.With(("status", UserStatus.Locked)));
        Webhook(locked, UserStatusChanged, $"{{\"userId\":\"{user.Id:D}\",\"userName\":\"{user.UserName}\",\"status\":\"Locked\"}}",
            (ErpHook, 200, null, 86, "{\"received\":true}", 2),
            (CrmHook, 500, null, 312, "{\"error\":\"internal_error\"}", 2.4),
            (CrmHook, 200, null, 140, "{\"ok\":true}", 302));

        // 过后再登录提示账号已锁定；找到的日子不晚于锁定时间就不排这一次
        var later = _b.Local(day > 0 ? _b.Workday(Math.Max(0, day - 1)) : 0, 9.2);
        if (later > locked)
        {
            _b.At(later, () => _b.FailedSignIn(Demo, zhoujie.Ip, zhoujie.UserAgent, later, Fail(IdentityErrors.AccountUnavailable, IdentityMessages.AccountUnavailable, ("status", nameof(UserStatus.Locked))), zhoujie.UserName, Demo, zhoujie.Id));
        }
    }

    /// <summary>
    /// 排林雪离职停用与冯宇输错密码的情节
    /// </summary>
    /// <remarks>
    /// 林雪离职：管理员停用账号，之后两次尝试登录被拒；冯宇从没登录成功过，输错一次密码后由管理员重置
    /// </remarks>
    private void Departure()
    {
        if (A(Admin) is not { } admin)
        {
            return;
        }

        if (A("linxue") is { } linxue && U("linxue") is { } user)
        {
            var disabled = _b.Local(_b.Workday(12), 15.4);
            var row = new DemoRow(("user_name", user.UserName), ("display_name", user.DisplayName), ("home_tenant_id", Demo), ("status", UserStatus.Active));
            Change(admin, disabled, "users.disable", null, UserEntity, "sys_user", user.Id, DiffKind.Update, row, row.With(("status", UserStatus.Disabled)));
            // 停用事件投递给两个订阅方，CRM 第一次超时、重试成功
            Webhook(disabled, UserStatusChanged, $"{{\"userId\":\"{user.Id:D}\",\"userName\":\"{user.UserName}\",\"status\":\"Disabled\"}}",
                (ErpHook, 200, null, 64, "{\"received\":true}", 2),
                (CrmHook, null, "TaskCanceledException: The request was canceled due to the configured HttpClient.Timeout of 10 seconds elapsing.", 10003, null, 2.2),
                (CrmHook, 200, null, 233, "{\"ok\":true}", 315));
            foreach (var (day, hour) in new[] { (_b.Workday(9), 9.3), (_b.Workday(3), 20.6) })
            {
                var at = _b.Local(day, hour);
                _b.At(at, () => _b.FailedSignIn(Demo, "116.228.10.66", IPhone, at, Fail(IdentityErrors.AccountDisabled, IdentityMessages.AccountDisabled), linxue.UserName, Demo, linxue.Id));
            }
        }

        // 这里只排输错密码，管理员重置排在 StepUpAndImpersonation
        if (A("fengyu") is { } fengyu)
        {
            var at = _b.Local(_b.Workday(3), 10.1);
            _b.At(at, () => _b.FailedSignIn(Demo, fengyu.Ip, fengyu.UserAgent, at, Fail(IdentityErrors.InvalidCredentials, IdentityMessages.InvalidCredentials), fengyu.UserName, Demo, fengyu.Id));
        }
    }

    /// <summary>
    /// 排邓辉开启与重置双因素的情节
    /// </summary>
    /// <remarks>
    /// 审计员角色要求双因素，开启后登录都要二次验证；有一次验证码输错，手机换了之后由管理员重置再重新开启
    /// </remarks>
    private void TwoFactor()
    {
        if (A("denghui") is not { } denghui)
        {
            return;
        }

        // 开启分三步：取密钥、验证通过后启用、生成恢复码
        var enabled = TwoFactorEnabledAt;
        _b.At(enabled.AddMinutes(-3), () => _b.Call(denghui, enabled.AddMinutes(-3), "profile.setup-totp"));
        _b.At(enabled, () => _b.Event(_b.Call(denghui, enabled, "profile.enable-two-factor"), LoginEvent.TwoFactorEnable, detail: "Totp"));
        _b.At(enabled.AddMinutes(1), () => _b.Event(_b.Call(denghui, enabled.AddMinutes(1), "profile.generate-recovery-codes"), LoginEvent.RecoveryCodesGenerate));

        // 密码通过后验证码输错一次，改用恢复码才登录成功
        var wrong = _b.Local(_b.Workday(8), 8.75);
        _b.At(wrong, () => _b.Challenge(denghui, wrong));
        _b.At(wrong.AddSeconds(30), () => _b.FailedSignIn(Demo, denghui.Ip, denghui.UserAgent, wrong.AddSeconds(30), Fail(IdentityErrors.TwoFactorCodeInvalid, IdentityMessages.TwoFactorCodeInvalid), denghui.UserName, Demo, denghui.Id, "auth.verify-two-factor"));
        Enter(denghui, wrong.AddSeconds(75), detail: "RecoveryCode");

        // 在会话里激活财务与审计员两个角色
        var activation = _b.Local(_b.Workday(5), 10.5);
        if (Role(DemoRoster.AuditorRole) is { } auditor && Role(DemoRoster.FinanceRole) is { } finance)
        {
            _b.At(activation, () => _b.Event(_b.Call(denghui, activation, "auth.activate-roles"), LoginEvent.RoleActivation, detail: $"{finance.Id:D},{auditor.Id:D}"));
        }

        // 换了手机：管理员先二次确认再重置邓辉的双因素，十几分钟后本人重新开启
        if (A(Admin) is { } admin && A("hejun") is { } hejun)
        {
            var day = _b.Workday(3);
            var stepUp = _b.Local(day, 10.25);
            _b.At(stepUp, () => _b.Event(_b.Call(admin, stepUp, "auth.step-up"), LoginEvent.StepUp, detail: "Password"));
            var reset = stepUp.AddMinutes(1.5);
            _b.At(reset, () => _b.Login(_b.Call(admin, reset, "users.reset-two-factor"), Demo, LoginEvent.TwoFactorReset, denghui.Id, denghui.UserName, null, Demo));
            var again = reset.AddMinutes(14);
            _b.At(again, () => _b.Call(denghui, again, "profile.setup-totp"));
            _b.At(again.AddMinutes(1), () => _b.Event(_b.Call(denghui, again.AddMinutes(1), "profile.enable-two-factor"), LoginEvent.TwoFactorEnable, detail: "Totp"));
            _b.At(again.AddMinutes(2), () => _b.Event(_b.Call(denghui, again.AddMinutes(2), "profile.generate-recovery-codes"), LoginEvent.RecoveryCodesGenerate));

            // 何军试了一下双因素又关掉
            var tried = _b.Local(StoryDay("hejun", 6), 16.2);
            _b.At(tried, () => _b.Call(hejun, tried, "profile.setup-totp"));
            _b.At(tried.AddMinutes(1), () => _b.Event(_b.Call(hejun, tried.AddMinutes(1), "profile.enable-two-factor"), LoginEvent.TwoFactorEnable, detail: "Totp"));
            _b.At(tried.AddMinutes(9), () => _b.Event(_b.Call(hejun, tried.AddMinutes(9), "profile.disable-two-factor"), LoginEvent.TwoFactorDisable));
        }

        // 李娜自己改了密码
        if (A("lina") is { } lina)
        {
            var at = _b.Local(StoryDay("lina", 6), 11.4);
            _b.At(at, () => _b.Event(_b.Call(lina, at, "profile.change-password"), LoginEvent.ChangePassword));
        }
    }

    /// <summary>
    /// 排管理员重置密码与模仿登录的情节
    /// </summary>
    /// <remarks>
    /// 重置密码要求二次确认，确认后重置冯宇的密码，再模仿王芳排查看不到待办的问题
    /// </remarks>
    private void StepUpAndImpersonation()
    {
        if (A(Admin) is not { } admin)
        {
            return;
        }

        var day = _b.Workday(3);
        var start = _b.Local(day, 14.1);
        var stepUpRequired = Fail(SecurityErrors.StepUpRequired, SecurityMessages.StepUpRequired, ("maxAge", 300));
        // 第一次重置被要求二次确认，确认后再做一次才成功
        if (A("fengyu") is { } fengyu)
        {
            Reject(admin, start, "users.reset-password", stepUpRequired, fengyu.Id.ToString("D"));
            _b.At(start.AddMinutes(1), () => _b.Event(_b.Call(admin, start.AddMinutes(1), "auth.step-up"), LoginEvent.StepUp, detail: "Password"));
            _b.At(start.AddMinutes(1.5), () => _b.Call(admin, start.AddMinutes(1.5), "users.reset-password", fengyu.Id.ToString("D")));
        }

        if (A("wangfang") is not { } wangfang)
        {
            return;
        }

        // 模仿用新会话，身份是王芳、地址与客户端仍是管理员的；登录日志带上发起的管理员
        var begin = start.AddMinutes(3);
        var target = new DemoAuditActor(wangfang.Id, wangfang.UserName, Demo, admin.Ip, admin.UserAgent);
        _b.At(begin, () =>
        {
            var call = _b.Call(admin, begin, "impersonation.start");
            target.SessionId = _b.NewId();
            _b.Login(call, Demo, LoginEvent.ImpersonationStart, wangfang.Id, wangfang.UserName, target.SessionId, Demo, detail: admin.UserName, impersonatorUserId: admin.Id);
        });
        // 以王芳的身份依次看工作台、待办与流程
        var at = begin.AddSeconds(2);
        foreach (var op in new[] { "auth.me", "auth.permissions", "workbench.widgets", "tasks.list", "approvals.list-started", "workflow-instances.list" })
        {
            var t = at;
            _b.At(t, () => _b.Call(target, t, op));
            at = at.AddSeconds(_b.Between(20, 90));
        }

        // 看完结束模仿
        var stop = at.AddMinutes(2);
        _b.At(stop, () => _b.Login(_b.Call(target, stop, "impersonation.stop"), Demo, LoginEvent.ImpersonationStop, wangfang.Id, wangfang.UserName, target.SessionId, Demo, impersonatorUserId: admin.Id));
    }

    /// <summary>
    /// 排跨租户成员切换租户的情节
    /// </summary>
    /// <remarks>
    /// 研发中心经理是示例科技的跨租户成员：切过去看了一会儿再切回；宋涛在零售集团的成员资格已过期、租户也已暂停，切换被拒
    /// </remarks>
    private void TenantSwitches()
    {
        if (A("manager") is { } manager)
        {
            var at = _b.Local(_b.Workday(4), 15.1);
            _b.At(at, () =>
            {
                // 切换请求还算在演示租户；成功之后所在一侧改成示例科技，后面的调用都落在那边
                var call = _b.Call(manager, at, "auth.switch-tenant");
                manager.Side = "sample-tech";
                _b.Login(call, "sample-tech", LoginEvent.SwitchTenant, manager.Id, manager.UserName, manager.SessionId, Demo, detail: Demo);
            });
            var t = at.AddSeconds(2);
            foreach (var op in new[] { "auth.me", "auth.permissions", "workbench.widgets", "inbox.list", "approvals.list-started" })
            {
                var c = t;
                _b.At(c, () => _b.Call(manager, c, op));
                t = t.AddMinutes(_b.Between(1, 4));
            }

            // 切回演示租户，前端重新加载壳层
            var back = t.AddMinutes(3);
            _b.At(back, () =>
            {
                var call = _b.Call(manager, back, "auth.switch-tenant");
                manager.Side = Demo;
                _b.Login(call, Demo, LoginEvent.SwitchTenant, manager.Id, manager.UserName, manager.SessionId, Demo, detail: "sample-tech");
            });
            Shell(manager, back.AddSeconds(2));
        }

        // 切换被拒：登录日志记一次失败，仍留在演示租户
        if (A("songtao") is { } songtao)
        {
            var at = _b.Local(_b.Workday(2), 16.4);
            _b.At(at, () => _b.Login(_b.Call(songtao, at, "auth.switch-tenant", error: Fail(IdentityErrors.TenantUnavailable, IdentityMessages.TenantUnavailable, ("tenantId", "retail"))), Demo, LoginEvent.SwitchTenant, songtao.Id, songtao.UserName, songtao.SessionId, Demo, Fail(IdentityErrors.TenantUnavailable, IdentityMessages.TenantUnavailable, ("tenantId", "retail")), "retail"));
        }
    }

    /// <summary>
    /// 排人事维护与本人修改资料的情节
    /// </summary>
    /// <remarks>
    /// 改联系方式与显示名、建错账号后删除、临时兼岗；本人在个人中心改资料
    /// </remarks>
    private void PeopleChanges()
    {
        if (A(Admin) is not { } admin || A("hr") is not { } hr || A("yangqing") is not { } yangqing)
        {
            return;
        }

        // 人事与管理员替别人改资料
        var edits = new (DemoAuditActor Actor, string UserName, int Day, double Hour, string Column)[]
        {
            (hr, "lead", 13, 10.4, "phone_number"),
            (hr, "maxiaoyu", 12, 11.1, "email"),
            (admin, "wangfang", 11, 9.8, "phone_number"),
            (admin, "lina", 10, 15.2, "email"),
            (yangqing, "caixin", 10, 16.1, "real_name"),
            (admin, "zhengkai", 9, 10.7, "display_name"),
            (admin, "sunhao", 8, 11.3, "phone_number"),
            (admin, "wuting", 7, 14.6, "gender"),
            (admin, "luoqian", 7, 15.5, "email"),
            (admin, "yuhang", 6, 9.9, "display_name"),
            (admin, "tangmin", 5, 10.8, "phone_number"),
            (admin, "guoqiang", 4, 16.3, "email"),
            (admin, "hanbing", 4, 16.9, "phone_number"),
            (admin, "xiaoyan", 2, 11.6, "email"),
            (admin, "pengfei", 9, 14.2, "phone_number"),
            (admin, "hejun", 1, 10.2, "display_name"),
        };
        foreach (var (actor, userName, day, hour, column) in edits)
        {
            if (U(userName) is not { } user)
            {
                continue;
            }

            var (before, after) = UserColumn(user, column);
            Change(actor, _b.Local(_b.Workday(day), hour), "users.update", user.Id.ToString("D"), UserEntity, "sys_user", user.Id, DiffKind.Update, before, after);
        }

        // 本人在个人中心改资料
        var selfEdits = new (string UserName, int Day, double Hour, string Column)[]
        {
            ("zhangwei", 12, 17.2, "display_name"), ("liuyang", 11, 13.6, "gender"), ("chenjing", 9, 17.4, "phone_number"), ("huangli", 8, 12.9, "email"),
            ("songtao", 6, 13.3, "display_name"), ("jiangbo", 5, 17.1, "phone_number"), ("manager", 3, 13.8, "email"), ("yangqing", 2, 12.4, "gender"),
            ("lead", 10, 13.1, "display_name"), ("wangfang", 8, 17.3, "email"), ("xuming", 11, 12.7, "email"), ("caixin", 7, 13.2, "gender"), ("tangmin", 4, 17.4, "email"),
        };
        foreach (var (userName, day, hour, column) in selfEdits)
        {
            if (A(userName) is not { } actor || U(userName) is not { } user)
            {
                continue;
            }

            var (before, after) = UserColumn(user, column);
            Change(actor, _b.Local(_b.Workday(day), hour), "profile.update", null, UserEntity, "sys_user", user.Id, DiffKind.Update, before, after);
        }

        // 建错的账号：第二天删除（软删除记为修改）
        var temp = _b.NewId();
        var created = _b.Local(_b.Workday(11), 14.3);
        var row = new DemoRow(("user_name", "temp.reviewer"), ("display_name", "临时评审"), ("email", "temp.reviewer@demo.example.com"), ("home_tenant_id", Demo), ("status", UserStatus.Active), ("is_system_account", false), ("is_deleted", false));
        Change(hr, created, "users.create", null, UserEntity, "sys_user", temp, DiffKind.Insert, null, row);
        Webhook(created, "basicapp.identity.user-created", $"{{\"userId\":\"{temp:D}\",\"userName\":\"temp.reviewer\"}}",
            (ErpHook, 202, null, 92, "{\"accepted\":true}", 2),
            (CrmHook, 410, null, 58, "{\"error\":\"endpoint_removed\"}", 2.3));
        // 又用同一个登录名建了一次，提示已被占用
        Reject(hr, created.AddMinutes(2), "users.create", Fail(IdentityErrors.UserNameTaken, IdentityMessages.UserNameTaken, ("userName", "temp.reviewer"), ("tenant", Demo)));
        var deleted = _b.Local(_b.Workday(10), 9.6);
        var gone = row.With(("is_deleted", true), ("deleted_at", Iso(deleted)), ("deleted_by", admin.Id));
        Change(admin, deleted, "users.delete", null, UserEntity, "sys_user", temp, DiffKind.Update, row, gone);

        // 临时兼岗：李娜去产品部支援两周，结束后删掉这条任职
        foreach (var (userName, department, position, from, to) in new[] { ("lina", "product", "designer", 9, 4), ("zhengkai", "mkt", "specialist", 8, 2) })
        {
            if (U(userName) is not { } user || Department(department) is not { } dept || Position(position) is not { } job)
            {
                continue;
            }

            var membership = _b.NewId();
            var add = _b.Local(_b.Workday(from), 10.9);
            var assigned = new DemoRow(("user_id", user.Id), ("department_id", dept.Id), ("position_id", job.Id), ("is_primary", false), ("remark", "临时支援"), ("is_deleted", false));
            Change(hr, add, "memberships.create", null, MembershipEntity, "sys_user_department", membership, DiffKind.Insert, null, assigned);
            Webhook(add, "basicapp.organization.membership-changed", $"{{\"userId\":\"{user.Id:D}\",\"departmentId\":\"{dept.Id:D}\",\"change\":\"added\"}}",
                (ErpHook, 200, null, 71, "{\"received\":true}", 2),
                (CrmHook, 404, null, 44, "<html><body><h1>404 Not Found</h1></body></html>", 2.2));
            var remove = _b.Local(_b.Workday(to), 17.3);
            Change(admin, remove, "memberships.delete", null, MembershipEntity, "sys_user_department", membership, DiffKind.Update, assigned, assigned.With(("is_deleted", true), ("deleted_at", Iso(remove)), ("deleted_by", admin.Id)));
            Webhook(remove, "basicapp.organization.membership-changed", $"{{\"userId\":\"{user.Id:D}\",\"departmentId\":\"{dept.Id:D}\",\"change\":\"removed\"}}",
                (ErpHook, 200, null, 66, "{\"received\":true}", 2));
        }
    }

    /// <summary>
    /// 造出某一列改前改后的两行
    /// </summary>
    /// <remarks>
    /// 改后是账号上现在的值，改前的值是编的
    /// </remarks>
    /// <param name="user">账号</param>
    /// <param name="column">改哪一列</param>
    /// <returns>改前与改后的行</returns>
    private (DemoRow Before, DemoRow After) UserColumn(SysUser user, string column)
    {
        object? current = column switch
        {
            "phone_number" => user.PhoneNumber,
            "email" => user.Email,
            "display_name" => user.DisplayName,
            "real_name" => user.RealName,
            "gender" => user.Gender,
            _ => null,
        };
        object? previous = column switch
        {
            "phone_number" => "1390013" + _b.Between(1000, 9999).ToString(System.Globalization.CultureInfo.InvariantCulture),
            "email" => user.UserName + "@old-mail.example.com",
            "display_name" => user.DisplayName + "（新）",
            "real_name" => null,
            "gender" => UserGender.Unknown,
            _ => null,
        };
        // 编的旧值碰巧与现在的一样就换一个，否则看不出改了什么
        if (Equals(previous, current))
        {
            previous = column == "gender" ? UserGender.Male : string.Empty;
        }

        var row = new DemoRow(("user_name", user.UserName), ("display_name", user.DisplayName), ("home_tenant_id", user.HomeTenantId));
        return (row.With((column, previous)), row.With((column, current)));
    }

    /// <summary>
    /// 排部门与职位调整的情节
    /// </summary>
    /// <remarks>
    /// 调整部门负责人、名称与排序，撤并信息中心、停用外包顾问职位；几次没成功的调整
    /// </remarks>
    private void OrganizationChanges()
    {
        if (A(Admin) is not { } admin)
        {
            return;
        }

        // 后端组换负责人
        if (Department("rd-be") is { } backend && U("lead") is { } lead && U("liuyang") is { } liuyang)
        {
            var row = new DemoRow(("code", backend.Code), ("name", backend.Name), ("parent_id", backend.ParentId));
            Change(admin, _b.Local(_b.Workday(13), 15.6), "departments.update", backend.Id.ToString("D"), DepartmentEntity, "sys_department", backend.Id, DiffKind.Update, row.With(("leader_user_id", lead.Id)), row.With(("leader_user_id", liuyang.Id)));
        }

        // 改名称与排序：改前是编的旧值，改后是部门现在的值
        foreach (var (code, day, hour, before) in new[] { ("mkt-south", 12, 10.2, ("name", (object?)"华南区")), ("product", 9, 16.7, ("order", (object?)25)), ("rd-qa", 6, 11.9, ("name", (object?)"质量保障组")) })
        {
            if (Department(code) is not { } dept)
            {
                continue;
            }

            var row = new DemoRow(("code", dept.Code), ("name", dept.Name), ("parent_id", dept.ParentId), ("order", dept.Order), ("status", dept.IsActive ? 0 : 1));
            Change(admin, _b.Local(_b.Workday(day), hour), "departments.update", dept.Id.ToString("D"), DepartmentEntity, "sys_department", dept.Id, DiffKind.Update, row.With(before), row);
        }

        // 撤并信息中心：改名并停用，接着想删除，因为还有子部门或成员被拒
        if (Department("it-legacy") is { } legacy)
        {
            var row = new DemoRow(("code", legacy.Code), ("name", legacy.Name), ("parent_id", legacy.ParentId), ("status", legacy.IsActive ? 0 : 1));
            var at = _b.Local(_b.Workday(11), 11.4);
            Change(admin, at, "departments.update", legacy.Id.ToString("D"), DepartmentEntity, "sys_department", legacy.Id, DiffKind.Update, row.With(("name", "信息中心"), ("status", 0)), row);
            Reject(admin, at.AddMinutes(6), "departments.delete", Fail("ORGANIZATION_CONFLICT_002", "organization.department.in_use", ("name", legacy.Name)));
        }

        // 没成功的两次：移动部门会绕成环、部门编码重复
        if (Department("rd") is { } rd)
        {
            Reject(admin, _b.Local(_b.Workday(8), 15.3), "departments.move", Fail("ORGANIZATION_VALIDATION_002", "organization.department.cyclic_move", ("name", rd.Name)), rd.Id.ToString("D"));
            Reject(admin, _b.Local(_b.Workday(8), 15.5), "departments.create", Fail("ORGANIZATION_CONFLICT_001", "organization.department.code_taken", ("code", "rd-qa")));
        }

        // 职位同样，改后是现在的值；职位清单不带排序与启停，从名册取
        foreach (var (code, day, hour, before) in new[] { ("consultant", 10, 9.7, ("status", (object?)0)), ("intern", 7, 10.3, ("name", (object?)"实习")), ("designer", 5, 15.8, ("order", (object?)21)) })
        {
            if (Position(code) is not { } position)
            {
                continue;
            }

            var active = DemoRoster.Positions.FirstOrDefault(p => p.Code == code)?.Active ?? true;
            var row = new DemoRow(("code", position.Code), ("name", position.Name), ("order", DemoRoster.Positions.FirstOrDefault(p => p.Code == code)?.Order ?? 0), ("status", active ? 0 : 1));
            Change(admin, _b.Local(_b.Workday(day), hour), "positions.update", position.Id.ToString("D"), PositionEntity, "sys_position", position.Id, DiffKind.Update, row.With(before), row);
        }
    }

    /// <summary>
    /// 排两周内的授权变化
    /// </summary>
    /// <remarks>
    /// 按演示角色的现状倒推出这两周的授予、指派、继承、限时指派、数据范围、委托、个人授予与字段安全
    /// </remarks>
    private void RoleChanges()
    {
        if (A(Admin) is not { } admin)
        {
            return;
        }

        var employee = Role(DemoRoster.EmployeeRole);
        var manager = Role(DemoRoster.DepartmentManagerRole);
        var hrRole = Role(DemoRoster.HrSpecialistRole);
        var finance = Role(DemoRoster.FinanceRole);
        var sales = Role(DemoRoster.SalesRole);
        var auditor = Role(DemoRoster.AuditorRole);
        var intern = Role(DemoRoster.InternRole);

        // 排一次给角色授予或撤销权限；没有这个角色就跳过
        void Grant(RoleOption? role, int day, double hour, string operationId, PermissionChangeType type, params string[] permissions)
        {
            if (role is null)
            {
                return;
            }

            var at = _b.Local(_b.Workday(day), hour);
            _b.At(at, () => _b.Change(_b.Call(admin, at, operationId, role.Id.ToString("D")), type, role.Id, role.Name, permissions: permissions));
        }

        // 排一次把角色指派给用户或取消指派；没有这个角色或用户就跳过
        void Assign(RoleOption? role, string userName, int day, double hour, bool assign = true)
        {
            if (role is null || U(userName) is not { } user)
            {
                return;
            }

            var at = _b.Local(_b.Workday(day), hour);
            _b.At(at, () => _b.Change(_b.Call(admin, at, assign ? "roles.assign" : "roles.unassign", role.Id.ToString("D")), assign ? PermissionChangeType.RoleAssign : PermissionChangeType.RoleUnassign, role.Id, role.Name, user.Id, user.UserName));
        }

        Grant(finance, 13, 10.1, "roles.grant", PermissionChangeType.RoleGrant, ReportsRead, "printing.print-templates.read");
        Grant(auditor, 12, 9.4, "roles.grant", PermissionChangeType.RoleGrant, "auditing.condition-hits.read", "auditing.open-api-logs.read");
        Grant(sales, 11, 16.5, "roles.revoke", PermissionChangeType.RoleRevoke, "files.files.read");
        Grant(sales, 11, 16.6, "roles.grant", PermissionChangeType.RoleGrant, "notification.notifications.read");
        Assign(finance, "denghui", 13, 10.3);
        Assign(auditor, "denghui", 13, 10.4);
        Assign(sales, "songtao", 9, 11.2);
        Assign(auditor, "pengfei", 8, 9.9, assign: false);

        // 部门经理角色继承员工角色
        if (manager is not null && employee is not null)
        {
            var at = _b.Local(_b.Workday(12), 14.2);
            _b.At(at, () => _b.Change(_b.Call(admin, at, "roles.set-parents", manager.Id.ToString("D")), PermissionChangeType.RoleInheritance, manager.Id, manager.Name, detail: $"add:[{employee.Code}] remove:[]"));
        }

        // 人事专员的数据范围从本部门及下级改成自定义，数据变更与权限变更挂在同一次调用上
        if (hrRole is not null)
        {
            var at = _b.Local(_b.Workday(10), 11.8);
            var row = new DemoRow(("owner_tenant_id", Demo), ("code", hrRole.Code), ("name", hrRole.Name), ("status", 0));
            _b.At(at, () =>
            {
                var call = _b.Call(admin, at, "roles.update", hrRole.Id.ToString("D"));
                _b.Diff(call, DiffKind.Update, RoleEntity, "sys_role", hrRole.Id, row.With(("data_scope", 2)), row.With(("data_scope", 4)));
                _b.Change(call, PermissionChangeType.RoleDataScope, hrRole.Id, hrRole.Name, detail: "DepartmentAndChildren -> Custom (2)");
            });
        }

        // 审计员角色改成必须开双因素，实习生角色停用
        foreach (var (role, day, hour, column, before, after) in new[] { (auditor, 12, 9.5, "require_two_factor", (object)false, (object)true), (intern, 9, 17.1, "status", 0, 1) })
        {
            if (role is null)
            {
                continue;
            }

            var row = new DemoRow(("owner_tenant_id", Demo), ("code", role.Code), ("name", role.Name));
            Change(admin, _b.Local(_b.Workday(day), hour), "roles.update", role.Id.ToString("D"), RoleEntity, "sys_role", role.Id, DiffKind.Update, row.With((column, before)), row.With((column, after)));
        }

        // 限时指派：实习生角色在实习期内有效；审计员给徐明临时开过一次
        var now = new DateTimeOffset(_b.Now);
        foreach (var (role, userName, day, from, to) in new[] { (intern, "zhaolei", 12, now.AddDays(-45), now.AddDays(45)), (auditor, "xuming", 13, now.AddDays(-20), now.AddDays(-3)) })
        {
            if (role is null || U(userName) is not { } user)
            {
                continue;
            }

            var at = _b.Local(_b.Workday(day), 16.2);
            _b.At(at, () => _b.Change(_b.Call(admin, at, "roles.update-member", role.Id.ToString("D")), PermissionChangeType.RoleAssignmentWindow, role.Id, role.Name, user.Id, user.UserName, detail: $"{Iso(from)} -> {Iso(to)}"));
        }

        // 临时评审角色：建了没用上，三天后删除
        var temp = _b.NewId();
        var tempRow = new DemoRow(("owner_tenant_id", Demo), ("code", "temp_reviewer"), ("name", "临时评审"), ("data_scope", 0), ("status", 0), ("is_built_in", false), ("is_deleted", false));
        Change(admin, _b.Local(_b.Workday(13), 16.8), "roles.create", null, RoleEntity, "sys_role", temp, DiffKind.Insert, null, tempRow);
        Reject(admin, _b.Local(_b.Workday(13), 16.9), "roles.create", Fail("ACCESS_CONFLICT_001", "access.role.code_taken", ("code", DemoRoster.FinanceRole)));
        var removed = _b.Local(_b.Workday(10), 17.4);
        Change(admin, removed, "roles.delete", null, RoleEntity, "sys_role", temp, DiffKind.Update, tempRow, tempRow.With(("is_deleted", true), ("deleted_at", Iso(removed)), ("deleted_by", admin.Id)),
            call => _b.Change(call, PermissionChangeType.RoleDelete, temp, "临时评审"));

        // 个人授予：给李娜临时开报表查看，评审结束收回；赵磊实习期间禁止发消息，转正前解除
        void UserGrant(string userName, int day, double hour, string operationId, PermissionChangeType type, string permission)
        {
            if (U(userName) is not { } user)
            {
                return;
            }

            var at = _b.Local(_b.Workday(day), hour);
            _b.At(at, () => _b.Change(_b.Call(admin, at, operationId), type, targetUserId: user.Id, targetUserName: user.UserName, permissions: [permission]));
        }

        UserGrant("lina", 9, 9.6, "user-grants.grant", PermissionChangeType.UserGrant, ReportsRead);
        UserGrant("lina", 5, 17.6, "user-grants.revoke", PermissionChangeType.UserRevoke, ReportsRead);
        UserGrant("zhaolei", 7, 10.6, "user-grants.deny", PermissionChangeType.UserDeny, "chat.chat-messages.send");
        UserGrant("zhaolei", 3, 15.2, "user-grants.revoke", PermissionChangeType.UserRevoke, "chat.chat-messages.send");

        // 委托：邓辉休假期间把审计员角色委托给肖燕，提前回来后撤销
        if (auditor is not null && U("denghui") is { } delegator && U("xiaoyan") is { } delegatee)
        {
            var delegation = _b.NewId();
            var until = now.AddDays(4);
            var created = _b.Local(_b.Workday(8), 17.5);
            _b.At(created, () => _b.Change(_b.Call(admin, created, "delegations.create"), PermissionChangeType.Delegation, auditor.Id, targetUserId: delegatee.Id, targetUserName: delegatee.UserName, detail: $"create from:{delegator.Id} role:{auditor.Id} until:{Iso(until)}"));
            var revoked = _b.Local(_b.Workday(4), 9.4);
            _b.At(revoked, () => _b.Change(_b.Call(admin, revoked, "delegations.revoke", delegation.ToString("D")), PermissionChangeType.Delegation, auditor.Id, targetUserId: delegatee.Id, targetUserName: delegatee.UserName, detail: $"revoke from:{delegator.Id} role:{auditor.Id} until:{Iso(until)}"));
        }

        // 字段安全：普通员工看用户手机号打码，试了几天后撤掉
        if (employee is not null)
        {
            foreach (var (action, day, hour) in new[] { ("create", 6, 10.1), ("delete", 2, 16.4) })
            {
                var at = _b.Local(_b.Workday(day), hour);
                _b.At(at, () => _b.Change(_b.Call(admin, at, "field-security." + action), PermissionChangeType.FieldSecurity, employee.Id, detail: $"{action} identity.users.phoneNumber PartialMask Role:{employee.Id}"));
            }
        }
    }

    /// <summary>
    /// 排报表浏览按时段限制的情节
    /// </summary>
    /// <remarks>
    /// 财务角色的报表浏览限定 9–18 点，期间晚上加班的财务被拦下，几天后撤掉条件
    /// </remarks>
    private void ReportCondition()
    {
        if (A(Admin) is not { } admin || Role(DemoRoster.FinanceRole) is not { } finance)
        {
            return;
        }

        const string Detail = "{0} Grant group:1 environment.hour Between 9,18 Active";
        var created = _b.Local(_b.Workday(9), 11.1);
        _b.At(created, () => _b.Change(_b.Call(admin, created, "permission-conditions.create"), PermissionChangeType.ConditionChange, finance.Id, finance.Name, permissions: [ReportsRead], detail: string.Format(System.Globalization.CultureInfo.InvariantCulture, Detail, "create")));
        // 条件生效期间，傍晚之后来看报表的都被拒，并各记一条拦截的条件命中
        var denied = Fail(AccessDeniedConditionCode, "access.condition.not_met", ("permission", ReportsRead));
        foreach (var (userName, preferred, hour) in new[] { ("xiaoyan", 8, 19.1), ("pengfei", 8, 19.4), ("xiaoyan", 7, 19.6), ("pengfei", 9, 19.25) })
        {
            if (A(userName) is not { } actor)
            {
                continue;
            }

            var at = _b.Local(StoryDay(userName, preferred), hour);
            _b.At(at, () => _b.Hit(_b.Call(actor, at, "reports.list", error: denied), ConditionHitSource.PermissionCondition, ReportsRead, null, ConditionHitAction.Deny, ConditionHitPhase.Authorization, true, [ReportsRead]));
        }

        // 撤掉条件，同样记一条权限变更
        var removed = _b.Local(_b.Workday(5), 9.8);
        _b.At(removed, () => _b.Change(_b.Call(admin, removed, "permission-conditions.delete"), PermissionChangeType.ConditionChange, finance.Id, finance.Name, permissions: [ReportsRead], detail: string.Format(System.Globalization.CultureInfo.InvariantCulture, Detail, "delete")));
    }

    private const string AccessDeniedConditionCode = "ACCESS_DENIED_003";

    /// <summary>
    /// 排出差时在境外用手机登录的情节
    /// </summary>
    /// <remarks>
    /// 宋涛在东京、韩冰在新加坡用手机登录办事，境外地址按地址库命中境外访问策略
    /// </remarks>
    private void Travel()
    {
        foreach (var (userName, preferred, ip) in new[] { ("songtao", 6, "52.68.33.120"), ("hanbing", 4, "13.250.18.9") })
        {
            if (A(userName) is not { } actor)
            {
                continue;
            }

            var day = StoryDay(userName, preferred);
            // 登录前换成境外地址与手机，晚上换回原来的；换地址也排进日程，别的时段才不受影响
            var office = (actor.Ip, actor.UserAgent);
            var start = _b.Local(day, 10.2);
            _b.At(start.AddMinutes(-1), () => (actor.Ip, actor.UserAgent) = (ip, IPhone));
            var next = Enter(actor, start);
            Routine(actor, next, ["reports.browse", "form-templates.list", "chat-messages.history", "approvals.list-started"], ["chat-messages.send"], 3);
            var back = _b.Local(day, 18.9);
            _b.At(back, () => (actor.Ip, actor.UserAgent) = office);
        }
    }

    /// <summary>
    /// 排深夜与周末访问的情节
    /// </summary>
    /// <remarks>
    /// 运维经理夜里处理故障、财务总监周六上来查日志
    /// </remarks>
    private void OffHoursWork()
    {
        if (A("jiangbo") is { } jiangbo)
        {
            // 夜里访问令牌已过期，先续签再查日志
            var at = _b.Local(_b.Workday(5), 23.2);
            _b.At(at, () =>
            {
                _b.Expired(jiangbo, at);
                _b.Refresh(jiangbo, at.AddSeconds(1));
            });
            Routine(jiangbo, at.AddMinutes(1), ["operation-logs.list", "login-logs.list"], ["chat-messages.send"], 2);
        }

        if (A("denghui") is { } denghui)
        {
            // 找最近两周里的一个周六，同样先续签再查日志
            var saturday = Enumerable.Range(1, 12).FirstOrDefault(d => !_b.IsWorkday(d) && _b.Local(d, 12).DayOfWeek == DayOfWeek.Saturday, -1);
            if (saturday > 0)
            {
                var at = _b.Local(saturday, 10.4);
                _b.At(at, () =>
                {
                    _b.Expired(denghui, at);
                    _b.Refresh(denghui, at.AddSeconds(1));
                });
                Routine(denghui, at.AddMinutes(1), ["access-logs.list", "exception-logs.list"], [], 2);
            }
        }

        // 孙浩的刷新令牌被重复使用：会话随即作废，他重新登录
        if (A("sunhao") is { } sunhao)
        {
            var at = _b.Local(_b.Workday(4), 9.1);
            _b.At(at, () => _b.Refresh(sunhao, at, Fail(IdentityErrors.SessionInvalid, IdentityMessages.SessionInvalid), "RefreshTokenReused"));
            Routine(sunhao, Enter(sunhao, at.AddMinutes(1)), _employeeReads, [], 2);
        }
    }

    /// <summary>
    /// 排聊天里 AI 助手调用模型服务的情节
    /// </summary>
    /// <remarks>
    /// 限流与服务端错误时重试，有一次网关返回 HTML 导致解析失败
    /// </remarks>
    private void Assistants()
    {
        var cases = new (string UserName, int Day, double Hour, (int? Status, string? Error, long Ms)[] Attempts)[]
        {
            ("wangfang", 12, 10.6, [(200, null, 2380)]),
            ("sunhao", 11, 15.1, [(429, null, 120), (200, null, 2810)]),
            ("zhangwei", 7, 16.4, [(500, null, 830), (200, null, 2210)]),
            ("liuyang", 2, 10.9, [(null, "TaskCanceledException: The request was canceled due to the configured HttpClient.Timeout of 30 seconds elapsing.", 30004), (200, null, 2650)]),
        };
        foreach (var (userName, preferred, hour, attempts) in cases)
        {
            if (A(userName) is not { } actor)
            {
                continue;
            }

            var at = _b.Local(StoryDay(userName, preferred), hour);
            _b.At(at, () =>
            {
                // 一次回复里的几次模型调用都挂在这次调用的 trace-id 上，总耗时把每次都算进去
                var total = attempts.Sum(static a => a.Ms) + 40;
                var call = _b.Call(actor, at, "chat-messages.reply-assistant", durationMs: total);
                var t = at.AddMilliseconds(20);
                foreach (var (status, error, ms) in attempts)
                {
                    _b.Outbound(Demo, call, t, AiClient, "POST", LlmEndpoint, status, ms, error, null, LlmRequest, LlmResponse(status));
                    t = t.AddMilliseconds(ms + 500);
                }
            });
        }

        // 网关返回 502 的 HTML 页：当成 JSON 解析失败，这次回复以未处理异常结束
        if (A("sunhao") is { } sunhao)
        {
            var at = _b.Local(StoryDay("sunhao", 6), 17.2);
            _b.At(at, () =>
            {
                var call = _b.Call(sunhao, at, "chat-messages.reply-assistant", error: Unexpected, durationMs: 1260);
                _b.Outbound(Demo, call, at.AddMilliseconds(20), AiClient, "POST", LlmEndpoint, 502, 1180, null, null, LlmRequest, "<html><head><title>502 Bad Gateway</title></head><body><center><h1>502 Bad Gateway</h1></center></body></html>");
                _b.Crash(call, "System.Text.Json.JsonException", "'<' is an invalid start of a value. Path: $ | LineNumber: 0 | BytePositionInLine: 0.", "System.Text.Json",
                    "System.Text.Json.ThrowHelper.ReThrowWithPath(ReadStack& state, JsonReaderException ex)",
                    "System.Text.Json.Serialization.JsonConverter`1.ReadCore(Utf8JsonReader& reader, JsonSerializerOptions options, ReadStack& state)",
                    "XiHan.BasicApp.Chat.Domain.Services.ChatAssistantReplier.ReplyAsync(ReplyAssistantRequest request, InvocationContext context)");
            });
        }
    }

    private const string LlmRequest = "{\"model\":\"gpt-4o-mini\",\"stream\":false,\"messages\":[{\"role\":\"system\",\"content\":\"你是企业内部助手\"},{\"role\":\"user\",\"content\":\"帮我总结一下本周的项目进度\"}]}";

    /// <summary>
    /// 模型服务按状态码返回的正文
    /// </summary>
    /// <param name="status">状态码；没拿到响应为空</param>
    /// <returns>响应正文；没有为空</returns>
    private static string? LlmResponse(int? status) => status switch
    {
        200 => "{\"id\":\"chatcmpl-demo\",\"object\":\"chat.completion\",\"choices\":[{\"index\":0,\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":412,\"completion_tokens\":186}}",
        429 => "{\"error\":{\"type\":\"rate_limit_exceeded\",\"message\":\"Rate limit reached for requests\"}}",
        500 => "{\"error\":{\"type\":\"server_error\",\"message\":\"The server had an error while processing your request.\"}}",
        _ => null,
    };

    /// <summary>
    /// 排经理处理待办的情节
    /// </summary>
    /// <remarks>
    /// 审批完成的事件投递给 ERP
    /// </remarks>
    private void Approvals()
    {
        var cases = new (string UserName, int Day, double Hour, (int? Status, string? Error, long Ms, double After)[] Attempts)[]
        {
            ("zhangwei", 11, 10.2, [(200, null, 77, 2)]),
            ("liuyang", 8, 16.1, [(502, null, 3020, 2), (200, null, 96, 305)]),
            ("songtao", 5, 11.7, [(null, "HttpRequestException: Connection refused (hooks.erp.example.com:443)", 21, 2), (200, null, 88, 310)]),
            ("chenjing", 1, 9.8, [(401, null, 35, 2)]),
        };
        foreach (var (userName, preferred, hour, attempts) in cases)
        {
            if (A(userName) is not { } actor)
            {
                continue;
            }

            // 先看待办，一分钟后批准，再按上面列的各次尝试投递事件
            var at = _b.Local(StoryDay(userName, preferred), hour);
            _b.At(at, () => _b.Call(actor, at, "tasks.list"));
            _b.At(at.AddMinutes(1), () => _b.Call(actor, at.AddMinutes(1), "tasks.approve"));
            Webhook(at.AddMinutes(1), "basicapp.workflow.approval-completed", $"{{\"approverId\":\"{actor.Id:D}\",\"outcome\":\"Approved\"}}",
                [.. attempts.Select(a => (ErpHook, a.Status, a.Error, a.Ms, a.Status is >= 200 and < 300 ? "{\"received\":true}" : a.Status is null ? null : "{\"error\":\"rejected\"}", a.After))]);
        }
    }

    /// <summary>
    /// 排各种没成功的调用
    /// </summary>
    /// <remarks>
    /// 没有权限、找不到、校验不过、超时、中途取消、限流
    /// </remarks>
    private void Failures()
    {
        // 在这个人还有登录的日子里排一次失败的调用；没有这个人就跳过
        void Try(string userName, int preferred, double hour, string operationId, Error error, string? routeId = null, long? ms = null)
        {
            if (A(userName) is { } actor)
            {
                Reject(actor, _b.Local(StoryDay(userName, preferred), hour), operationId, error, routeId, ms);
            }
        }

        // 缺少某个权限码的失败
        Error Missing(string permission) => Fail(SecurityErrors.PermissionMissing, SecurityMessages.PermissionMissing, ("permission", permission));
        Try("lina", 11, 10.3, "users.list", Missing("identity.users.read"));
        Try("zhaolei", 10, 14.8, "roles.list", Missing("access.roles.read"));
        Try("tangmin", 9, 11.6, "access-logs.list", Missing("auditing.access-logs.read"));
        Try("zhengkai", 8, 15.9, "users.update", Missing("identity.users.update"), U("zhengkai")?.Id.ToString("D"));
        Try("wuting", 6, 10.4, "departments.update", Missing("organization.departments.update"), Department("rd-be")?.Id.ToString("D"));
        Try("caixin", 5, 16.6, "export-tasks.submit", Fail(KernelErrors.SchemaViolation, KernelMessages.SchemaViolation, ("id", "export-tasks.submit"), ("reason", "$.format: value 'pdf2' is not one of [xlsx, csv]")));
        Try("hr", 12, 15.7, "users.update", Fail(KernelErrors.SchemaViolation, KernelMessages.SchemaViolation, ("id", "users.update"), ("reason", "$.email: 'caixin@demo' is not a valid email address")), U("caixin")?.Id.ToString("D"));
        Try("yangqing", 7, 11.5, "users.get", Fail(IdentityErrors.UserNotFound, IdentityMessages.UserNotFound, ("id", "0c6f1b2e-4d1a-4f0e-9a51-2f9b7c3d8e10")), "0c6f1b2e-4d1a-4f0e-9a51-2f9b7c3d8e10");
        Try("admin", 4, 9.6, "users.get", Fail(IdentityErrors.UserNotFound, IdentityMessages.UserNotFound, ("id", "3d0e7a94-61b5-4c0b-8f2a-9e5d41c7a2b3")), "3d0e7a94-61b5-4c0b-8f2a-9e5d41c7a2b3");
        Try("denghui", 10, 17.3, "reports.browse", Fail(KernelErrors.DeadlineExceeded, KernelMessages.DeadlineExceeded), ms: 30000);
        Try("xiaoyan", 4, 15.1, "reports.browse", Fail(KernelErrors.DeadlineExceeded, KernelMessages.DeadlineExceeded), ms: 30000);
        Try("denghui", 3, 10.7, "access-logs.list", Fail(KernelErrors.Cancelled, KernelMessages.Cancelled), ms: 4120);
        Try("manager", 9, 16.8, "operation-logs.list", Fail(KernelErrors.Cancelled, KernelMessages.Cancelled), ms: 2870);
        Try("lead", 6, 14.1, "chat-messages.send", Fail(KernelErrors.RateLimited, KernelMessages.RateLimited, ("id", "chat-messages.send"), ("retryAfter", 12)));
    }

    /// <summary>
    /// 排各种以未处理异常结束的调用
    /// </summary>
    /// <remarks>
    /// 数据库超时、缓存超时、对象存储连不上、导入文件损坏等，各带堆栈与请求信息
    /// </remarks>
    private void Crashes()
    {
        // 在这个人还有登录的日子里排一次抛出异常的调用；没有这个人就跳过
        void Throw(string userName, int preferred, double hour, string operationId, string? routeId, string type, string message, string source, params string[] frames)
        {
            if (A(userName) is { } actor)
            {
                Crash(actor, _b.Local(StoryDay(userName, preferred), hour), operationId, routeId, type, message, source, frames);
            }
        }

        Throw("xiaoyan", 12, 10.8, "reports.browse", null, "SqlSugar.SqlSugarException", "Execution Timeout Expired. The timeout period elapsed prior to completion of the operation or the server is not responding.", "SqlSugar",
            "SqlSugar.AdoProvider.GetDataReaderAsync(String sql, SugarParameter[] parameters)", "SqlSugar.QueryableProvider`1.ToListAsync()", "XiHan.BasicApp.Reporting.Domain.Services.ReportRunner.RunAsync(ReportDefinition report, InvocationContext context)");
        Throw("lina", 11, 14.4, "workflow-instances.start", null, "System.InvalidOperationException", "Sequence contains no elements", "System.Linq",
            "System.Linq.ThrowHelper.ThrowNoElementsException()", "System.Linq.Enumerable.First[TSource](IEnumerable`1 source)", "XiHan.BasicApp.Workflow.Domain.Services.WorkflowStarter.StartAsync(StartWorkflowInstanceRequest request, InvocationContext context)");
        Throw("zhangwei", 10, 11.2, "approvals.get", "7a1e5c93-2b84-4f6d-a0c2-5d9e3b71f468", "System.NullReferenceException", "Object reference not set to an instance of an object.", "XiHan.BasicApp.Workflow",
            "XiHan.BasicApp.Workflow.Operations.Approvals.GetApproval.HandleAsync(GetApprovalRequest request, InvocationContext context)", "XiHan.Framework.Kernel.Pipeline.OperationStep`2.InvokeAsync(InvocationContext context)");
        Throw("wuting", 9, 16.2, "files.presign", "c4b2d7e1-93a5-4e8f-b061-2f7d9a3c5e84", "System.Net.Http.HttpRequestException", "Connection refused (oss.example.com:443)", "System.Net.Http",
            "System.Net.Http.HttpConnectionPool.ConnectToTcpHostAsync(String host, Int32 port, HttpRequestMessage initialRequest, Boolean async, CancellationToken cancellationToken)", "XiHan.BasicApp.Files.Infrastructure.ObjectStorageClient.PresignAsync(String key, TimeSpan expiresIn, CancellationToken cancellationToken)");
        Throw("hr", 9, 10.5, "users.import", null, "System.IO.InvalidDataException", "End of Central Directory record could not be found.", "System.IO.Compression",
            "System.IO.Compression.ZipArchive.ReadEndOfCentralDirectory()", "XiHan.BasicApp.Identity.Infrastructure.UserImportReader.ReadAsync(Stream stream, CancellationToken cancellationToken)");
        Throw("songtao", 8, 17.6, "export-tasks.submit", null, "System.FormatException", "The input string 'N/A' was not in a correct format.", "System.Private.CoreLib",
            "System.Number.ThrowFormatException[TChar](ReadOnlySpan`1 value)", "System.Decimal.Parse(String s, IFormatProvider provider)", "XiHan.BasicApp.Reporting.Exports.ExportWriter.WriteRowAsync(ExportRow row, CancellationToken cancellationToken)");
        Throw("manager", 7, 9.3, "auth.permissions", null, "StackExchange.Redis.RedisTimeoutException", "Timeout performing HGETALL (5000ms), inst: 0, qu: 0, qs: 3, aw: False, bw: SpinningDown, rs: ReadAsync, ws: Idle, in: 0, serverEndpoint: redis:6379", "StackExchange.Redis",
            "StackExchange.Redis.ConnectionMultiplexer.ExecuteAsyncImpl[T](Message message, ResultProcessor`1 processor, Object state, ServerEndPoint server)", "XiHan.BasicApp.Access.Infrastructure.PermissionCache.GetAsync(Guid userId, String side, CancellationToken cancellationToken)");
        Throw("lina", 7, 16.9, "files.complete-upload", null, "System.UnauthorizedAccessException", "Access to the path '/data/blobs/tmp/7f3c91d2.part' is denied.", "System.Private.CoreLib",
            "System.IO.FileSystem.MoveFile(String sourceFullPath, String destFullPath, Boolean overwrite)", "XiHan.BasicApp.Files.Infrastructure.LocalBlobStore.CommitAsync(String uploadId, CancellationToken cancellationToken)");
        Throw("zhaolei", 6, 15.3, "chat-messages.history", null, "System.ArgumentOutOfRangeException", "Specified argument was out of the range of valid values. (Parameter 'take')", "System.Private.CoreLib",
            "System.ArgumentOutOfRangeException.ThrowIfNegative[T](T value, String paramName)", "XiHan.BasicApp.Chat.Queries.ChatMessageQueries.HistoryAsync(ChatMessageHistoryRequest request, InvocationContext context)");
        Throw("maxiaoyu", 5, 9.4, "workbench.widget-data", null, "System.Collections.Generic.KeyNotFoundException", "The given key 'reporting.sales-monthly' was not present in the dictionary.", "System.Private.CoreLib",
            "System.Collections.Generic.Dictionary`2.get_Item(TKey key)", "XiHan.BasicApp.Workbench.Domain.Services.WidgetDataResolver.ResolveAsync(String widget, InvocationContext context)");
        Throw("hanbing", 3, 14.6, "reports.browse", null, "System.DivideByZeroException", "Attempted to divide by zero.", "XiHan.BasicApp.Reporting",
            "XiHan.BasicApp.Reporting.Domain.Services.ReportAggregator.Ratio(Decimal numerator, Decimal denominator)", "XiHan.BasicApp.Reporting.Domain.Services.ReportRunner.RunAsync(ReportDefinition report, InvocationContext context)");
        Throw("admin", 11, 15.9, "departments.update", Department("rd-qa")?.Id.ToString("D"), "System.TimeoutException", "The operation has timed out while waiting for a database connection from the pool.", "SqlSugar",
            "SqlSugar.AdoProvider.CheckConnection()", "XiHan.Framework.Persistence.SqlSugar.SqlSugarUnitOfWork.CommitAsync(CancellationToken cancellationToken)");
        Throw("denghui", 4, 16.3, "access-logs.list", null, "System.ObjectDisposedException", "Cannot access a disposed object. Object name: 'SqlSugarClient'.", "SqlSugar",
            "SqlSugar.SqlSugarClient.get_Ado()", "XiHan.BasicApp.Auditing.Queries.AccessLogQueries.ListAsync(PageRequest request, InvocationContext context)");
        Throw("xiaoyan", 3, 11.2, "export-tasks.submit", null, "System.IO.IOException", "The process cannot access the file '/data/exports/tmp/finance-202612.xlsx' because it is being used by another process.", "System.Private.CoreLib",
            "System.IO.FileStream.ValidateFileHandle(SafeFileHandle fileHandle, String path, Boolean useAsyncIO)", "XiHan.BasicApp.Reporting.Exports.ExportWriter.OpenAsync(String path, CancellationToken cancellationToken)");
        Throw("caixin", 4, 9.9, "inbox.list", null, "System.InvalidCastException", "Unable to cast object of type 'System.String' to type 'System.Guid'.", "SqlSugar",
            "SqlSugar.IDataReaderEntityBuilder`1.Build(IDataRecord dataRecord)", "XiHan.BasicApp.Notification.Queries.InboxQueries.ListAsync(PageRequest request, InvocationContext context)");
    }
}
