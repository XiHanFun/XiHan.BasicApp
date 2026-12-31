// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.BasicApp.Runtime.Security;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Seeds;

/// <summary>
/// 演示渠道种子：邮件、短信与机器人配置，消息模板，Telegram 机器人、群绑定与中转
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 40 + 1，<c>BasicApp:Seed:EnableDemoData</c> 打开才写；平台、<c>demo</c> 与 <c>sample-tech</c> 三侧都有，启用、停用与缺省各占一些
/// 不会连到外部：SMTP 主机是保留的 <c>.invalid</c> 域名；缺省短信配置不登记模板映射，发送在调用服务商之前即失败；
/// 机器人与 Telegram 的令牌都是占位值，Telegram 机器人只在平台参数 <c>notification.telegram</c> 打开后才会启动，启用的那个没有广播群
/// 密钥与 Webhook 地址按各自的用途加密；新写下的缺省配置连同这一侧的账号类发送记录（验证码、欢迎邮件）一起首写，新机器人连同出站审计一起首写
/// 群绑定要有可选的主体（外部主体），按主体只首写；都按业务键判断，含已删除的，写过就不碰
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="secrets">密钥加密</param>
/// <param name="ids">ID 生成器</param>
/// <param name="clock">时间源</param>
/// <param name="options">种子配置</param>
public sealed class DemoChannelSeeder(ITenantScopeRunner runner, ISecretProtector secrets, IIdGenerator<Guid> ids, TimeProvider clock, SeedOptions options) : ISeeder
{
    /// <summary>
    /// 演示用的占位密钥
    /// </summary>
    public const string PlaceholderSecret = "demo-placeholder-secret";

    /// <summary>
    /// 托管群绑定的演示 Telegram 机器人
    /// </summary>
    public const string OpsBotName = "xihan_ops_bot";

    private const string SampleTenantId = "sample-tech";

    private const string SmsTemplateMap = """{"sms-login-code":"SMS_100000001","sms-verification-code":"SMS_100000002","sms-notification":"SMS_100000003"}""";

    private const string DefaultRemark = "演示数据：主机是保留的 .invalid 域名、密码是占位值，发送在解析主机时即失败，不会连到任何邮件服务器。";

    private const string SmsDefaultRemark = "演示数据：访问密钥是占位值，没有登记模板映射，发送在调用服务商之前即失败。";

    private const string BotRemark = "演示数据：Webhook 令牌与签名密钥都是占位值。";

    private static readonly string[] _emailErrors = ["421 4.7.0 Try again later, closing connection.", "535 5.7.8 Authentication credentials invalid", "Connection timed out after 30 seconds."];

    private static readonly string[] _smsErrors = ["isv.BUSINESS_LIMIT_CONTROL: 触发号码天级流控", "isv.MOBILE_NUMBER_ILLEGAL: 非法手机号", "isv.AMOUNT_NOT_ENOUGH: 账户余额不足"];

    private static readonly EmailPlan[] _emails =
    [
        new(TenantIds.Platform, "platform-smtp", "平台通知邮箱", "smtp.platform-mail.invalid", 465, true, false, "noreply@platform.example.com", "XiHan 平台通知", "noreply@platform.example.com", true, true, 0, DefaultRemark, 170),
        new(TenantIds.Platform, "platform-smtp-backup", "备用发信通道", "smtp-backup.platform-mail.invalid", 587, true, false, "service@platform.example.com", "XiHan 客服", "service@platform.example.com", false, true, 10, "主通道故障时手动切为缺省。", 120),
        new(TenantIds.Platform, "platform-smtp-legacy", "自建邮件服务器（已停用）", "mail.legacy-intranet.invalid", 25, false, true, "admin@platform.example.com", null, null, false, false, 90, "内网旧服务器，迁到云邮箱后停用。", 165),
        new(DemoRoster.TenantId, "demo-smtp", "企业邮箱", "smtp.demo-mail.invalid", 465, true, false, "notice@demo.example.com", "演示租户通知", "notice@demo.example.com", true, true, 0, DefaultRemark, 150),
        new(DemoRoster.TenantId, "demo-smtp-hr", "人力资源部发信邮箱", "smtp.demo-mail.invalid", 587, true, false, "hr@demo.example.com", "人力资源部", "hr@demo.example.com", false, true, 10, "入职、考勤与薪资类通知专用。", 90),
        new(DemoRoster.TenantId, "demo-smtp-marketing", "市场活动邮箱（已停用）", "smtp.marketing-mail.invalid", 587, true, false, "campaign@demo.example.com", "市场部", "campaign@demo.example.com", false, false, 20, "年会活动结束后停用。", 60),
        new(SampleTenantId, "sample-smtp", "企业邮箱", "smtp.sample-mail.invalid", 465, true, false, "it@sample-tech.example.com", "示例科技", "it@sample-tech.example.com", true, true, 0, DefaultRemark, 110),
        new(SampleTenantId, "sample-smtp-old", "旧邮箱服务（已停用）", "mail.sample-legacy.invalid", 25, false, false, "postmaster@sample-tech.example.com", null, null, false, false, 90, null, 140),
    ];

    private static readonly SmsPlan[] _sms =
    [
        new(TenantIds.Platform, "platform-aliyun", "阿里云短信", SmsProvider.Aliyun, "LTAIdemoPlaceholderKey", null, "XiHan平台", "cn-hangzhou", null, true, true, 0, SmsDefaultRemark, 170),
        new(TenantIds.Platform, "platform-tencent", "腾讯云短信（备用）", SmsProvider.Tencent, "AKIDdemoPlaceholderKey", "1400000000", "XiHan平台", "ap-guangzhou", SmsTemplateMap, false, true, 10, "阿里云通道故障时切换。", 100),
        new(TenantIds.Platform, "platform-aliyun-old", "阿里云短信（旧账号，已停用）", SmsProvider.Aliyun, "LTAIdemoPlaceholderOld", null, "XiHan", "cn-hangzhou", SmsTemplateMap, false, false, 90, "旧账号到期停用。", 160),
        new(DemoRoster.TenantId, "demo-aliyun", "阿里云短信", SmsProvider.Aliyun, "LTAIdemoPlaceholderDemo", null, "演示租户", "cn-shanghai", null, true, true, 0, SmsDefaultRemark, 150),
        new(DemoRoster.TenantId, "demo-tencent-marketing", "腾讯云营销短信（已停用）", SmsProvider.Tencent, "AKIDdemoPlaceholderMkt", "1400000001", "演示租户", "ap-guangzhou", SmsTemplateMap, false, false, 20, "营销短信需另行报备，暂停使用。", 45),
        new(SampleTenantId, "sample-aliyun", "阿里云短信", SmsProvider.Aliyun, "LTAIdemoPlaceholderSample", null, "示例科技", "cn-hangzhou", null, true, true, 0, SmsDefaultRemark, 110),
    ];

    private static readonly BotPlan[] _bots =
    [
        new(TenantIds.Platform, "platform-dingtalk-ops", "运维告警群", BotProvider.DingTalk, "https://oapi.dingtalk.com/robot/send?access_token=demo-placeholder-token", "SECdemo-placeholder-secret", null, true, true, 0, 160),
        new(TenantIds.Platform, "platform-lark-duty", "平台值班群", BotProvider.Lark, "https://open.feishu.cn/open-apis/bot/v2/hook/demo-placeholder-token", null, "通知", true, true, 10, 140),
        new(TenantIds.Platform, "platform-wecom-legacy", "企业微信旧群（已停用）", BotProvider.WeCom, "https://qyapi.weixin.qq.com/cgi-bin/webhook/send?key=demo-placeholder-key", null, null, false, false, 90, 165),
        new(DemoRoster.TenantId, "demo-dingtalk-rd", "研发中心钉钉群", BotProvider.DingTalk, "https://oapi.dingtalk.com/robot/send?access_token=demo-placeholder-rd", "SECdemo-placeholder-rd", null, true, true, 0, 130),
        new(DemoRoster.TenantId, "demo-wecom-all", "全员企业微信群", BotProvider.WeCom, "https://qyapi.weixin.qq.com/cgi-bin/webhook/send?key=demo-placeholder-all", null, null, true, true, 10, 120),
        new(DemoRoster.TenantId, "demo-dingtalk-sales", "销售部钉钉群", BotProvider.DingTalk, "https://oapi.dingtalk.com/robot/send?access_token=demo-placeholder-sales", null, "通知", false, true, 20, 80),
        new(DemoRoster.TenantId, "demo-lark-mkt", "市场部飞书群（已停用）", BotProvider.Lark, "https://open.feishu.cn/open-apis/bot/v2/hook/demo-placeholder-mkt", null, null, false, false, 30, 50),
        new(SampleTenantId, "sample-lark", "示例科技飞书群", BotProvider.Lark, "https://open.feishu.cn/open-apis/bot/v2/hook/demo-placeholder-sample", null, null, true, true, 0, 100),
    ];

    private static readonly TemplatePlan[] _templates =
    [
        new(DemoRoster.TenantId, NotificationService.EmailTemplate, TemplateChannel.Email, "系统通知邮件（演示租户）", "【演示租户】{{title}}", """
            <div style='margin:0;padding:24px;background:#f5f7fa;font-family:-apple-system,BlinkMacSystemFont,Segoe UI,Roboto,Helvetica,Arial,sans-serif;'>
              <div style='max-width:560px;margin:0 auto;padding:28px 32px;background:#ffffff;border-radius:12px;border-top:4px solid #0f9d58;'>
                <h2 style='margin:0 0 16px;font-size:18px;color:#1f2937;'>{{title}}</h2>
                <div style='font-size:14px;line-height:1.7;color:#4b5563;white-space:pre-wrap;'>{{content}}</div>
                {{ if link }}<p style='margin:20px 0 0;'><a href='{{link}}' style='color:#0f9d58;'>在工作台查看</a></p>{{ end }}
                <p style='margin:24px 0 0;font-size:12px;color:#9ca3af;'>演示租户 · 由人力资源部与信息中心发出，请勿直接回复</p>
              </div>
            </div>
            """, NotificationContentFormat.Html, "覆盖平台同编码模板。变量：title=通知标题, content=通知内容, link=链接, brand=品牌名", true, 50, null, 120),
        new(DemoRoster.TenantId, MessageTemplateCodes.Welcome, TemplateChannel.Email, "注册欢迎邮件（演示租户）", "欢迎加入演示租户", """
            <p>{{user_name}}，您好！</p>
            <p>欢迎加入演示租户。请先在「个人中心」完善资料、修改初始密码，再到「工作台」查看待办与通知。</p>
            <p style='color:#9ca3af;'>人力资源部</p>
            """, NotificationContentFormat.Html, "覆盖平台同编码模板。变量：user_name=姓名, brand=品牌名", true, 30, null, 118),
        new(DemoRoster.TenantId, NotificationService.SmsTemplate, TemplateChannel.Sms, "系统通知短信（演示租户）", null, "【演示租户】您有一条新通知：{{title}}，请登录工作台查看。", NotificationContentFormat.Text, "覆盖平台同编码模板。变量：title=通知标题", true, 55, null, 116),
        new(DemoRoster.TenantId, MessageTemplateCodes.EmailLoginCode, TemplateChannel.Email, "登录验证码邮件（演示租户，已停用）", "【演示租户】登录验证码 {{code}}", "<p>您的登录验证码是 <strong>{{code}}</strong>，{{minutes}} 分钟内有效。</p>", NotificationContentFormat.Html, "停用的覆盖：发送时退回平台同编码模板", false, 10, "样式未通过品牌审核，先停用。", 75),
        new(DemoRoster.TenantId, "demo-weekly-report", TemplateChannel.Email, "周报提醒邮件", "【{{brand}}】请于周五 18:00 前提交本周周报", "<p>{{user_name}}，您好：</p><p>本周周报还未提交，请在周五 18:00 前到「工作台 › 周报」填写。</p>", NotificationContentFormat.Html, "变量：user_name=姓名, brand=品牌名", true, 100, null, 64),
        new(DemoRoster.TenantId, "demo-meeting-reminder", TemplateChannel.Sms, "会议提醒短信（已停用）", null, "【演示租户】{{meeting}} 将于 {{time}} 开始，地点 {{room}}，请准时参加。", NotificationContentFormat.Text, "变量：meeting=会议名称, time=开始时间, room=会议室", false, 110, "改用站内通知提醒，短信停用。", 52),
        new(DemoRoster.TenantId, "demo-release-bot", TemplateChannel.Bot, "版本发布机器人消息", null, "**版本发布：{{title}}**{{ if content }}\n\n{{content}}{{ end }}", NotificationContentFormat.Markdown, "正文写 Markdown。变量：title=版本与标题, content=发布说明", true, 120, null, 40),
        new(TenantIds.Platform, "platform-tenant-expiring", TemplateChannel.Email, "租户到期提醒邮件", "【{{brand}}】{{tenant_name}} 将于 {{days}} 天后到期", "<p>{{tenant_name}} 的管理员，您好：</p><p>贵租户的服务将于 {{days}} 天后到期，到期后成员将无法登录。如需续费请联系客户经理。</p>", NotificationContentFormat.Html, "变量：tenant_name=租户名称, days=剩余天数, brand=品牌名", true, 70, null, 150),
        new(TenantIds.Platform, "platform-maintenance-sms", TemplateChannel.Sms, "维护通知短信（已停用）", null, "【{{brand}}】平台将于 {{time}} 进行维护，预计 {{minutes}} 分钟。", NotificationContentFormat.Text, "变量：time=开始时间, minutes=时长, brand=品牌名", false, 80, "维护通知改走站内信与机器人。", 140),
        new(TenantIds.Platform, "platform-incident-bot", TemplateChannel.Bot, "故障通报机器人消息", null, "**故障通报：{{title}}**\n\n影响范围：{{scope}}\n处理人：{{owner}}", NotificationContentFormat.Markdown, "正文写 Markdown。变量：title=故障标题, scope=影响范围, owner=处理人", true, 90, null, 130),
        new(SampleTenantId, NotificationService.EmailTemplate, TemplateChannel.Email, "系统通知邮件（示例科技）", "【示例科技】{{title}}", "<h3>{{title}}</h3><div style='white-space:pre-wrap;'>{{content}}</div><p style='color:#9ca3af;'>示例科技有限公司 · IT 部</p>", NotificationContentFormat.Html, "覆盖平台同编码模板。变量：title=通知标题, content=通知内容", true, 50, null, 100),
    ];

    private static readonly TelegramPlan[] _telegram =
    [
        new(OpsBotName, "7000000001:demo-placeholder-token-ops", "100000001,100000002", "-1001000000001,-1001000000002", "start,help,bind,status", true, null, true, 0, "演示数据：令牌是占位值。平台参数 notification.telegram 打开后才会启动；没有广播群，群发不经它外发。", 90),
        new("xihan_alert_bot", "7000000002:demo-placeholder-token-alert", "100000001", "-1001000000003", "start,help", false, "-1001000000003", false, 10, "告警广播机器人，告警改走钉钉后停用。", 60),
        new("xihan_legacy_bot", "7000000003:demo-placeholder-token-legacy", null, null, null, false, null, false, 90, "旧版客服机器人，已下线。", 150),
    ];

    private static readonly RelayPlan[] _relays =
    [
        new(OpsBotName, -1001000000001, "100000001,ops_duty", "^/(check|status)", -1003000000001, "vendor_monitor_bot", "/check@vendor_monitor_bot {{text}}", 10, true, false, true, "运维群里查线路状态，转到供应商的监控群去问。", 18),
        new(OpsBotName, -1001000000002, "support_lead", null, -1003000000002, "supplier_service_bot,supplier_agent", "{{name}}：{{text}}", 60, true, true, true, "客服群的问题转给供应商，对方回复时不引用也算。", 9),
        new("xihan_alert_bot", -1001000000003, "100000001", "告警|恢复", -1003000000001, "vendor_monitor_bot", "{{text}}", 30, false, false, false, "告警改走钉钉后停用。", 50),
    ];

    /// <inheritdoc />
    public string Name => "notification.demo-channels";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 4) + 1;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 每一步都是另起的一次调用（各自的事务）；这次调用本身不写，免得与它们抢写锁（SQLite）
        var now = clock.GetUtcNow();
        var fresh = new Fresh();
        var configs = await runner.RunAsync(TenantIds.Platform, ctx => WriteConfigsAsync(ctx, now, fresh), context.CancellationToken).ConfigureAwait(false);
        if (configs.IsFailure)
        {
            return configs;
        }

        // 发送记录按提交后的模板渲染（租户的覆盖模板要先落库、缓存失效）
        if (fresh.HasRecords)
        {
            var records = await runner.RunAsync(TenantIds.Platform, ctx => WriteRecordsAsync(ctx, now, fresh), context.CancellationToken).ConfigureAwait(false);
            if (records.IsFailure)
            {
                return records;
            }
        }

        // 群绑定要挂到主体上：先到平台与主演示租户各自的调用里找主体，再回平台一侧写绑定；没有业务包登记主体就不写
        var owners = new List<(string Side, string Kind, TelegramBindingOwnerOption Owner)>();
        foreach (var side in new[] { TenantIds.Platform, DemoRoster.TenantId })
        {
            var found = await runner.RunAsync(side, ctx => CollectOwnersAsync(ctx, side, owners), context.CancellationToken).ConfigureAwait(false);
            if (found.IsFailure)
            {
                return found;
            }
        }

        return owners.Count == 0
            ? Result.Success()
            : await runner.RunAsync(TenantIds.Platform, ctx => WriteBindingsAsync(ctx, owners, now), context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 写各侧的渠道配置、消息模板与 Telegram 机器人
    /// </summary>
    /// <param name="context">平台一侧的调用</param>
    /// <param name="now">此刻</param>
    /// <param name="fresh">这次新写下的缺省配置与机器人记进这里，后面据此写发送记录</param>
    /// <returns>演示模板有语法错误即失败</returns>
    private async ValueTask<Result> WriteConfigsAsync(InvocationContext context, DateTimeOffset now, Fresh fresh)
    {
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        var cancellationToken = context.CancellationToken;
        // 三侧的现有行一次读出，连已删除的一起算：同一侧同编码写过的不再碰
        var owners = new[] { TenantIds.Platform, DemoRoster.TenantId, SampleTenantId };

        var emails = await unitOfWork.ConnectionFor(typeof(SysEmailConfig)).Queryable<SysEmailConfig>().Where(c => owners.Contains(c.OwnerTenantId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var emailRows = new List<SysEmailConfig>();
        foreach (var plan in _emails.Where(p => !emails.Any(c => c.OwnerTenantId == p.Owner && c.Code == p.Code)))
        {
            // 一侧只有一份缺省：已经有了的，演示的这份写成普通配置
            var isDefault = plan.IsDefault && !emails.Any(c => c.OwnerTenantId == plan.Owner && c.IsDefault && !c.IsDeleted);
            var row = new SysEmailConfig
            {
                Id = ids.NewId(),
                OwnerTenantId = plan.Owner,
                Code = plan.Code,
                Name = plan.Name,
                SmtpHost = plan.Host,
                SmtpPort = plan.Port,
                UseSsl = plan.UseSsl,
                AcceptInvalidCertificate = plan.AcceptInvalidCertificate,
                FromEmail = plan.From,
                FromName = plan.FromName,
                UserName = plan.UserName,
                Password = plan.UserName is null ? null : secrets.Protect(ChannelConfigService.EmailSecretPurpose, PlaceholderSecret),
                IsDefault = isDefault,
                IsEnabled = plan.IsEnabled,
                Order = plan.Order,
                Remark = plan.Remark,
                CreatedAt = now.AddDays(-plan.CreatedDaysAgo),
            };
            emailRows.Add(row);
            // 这次才写下缺省配置的侧，稍后连同账号类发送记录一起首写
            if (isDefault)
            {
                fresh.EmailDefaults[plan.Owner] = row.Id;
            }
        }

        // 短信配置，规则同邮件配置
        var sms = await unitOfWork.ConnectionFor(typeof(SysSmsConfig)).Queryable<SysSmsConfig>().Where(c => owners.Contains(c.OwnerTenantId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var smsRows = new List<SysSmsConfig>();
        foreach (var plan in _sms.Where(p => !sms.Any(c => c.OwnerTenantId == p.Owner && c.Code == p.Code)))
        {
            var isDefault = plan.IsDefault && !sms.Any(c => c.OwnerTenantId == plan.Owner && c.IsDefault && !c.IsDeleted);
            var row = new SysSmsConfig
            {
                Id = ids.NewId(),
                OwnerTenantId = plan.Owner,
                Code = plan.Code,
                Name = plan.Name,
                Provider = plan.Provider,
                AccessKeyId = plan.AccessKeyId,
                AccessKeySecret = secrets.Protect(ChannelConfigService.SmsSecretPurpose, PlaceholderSecret),
                SdkAppId = plan.SdkAppId,
                SignName = plan.SignName,
                Region = plan.Region,
                TemplateMap = plan.TemplateMap,
                IsDefault = isDefault,
                IsEnabled = plan.IsEnabled,
                Order = plan.Order,
                Remark = plan.Remark,
                CreatedAt = now.AddDays(-plan.CreatedDaysAgo),
            };
            smsRows.Add(row);
            if (isDefault)
            {
                fresh.SmsDefaults[plan.Owner] = row;
            }
        }

        // 机器人配置，缺省按侧与服务商各一份
        var bots = await unitOfWork.ConnectionFor(typeof(SysBotConfig)).Queryable<SysBotConfig>().Where(c => owners.Contains(c.OwnerTenantId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var botRows = _bots.Where(p => !bots.Any(c => c.OwnerTenantId == p.Owner && c.Code == p.Code)).Select(plan => new SysBotConfig
        {
            Id = ids.NewId(),
            OwnerTenantId = plan.Owner,
            Code = plan.Code,
            Name = plan.Name,
            Provider = plan.Provider,
            WebhookUrl = secrets.Protect(BotConfigService.WebhookPurpose, plan.Webhook),
            Secret = plan.Secret is null ? null : secrets.Protect(BotConfigService.SecretPurpose, plan.Secret),
            Keyword = plan.Keyword,
            IsDefault = plan.IsDefault && !bots.Any(c => c.OwnerTenantId == plan.Owner && c.Provider == plan.Provider && c.IsDefault && !c.IsDeleted),
            IsEnabled = plan.IsEnabled,
            Order = plan.Order,
            Remark = BotRemark,
            CreatedAt = now.AddDays(-plan.CreatedDaysAgo),
        }).ToList();

        // 消息模板按侧、渠道与编码首写，先核对语法，有错就不写库
        var templates = await unitOfWork.ConnectionFor(typeof(SysMessageTemplate)).Queryable<SysMessageTemplate>().Where(t => owners.Contains(t.OwnerTenantId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var templateRows = new List<SysMessageTemplate>();
        foreach (var plan in _templates.Where(p => !templates.Any(t => t.OwnerTenantId == p.Owner && t.Channel == p.Channel && t.Code == p.Code)))
        {
            if ((TemplateRenderer.SyntaxError(plan.Subject) ?? TemplateRenderer.SyntaxError(plan.Content)) is { } error)
            {
                return Error.Validation(NotificationErrors.TemplateInvalid, NotificationMessages.TemplateInvalid, MessageArguments.Of(("detail", error)));
            }

            templateRows.Add(new SysMessageTemplate
            {
                Id = ids.NewId(),
                OwnerTenantId = plan.Owner,
                Code = plan.Code,
                Channel = plan.Channel,
                Language = MessageLanguages.Default,
                Name = plan.Name,
                Subject = plan.Subject,
                Content = plan.Content,
                ContentFormat = plan.ContentFormat,
                Description = plan.Description,
                IsEnabled = plan.IsEnabled,
                Order = plan.Order,
                Remark = plan.Remark,
                CreatedAt = now.AddDays(-plan.CreatedDaysAgo),
            });
        }

        // 名字是中文，IN 的值走参数：SqlSugar 拼成字面量时不带 N 前缀，SQL Server 的非中文排序规则下匹配不到
        var names = _telegram.Select(static t => t.Name).ToList();
        var known = await unitOfWork.ConnectionFor(typeof(SysTelegramBot)).Queryable<SysTelegramBot>().Where(b => SqlFunc.ContainsArrayUseSqlParameters(names, b.Name)).Select(static b => b.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
        // Telegram 机器人由平台托管、按名称首写；新写的还要补出站审计
        foreach (var plan in _telegram.Where(p => !known.Contains(p.Name, StringComparer.Ordinal)))
        {
            fresh.TelegramBots.Add(new SysTelegramBot
            {
                Id = ids.NewId(),
                Name = plan.Name,
                Token = secrets.Protect(TelegramBotService.TokenPurpose, plan.Token),
                AdminUsers = plan.AdminUsers,
                AllowedGroupChatIds = plan.AllowedGroups,
                AllowedCommands = plan.Commands,
                EnableFallbackReply = plan.FallbackReply,
                BroadcastChatIds = plan.BroadcastChats,
                IsEnabled = plan.IsEnabled,
                Order = plan.Order,
                Remark = plan.Remark,
                CreatedAt = now.AddDays(-plan.CreatedDaysAgo),
            });
        }

        await DemoSeedRows.InsertAsync(context, emailRows).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, smsRows).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, botRows).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, templateRows).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, fresh.TelegramBots).ConfigureAwait(false);
        // 中转规则要挂到机器人上，机器人落库之后再写
        await WriteRelayRulesAsync(context, now).ConfigureAwait(false);
        // 缓存里连「没有这个模板」都会存，写了模板要逐个失效，后面渲染才取得到
        var entries = context.Services.GetRequiredService<MessageTemplateEntries>();
        foreach (var template in templateRows)
        {
            await entries.InvalidateAsync(template.OwnerTenantId, template.Channel, template.Code, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 写演示中转规则
    /// </summary>
    /// <remarks>
    /// 按机器人与两边的群首写，含已删除的；机器人被删了的，它的规则不写
    /// </remarks>
    /// <param name="context">平台一侧的调用</param>
    /// <param name="now">此刻</param>
    /// <returns>写完即结束</returns>
    private async ValueTask WriteRelayRulesAsync(InvocationContext context, DateTimeOffset now)
    {
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        var names = _relays.Select(static r => r.BotName).Distinct().ToList();
        var bots = await unitOfWork.ConnectionFor(typeof(SysTelegramBot)).Queryable<SysTelegramBot>().Where(b => SqlFunc.ContainsArrayUseSqlParameters(names, b.Name) && !b.IsDeleted).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var existing = await unitOfWork.ConnectionFor(typeof(SysTelegramRelayRule)).Queryable<SysTelegramRelayRule>().ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var rows = new List<SysTelegramRelayRule>();
        foreach (var plan in _relays)
        {
            // 机器人不在，或同一机器人在这两个群之间已经写过规则的，跳过
            if (bots.Find(b => b.Name == plan.BotName) is not { } bot || existing.Exists(r => r.BotId == bot.Id && r.SourceChatId == plan.SourceChatId && r.TargetChatId == plan.TargetChatId))
            {
                continue;
            }

            rows.Add(new SysTelegramRelayRule
            {
                Id = ids.NewId(),
                BotId = bot.Id,
                SourceChatId = plan.SourceChatId,
                SourceSenders = plan.SourceSenders,
                Pattern = plan.Pattern,
                TargetChatId = plan.TargetChatId,
                TargetSenders = plan.TargetSenders,
                Template = plan.Template,
                WaitMinutes = plan.WaitMinutes,
                NotifyOnTimeout = plan.NotifyOnTimeout,
                AcceptUnquoted = plan.AcceptUnquoted,
                IsEnabled = plan.IsEnabled,
                Remark = plan.Remark,
                CreatedAt = now.AddDays(-plan.CreatedDaysAgo),
            });
        }

        await DemoSeedRows.InsertAsync(context, rows).ConfigureAwait(false);
        // 启用的规则有缓存，写了新的要让它重读
        if (rows.Count > 0)
        {
            await context.Services.GetRequiredService<TelegramRelayRules>().InvalidateAsync(context.CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 写账号类发送记录与新机器人的出站审计
    /// </summary>
    /// <param name="context">平台一侧的调用</param>
    /// <param name="now">此刻</param>
    /// <param name="fresh">这次新写下的缺省配置与机器人</param>
    /// <returns>渲染时取品牌名失败即返回那个失败</returns>
    private async ValueTask<Result> WriteRecordsAsync(InvocationContext context, DateTimeOffset now, Fresh fresh)
    {
        var emails = new List<SysEmail>();
        var sms = new List<SysSms>();
        foreach (var (side, plans) in AccountFlows())
        {
            var users = await DemoSeedRows.UsersAsync(context, side).ConfigureAwait(false);
            foreach (var plan in plans)
            {
                // 账号不在即跳过这一条
                if (!users.TryGetValue(plan.UserName, out var user))
                {
                    continue;
                }

                var isEmail = plan.Channel == TemplateChannel.Email;
                // 这一侧的缺省配置不是这次写的（发送记录早已首写），或收件人没留邮箱、手机号，都跳过
                if ((isEmail ? !fresh.EmailDefaults.ContainsKey(side) || user.Email is null : !fresh.SmsDefaults.ContainsKey(side) || user.PhoneNumber is null))
                {
                    continue;
                }

                // 验证码按登录名固定，发完即从记录里清掉，不会被谁拿去用
                var code = (100000 + (DemoSeedRows.Bucket(plan.Code, plan.UserName) * 8999)).ToString(CultureInfo.InvariantCulture);
                // 欢迎邮件只要姓名，其余都是验证码类
                List<KeyValuePair<string, string?>> parameters = plan.Code == MessageTemplateCodes.Welcome
                    ? [new("user_name", user.DisplayName)]
                    : [new("code", code), new("minutes", "10")];
                if (plan.Title is { } title)
                {
                    parameters.Add(new("title", title));
                }

                // 按这一侧的模板渲染，没有可用的模板即跳过这一条
                var rendered = await DemoSeedRows.RenderAsync(context, side, plan.Channel, plan.Code, parameters).ConfigureAwait(false);
                if (!rendered.TryGetValue(out var found))
                {
                    return rendered.Error!;
                }

                if (!found.TryGetValue(out var message))
                {
                    continue;
                }

                var queuedAt = now.AddDays(-plan.DaysAgo);
                var businessType = plan.Code == MessageTemplateCodes.Welcome ? "identity.welcome" : MessageBusinessTypes.Verification;
                // 登录后自己验证或更换联系方式的，发起人是本人；登录验证码与欢迎邮件是系统发的，没有发起人
                var sender = plan.ByUser ? user.Id : (Guid?)null;
                if (isEmail)
                {
                    emails.Add(DemoSeedRows.Email(side, ids.NewId(), user, message, plan.Send, queuedAt, sender, fresh.EmailDefaults[side], businessType, null));
                }
                else
                {
                    sms.Add(DemoSeedRows.Sms(side, ids.NewId(), user, message, plan.Send, queuedAt, sender, fresh.SmsDefaults[side], businessType, null));
                }
            }
        }

        await DemoSeedRows.InsertAsync(context, emails).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, sms).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, TelegramAudit(fresh.TelegramBots, now)).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 各侧的账号类发送：验证码与注册欢迎邮件
    /// </summary>
    /// <remarks>
    /// 验证码用于登录、验证或更换联系方式；主题按真实模板渲染
    /// </remarks>
    /// <returns>每一侧与它的发送计划</returns>
    private static IEnumerable<(string Side, IReadOnlyList<FlowPlan> Plans)> AccountFlows()
    {
        yield return (DemoRoster.TenantId,
        [
            new("fengyu", TemplateChannel.Email, MessageTemplateCodes.Welcome, null, false, 119.8, DemoSend.Sent),
            new("zhaolei", TemplateChannel.Email, MessageTemplateCodes.Welcome, null, false, 44.7, DemoSend.Sent),
            new("wangfang", TemplateChannel.Email, MessageTemplateCodes.EmailVerificationCode, "验证邮箱", true, 3.2, DemoSend.Sent),
            new("lina", TemplateChannel.Email, MessageTemplateCodes.EmailVerificationCode, "验证邮箱", true, 9.6, DemoSend.Failed(_emailErrors[2])),
            new("xuming", TemplateChannel.Email, MessageTemplateCodes.EmailVerificationCode, "更换邮箱", true, 15.1, DemoSend.SentAfterRetry),
            new("pengfei", TemplateChannel.Email, MessageTemplateCodes.EmailVerificationCode, "验证邮箱", true, 21.4, DemoSend.Cancelled),
            new("tangmin", TemplateChannel.Email, MessageTemplateCodes.EmailLoginCode, null, false, 0.4, DemoSend.Sent),
            new("hanbing", TemplateChannel.Email, MessageTemplateCodes.EmailLoginCode, null, false, 2.8, DemoSend.Sent),
            new("caixin", TemplateChannel.Email, MessageTemplateCodes.EmailLoginCode, null, false, 5.5, DemoSend.Failed(_emailErrors[0])),
            new("hr", TemplateChannel.Sms, MessageTemplateCodes.SmsLoginCode, null, false, 1.2, DemoSend.Sent),
            new("tangmin", TemplateChannel.Sms, MessageTemplateCodes.SmsLoginCode, null, false, 0.9, DemoSend.Failed(_smsErrors[0])),
            new("hanbing", TemplateChannel.Sms, MessageTemplateCodes.SmsLoginCode, null, false, 6.3, DemoSend.Cancelled),
            new("songtao", TemplateChannel.Sms, MessageTemplateCodes.SmsLoginCode, null, false, 13.7, DemoSend.Sent),
            new("lead", TemplateChannel.Sms, MessageTemplateCodes.SmsVerificationCode, "验证手机号", true, 8.1, DemoSend.Sent),
            new("luoqian", TemplateChannel.Sms, MessageTemplateCodes.SmsVerificationCode, "更换手机号", true, 17.5, DemoSend.Failed(_smsErrors[1])),
        ]);
        yield return (TenantIds.Platform,
        [
            new("platform.ops", TemplateChannel.Email, MessageTemplateCodes.EmailLoginCode, null, false, 0.7, DemoSend.Sent),
            new("platform.support", TemplateChannel.Email, MessageTemplateCodes.EmailLoginCode, null, false, 4.2, DemoSend.Sent),
            new("platform.audit", TemplateChannel.Email, MessageTemplateCodes.EmailLoginCode, null, false, 10.9, DemoSend.Failed(_emailErrors[1])),
            new(SeedOptions.SuperAdminUserName, TemplateChannel.Email, MessageTemplateCodes.EmailVerificationCode, "验证邮箱", true, 26.0, DemoSend.Sent),
            new("platform.dev", TemplateChannel.Email, MessageTemplateCodes.EmailVerificationCode, "验证邮箱", true, 58.0, DemoSend.Cancelled),
            new("platform.ops", TemplateChannel.Sms, MessageTemplateCodes.SmsLoginCode, null, false, 1.9, DemoSend.Sent),
            new("platform.support", TemplateChannel.Sms, MessageTemplateCodes.SmsLoginCode, null, false, 7.4, DemoSend.SentAfterRetry),
            new("platform.ops", TemplateChannel.Sms, MessageTemplateCodes.SmsVerificationCode, "更换手机号", true, 24.3, DemoSend.Cancelled),
            new("platform.audit", TemplateChannel.Sms, MessageTemplateCodes.SmsLoginCode, null, false, 11.2, DemoSend.Failed(_smsErrors[2])),
        ]);
        yield return (SampleTenantId,
        [
            new("zhoumin", TemplateChannel.Email, MessageTemplateCodes.Welcome, null, false, 28.0, DemoSend.Sent),
            new("qianlei", TemplateChannel.Email, MessageTemplateCodes.Welcome, null, false, 27.5, DemoSend.Sent),
            new("sunli", TemplateChannel.Email, MessageTemplateCodes.EmailLoginCode, null, false, 2.0, DemoSend.Sent),
            new("wuqiang", TemplateChannel.Sms, MessageTemplateCodes.SmsLoginCode, null, false, 3.6, DemoSend.Sent),
        ]);
    }

    /// <summary>
    /// 拼出新机器人的出站审计
    /// </summary>
    /// <remarks>
    /// 回复命令、发文件、被踢出群与限流各有一些
    /// </remarks>
    /// <param name="bots">这次新写下的机器人</param>
    /// <param name="now">此刻</param>
    /// <returns>审计行（未写库）</returns>
    private List<SysTelegramMessage> TelegramAudit(IReadOnlyList<SysTelegramBot> bots, DateTimeOffset now)
    {
        var rows = new List<SysTelegramMessage>();
        foreach (var bot in bots)
        {
            // 按机器人名挑一组调用，已下线的那个没有
            (string Method, string Type, string Content, bool Success, int? ErrorCode, string? Error, double DaysAgo)[] calls = bot.Name switch
            {
                OpsBotName =>
                [
                    ("sendMessage", "text", "当前状态：服务正常，排队消息 0 条。", true, null, null, 0.6),
                    ("sendMessage", "text", "已收到绑定请求，等待管理员在后台确认。", true, null, null, 2.3),
                    ("sendDocument", "document", "12 月第一周运维周报.pdf", true, null, null, 5.1),
                    ("sendMessage", "text", "可用命令：/status 查看状态，/bind 绑定本群。", true, null, null, 8.4),
                    ("sendMessage", "text", "当前状态：服务正常，排队消息 0 条。", false, 403, "Forbidden: bot was kicked from the supergroup chat", 12.7),
                    ("sendMessage", "text", "已收到绑定请求，等待管理员在后台确认。", false, 429, "Too Many Requests: retry after 5", 19.2),
                ],
                "xihan_alert_bot" =>
                [
                    ("sendMessage", "text", "【告警】对象存储访问延迟升高，已切换备用线路。", true, null, null, 36.5),
                    ("sendMessage", "text", "【恢复】对象存储访问恢复正常。", true, null, null, 36.4),
                ],
                _ => [],
            };
            var index = 0;
            foreach (var (method, type, content, success, errorCode, error, daysAgo) in calls)
            {
                var sentAt = now.AddDays(-daysAgo);
                rows.Add(new SysTelegramMessage
                {
                    Id = ids.NewId(),
                    BotName = bot.Name,
                    BotId = bot.Id,
                    ChatId = -1001000000001 - (index % 2),
                    ApiMethod = method,
                    MessageType = type,
                    Content = content,
                    ParseMode = type == "text" ? "HTML" : null,
                    TelegramMessageId = success ? 4200 + index : null,
                    Success = success,
                    ErrorCode = errorCode,
                    ErrorMessage = error,
                    ElapsedMs = success ? 180 + (index * 37) : 5200,
                    SentAt = sentAt,
                    CreatedAt = sentAt,
                });
                index++;
            }
        }

        return rows;
    }

    /// <summary>
    /// 收集一侧能绑定 Telegram 群的主体
    /// </summary>
    /// <param name="context">这一侧的调用</param>
    /// <param name="side">一侧</param>
    /// <param name="owners">找到的主体补进这里</param>
    /// <returns>哪类主体查询失败就返回那个失败</returns>
    private static async ValueTask<Result> CollectOwnersAsync(InvocationContext context, string side, List<(string Side, string Kind, TelegramBindingOwnerOption Owner)> owners)
    {
        // 各业务包登记的每类主体取前 5 个
        foreach (var owner in context.Services.GetServices<ITelegramBindingOwner>())
        {
            var found = await owner.SearchAsync(new TelegramBindingOwnerQuery(null, null, 5), context).ConfigureAwait(false);
            if (!found.TryGetValue(out var options))
            {
                return found.Error!;
            }

            owners.AddRange(options.Select(o => (side, owner.Kind, o)));
        }

        return Result.Success();
    }

    /// <summary>
    /// 给收集到的主体写演示群绑定
    /// </summary>
    /// <remarks>
    /// 绑定的几种状态轮着来：已生效、等确认、绑定码未用（有效与已过期）
    /// </remarks>
    /// <param name="context">平台一侧的调用</param>
    /// <param name="owners">可绑定的主体</param>
    /// <param name="now">此刻</param>
    /// <returns>总是成功</returns>
    private async ValueTask<Result> WriteBindingsAsync(InvocationContext context, IReadOnlyList<(string Side, string Kind, TelegramBindingOwnerOption Owner)> owners, DateTimeOffset now)
    {
        var connection = context.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysTelegramChatBinding));
        var bots = await context.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysTelegramBot)).Queryable<SysTelegramBot>()
            .Where(b => b.Name == OpsBotName && !b.IsDeleted).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        // 托管群绑定的演示机器人被删了，没有可绑的
        if (bots.Count == 0)
        {
            return Result.Success();
        }

        var botId = bots[0].Id;
        var existing = await connection.Queryable<SysTelegramChatBinding>().Where(b => b.BotId == botId).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var rows = new List<SysTelegramChatBinding>();
        var index = 0;
        foreach (var (side, kind, owner) in owners)
        {
            // 写过的主体也占一个序号，别的主体轮到的状态不会因此错位
            var position = index++;
            if (existing.Any(b => b.OwnerTenantId == side && b.OwnerKind == kind && b.OwnerKey == owner.Key))
            {
                continue;
            }

            // 五个一轮：两个已生效、一个等确认、两个绑定码未用
            var status = (position % 5) switch
            {
                0 or 1 => TelegramChatBindingStatus.Active,
                2 => TelegramChatBindingStatus.AwaitingConfirmation,
                _ => TelegramChatBindingStatus.CodeIssued,
            };
            // 绑定码 30 分钟有效：一个刚生成 6 分钟、还能用，其余的都在几天前生成
            var created = status == TelegramChatBindingStatus.CodeIssued && position % 5 == 3 ? now.AddMinutes(-6) : now.AddDays(-(4 + (position * 3.5)));
            // 绑定码还没用过的，没有群、发起人与发起时间
            var requested = status == TelegramChatBindingStatus.CodeIssued ? (DateTimeOffset?)null : created.AddMinutes(12);
            var chatId = status == TelegramChatBindingStatus.CodeIssued ? (long?)null : -1002000000000 - position;
            rows.Add(new SysTelegramChatBinding
            {
                Id = ids.NewId(),
                OwnerTenantId = side,
                BotId = botId,
                OwnerKind = kind,
                OwnerKey = owner.Key,
                OwnerName = owner.Label.Length <= 256 ? owner.Label : owner.Label[..256],
                Status = status,
                CodeHash = status == TelegramChatBindingStatus.CodeIssued ? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(RandomNumberGenerator.GetHexString(16)))) : null,
                CodeExpiresAt = created.AddMinutes(30),
                ChatId = chatId,
                ChatTitle = chatId is null ? null : $"{owner.Label} 对接群",
                RequestedBy = chatId is null ? null : 200000000 + position,
                RequestedAt = requested,
                ConfirmedAt = status == TelegramChatBindingStatus.Active ? requested!.Value.AddMinutes(25) : null,
                Remark = position % 5 == 4 ? "绑定码过期未使用，可以撤销后重新生成。" : null,
                CreatedAt = created,
            });
        }

        await DemoSeedRows.InsertAsync(context, rows).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 这次新写下的配置与机器人
    /// </summary>
    private sealed class Fresh
    {
        /// <summary>
        /// 各侧新写下的缺省邮件配置的 ID，按侧索引
        /// </summary>
        public Dictionary<string, Guid> EmailDefaults { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// 各侧新写下的缺省短信配置，按侧索引
        /// </summary>
        public Dictionary<string, SysSmsConfig> SmsDefaults { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// 新写下的 Telegram 机器人
        /// </summary>
        public List<SysTelegramBot> TelegramBots { get; } = [];

        /// <summary>
        /// 是否有要连带首写的发送记录或审计
        /// </summary>
        public bool HasRecords => EmailDefaults.Count > 0 || SmsDefaults.Count > 0 || TelegramBots.Count > 0;
    }

    /// <summary>
    /// 一份演示邮件配置
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="Code">编码（一侧之内首写的业务键）</param>
    /// <param name="Name">名称</param>
    /// <param name="Host">SMTP 主机</param>
    /// <param name="Port">端口</param>
    /// <param name="UseSsl">是否加密连接</param>
    /// <param name="AcceptInvalidCertificate">是否接受无效证书</param>
    /// <param name="From">发件地址</param>
    /// <param name="FromName">发件人名称</param>
    /// <param name="UserName">登录名，空即不认证、也没有密码</param>
    /// <param name="IsDefault">是否这一侧的缺省</param>
    /// <param name="IsEnabled">是否启用</param>
    /// <param name="Order">排序</param>
    /// <param name="Remark">备注</param>
    /// <param name="CreatedDaysAgo">创建距今的天数</param>
    private sealed record EmailPlan(string Owner, string Code, string Name, string Host, int Port, bool UseSsl, bool AcceptInvalidCertificate, string From, string? FromName, string? UserName, bool IsDefault, bool IsEnabled, int Order, string? Remark, int CreatedDaysAgo);

    /// <summary>
    /// 一份演示短信配置
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="Code">编码（一侧之内首写的业务键）</param>
    /// <param name="Name">名称</param>
    /// <param name="Provider">服务商</param>
    /// <param name="AccessKeyId">访问密钥 ID（占位值）</param>
    /// <param name="SdkAppId">短信应用 ID，只有腾讯云要</param>
    /// <param name="SignName">短信签名</param>
    /// <param name="Region">地域</param>
    /// <param name="TemplateMap">模板编码到服务商模板的映射（JSON），空即调用服务商之前就失败</param>
    /// <param name="IsDefault">是否这一侧的缺省</param>
    /// <param name="IsEnabled">是否启用</param>
    /// <param name="Order">排序</param>
    /// <param name="Remark">备注</param>
    /// <param name="CreatedDaysAgo">创建距今的天数</param>
    private sealed record SmsPlan(string Owner, string Code, string Name, SmsProvider Provider, string AccessKeyId, string? SdkAppId, string SignName, string? Region, string? TemplateMap, bool IsDefault, bool IsEnabled, int Order, string? Remark, int CreatedDaysAgo);

    /// <summary>
    /// 一份演示机器人配置
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="Code">编码（一侧之内首写的业务键）</param>
    /// <param name="Name">名称</param>
    /// <param name="Provider">服务商</param>
    /// <param name="Webhook">Webhook 地址（令牌是占位值）</param>
    /// <param name="Secret">签名密钥，空即不加签</param>
    /// <param name="Keyword">安全关键词，发送时放在消息第一行，空即不用</param>
    /// <param name="IsDefault">是否这一侧这个服务商的缺省</param>
    /// <param name="IsEnabled">是否启用</param>
    /// <param name="Order">排序</param>
    /// <param name="CreatedDaysAgo">创建距今的天数</param>
    private sealed record BotPlan(string Owner, string Code, string Name, BotProvider Provider, string Webhook, string? Secret, string? Keyword, bool IsDefault, bool IsEnabled, int Order, int CreatedDaysAgo);

    /// <summary>
    /// 一条演示消息模板
    /// </summary>
    /// <param name="Owner">所属侧</param>
    /// <param name="Code">编码，租户的与平台同编码即覆盖平台的</param>
    /// <param name="Channel">渠道</param>
    /// <param name="Name">名称</param>
    /// <param name="Subject">主题（短信与机器人为空）</param>
    /// <param name="Content">正文</param>
    /// <param name="ContentFormat">正文格式</param>
    /// <param name="Description">说明，写明可用的变量</param>
    /// <param name="IsEnabled">是否启用</param>
    /// <param name="Order">排序</param>
    /// <param name="Remark">备注</param>
    /// <param name="CreatedDaysAgo">创建距今的天数</param>
    private sealed record TemplatePlan(string Owner, string Code, TemplateChannel Channel, string Name, string? Subject, string Content, NotificationContentFormat ContentFormat, string? Description, bool IsEnabled, int Order, string? Remark, int CreatedDaysAgo);

    /// <summary>
    /// 一个演示 Telegram 机器人
    /// </summary>
    /// <param name="Name">名称（首写的业务键）</param>
    /// <param name="Token">令牌（占位值）</param>
    /// <param name="AdminUsers">管理员的 Telegram 用户 ID，逗号分隔</param>
    /// <param name="AllowedGroups">放行的群 ID，逗号分隔，空即拒收群消息</param>
    /// <param name="Commands">放行的命令，逗号分隔，空即不限</param>
    /// <param name="FallbackReply">是否对认不出的消息兜底回复</param>
    /// <param name="BroadcastChats">广播群的 ID，逗号分隔</param>
    /// <param name="IsEnabled">是否启用</param>
    /// <param name="Order">排序</param>
    /// <param name="Remark">备注</param>
    /// <param name="CreatedDaysAgo">创建距今的天数</param>
    private sealed record TelegramPlan(string Name, string Token, string? AdminUsers, string? AllowedGroups, string? Commands, bool FallbackReply, string? BroadcastChats, bool IsEnabled, int Order, string? Remark, int CreatedDaysAgo);

    /// <summary>
    /// 一条演示中转规则
    /// </summary>
    /// <param name="BotName">用哪个机器人</param>
    /// <param name="SourceChatId">来源群</param>
    /// <param name="SourceSenders">来源群里听谁的，逗号分隔</param>
    /// <param name="Pattern">只转哪些，空即全转</param>
    /// <param name="TargetChatId">目标群</param>
    /// <param name="TargetSenders">目标群里等谁回，逗号分隔</param>
    /// <param name="Template">发过去的写法</param>
    /// <param name="WaitMinutes">等回复的分钟数</param>
    /// <param name="NotifyOnTimeout">没等到时是否在来源群里提示</param>
    /// <param name="AcceptUnquoted">没引用的回复是否也算</param>
    /// <param name="IsEnabled">是否启用</param>
    /// <param name="Remark">备注</param>
    /// <param name="CreatedDaysAgo">创建距今的天数</param>
    private sealed record RelayPlan(string BotName, long SourceChatId, string SourceSenders, string? Pattern, long TargetChatId, string TargetSenders, string Template, int WaitMinutes, bool NotifyOnTimeout, bool AcceptUnquoted, bool IsEnabled, string? Remark, int CreatedDaysAgo);

    /// <summary>
    /// 一条账号类发送
    /// </summary>
    /// <param name="UserName">收件人的登录名</param>
    /// <param name="Channel">渠道：邮件或短信</param>
    /// <param name="Code">模板编码</param>
    /// <param name="Title">验证码的用途标题，登录验证码与欢迎邮件为空</param>
    /// <param name="ByUser">是否由本人发起</param>
    /// <param name="DaysAgo">发送距今的天数</param>
    /// <param name="Send">发送结果</param>
    private sealed record FlowPlan(string UserName, TemplateChannel Channel, string Code, string? Title, bool ByUser, double DaysAgo, DemoSend Send);
}
