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
using XiHan.BasicApp.Runtime.Security;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Seeds;

/// <summary>
/// 演示渠道种子：邮件、短信与机器人配置，消息模板，Telegram 机器人与群绑定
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

    private const string SmsTemplateMap = """{"auth-sms-login-code":"SMS_100000001","auth-sms-verification-code":"SMS_100000002","notification-sms":"SMS_100000003"}""";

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
            """, true, "覆盖平台同编码模板。变量：title=通知标题, content=通知内容, link=链接, brand=品牌名", true, 50, null, 120),
        new(DemoRoster.TenantId, MessageTemplateCodes.Welcome, TemplateChannel.Email, "注册欢迎邮件（演示租户）", "欢迎加入演示租户", """
            <p>{{user_name}}，您好！</p>
            <p>欢迎加入演示租户。请先在「个人中心」完善资料、修改初始密码，再到「工作台」查看待办与通知。</p>
            <p style='color:#9ca3af;'>人力资源部</p>
            """, true, "覆盖平台同编码模板。变量：user_name=姓名, brand=品牌名", true, 30, null, 118),
        new(DemoRoster.TenantId, NotificationService.SmsTemplate, TemplateChannel.Sms, "系统通知短信（演示租户）", null, "【演示租户】您有一条新通知：{{title}}，请登录工作台查看。", false, "覆盖平台同编码模板。变量：title=通知标题", true, 55, null, 116),
        new(DemoRoster.TenantId, MessageTemplateCodes.EmailLoginCode, TemplateChannel.Email, "登录验证码邮件（演示租户，已停用）", "【演示租户】登录验证码 {{code}}", "<p>您的登录验证码是 <strong>{{code}}</strong>，{{minutes}} 分钟内有效。</p>", true, "停用的覆盖：发送时退回平台同编码模板", false, 10, "样式未通过品牌审核，先停用。", 75),
        new(DemoRoster.TenantId, "demo-weekly-report", TemplateChannel.Email, "周报提醒邮件", "【{{brand}}】请于周五 18:00 前提交本周周报", "<p>{{user_name}}，您好：</p><p>本周周报还未提交，请在周五 18:00 前到「工作台 › 周报」填写。</p>", true, "变量：user_name=姓名, brand=品牌名", true, 100, null, 64),
        new(DemoRoster.TenantId, "demo-meeting-reminder", TemplateChannel.Sms, "会议提醒短信（已停用）", null, "【演示租户】{{meeting}} 将于 {{time}} 开始，地点 {{room}}，请准时参加。", false, "变量：meeting=会议名称, time=开始时间, room=会议室", false, 110, "改用站内通知提醒，短信停用。", 52),
        new(DemoRoster.TenantId, "demo-release-bot", TemplateChannel.Bot, "版本发布机器人消息", null, "【版本发布】{{title}}{{ if content }}\n\n{{content}}{{ end }}", false, "变量：title=版本与标题, content=发布说明", true, 120, null, 40),
        new(TenantIds.Platform, "platform-tenant-expiring", TemplateChannel.Email, "租户到期提醒邮件", "【{{brand}}】{{tenant_name}} 将于 {{days}} 天后到期", "<p>{{tenant_name}} 的管理员，您好：</p><p>贵租户的服务将于 {{days}} 天后到期，到期后成员将无法登录。如需续费请联系客户经理。</p>", true, "变量：tenant_name=租户名称, days=剩余天数, brand=品牌名", true, 70, null, 150),
        new(TenantIds.Platform, "platform-maintenance-sms", TemplateChannel.Sms, "维护通知短信（已停用）", null, "【{{brand}}】平台将于 {{time}} 进行维护，预计 {{minutes}} 分钟。", false, "变量：time=开始时间, minutes=时长, brand=品牌名", false, 80, "维护通知改走站内信与机器人。", 140),
        new(TenantIds.Platform, "platform-incident-bot", TemplateChannel.Bot, "故障通报机器人消息", null, "【故障通报】{{title}}\n影响范围：{{scope}}\n处理人：{{owner}}", false, "变量：title=故障标题, scope=影响范围, owner=处理人", true, 90, null, 130),
        new(SampleTenantId, NotificationService.EmailTemplate, TemplateChannel.Email, "系统通知邮件（示例科技）", "【示例科技】{{title}}", "<h3>{{title}}</h3><div style='white-space:pre-wrap;'>{{content}}</div><p style='color:#9ca3af;'>示例科技有限公司 · IT 部</p>", true, "覆盖平台同编码模板。变量：title=通知标题, content=通知内容", true, 50, null, 100),
    ];

    private static readonly TelegramPlan[] _telegram =
    [
        new(OpsBotName, "7000000001:demo-placeholder-token-ops", "100000001,100000002", "-1001000000001,-1001000000002", "start,help,bind,status", true, null, true, 0, "演示数据：令牌是占位值。平台参数 notification.telegram 打开后才会启动；没有广播群，群发不经它外发。", 90),
        new("xihan_alert_bot", "7000000002:demo-placeholder-token-alert", "100000001", "-1001000000003", "start,help", false, "-1001000000003", false, 10, "告警广播机器人，告警改走钉钉后停用。", 60),
        new("xihan_legacy_bot", "7000000003:demo-placeholder-token-legacy", null, null, null, false, null, false, 90, "旧版客服机器人，已下线。", 150),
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

    private async ValueTask<Result> WriteConfigsAsync(InvocationContext context, DateTimeOffset now, Fresh fresh)
    {
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        var cancellationToken = context.CancellationToken;
        var owners = new[] { TenantIds.Platform, DemoRoster.TenantId, SampleTenantId };

        var emails = await unitOfWork.ConnectionFor(typeof(SysEmailConfig)).Queryable<SysEmailConfig>().Where(c => owners.Contains(c.OwnerTenantId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var emailRows = new List<SysEmailConfig>();
        foreach (var plan in _emails.Where(p => !emails.Any(c => c.OwnerTenantId == p.Owner && c.Code == p.Code)))
        {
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
            if (isDefault)
            {
                fresh.EmailDefaults[plan.Owner] = row.Id;
            }
        }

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
                Name = plan.Name,
                Subject = plan.Subject,
                Content = plan.Content,
                IsHtml = plan.IsHtml,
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
        var entries = context.Services.GetRequiredService<MessageTemplateEntries>();
        foreach (var template in templateRows)
        {
            await entries.InvalidateAsync(template.OwnerTenantId, template.Channel, template.Code, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    private async ValueTask<Result> WriteRecordsAsync(InvocationContext context, DateTimeOffset now, Fresh fresh)
    {
        var emails = new List<SysEmail>();
        var sms = new List<SysSms>();
        foreach (var (side, plans) in AccountFlows())
        {
            var users = await DemoSeedRows.UsersAsync(context, side).ConfigureAwait(false);
            foreach (var plan in plans)
            {
                if (!users.TryGetValue(plan.UserName, out var user))
                {
                    continue;
                }

                var isEmail = plan.Channel == TemplateChannel.Email;
                if ((isEmail ? !fresh.EmailDefaults.ContainsKey(side) || user.Email is null : !fresh.SmsDefaults.ContainsKey(side) || user.PhoneNumber is null))
                {
                    continue;
                }

                // 验证码按登录名固定，发完即从记录里清掉，不会被谁拿去用
                var code = (100000 + (DemoSeedRows.Bucket(plan.Code, plan.UserName) * 8999)).ToString(CultureInfo.InvariantCulture);
                List<KeyValuePair<string, string?>> parameters = plan.Code == MessageTemplateCodes.Welcome
                    ? [new("user_name", user.DisplayName)]
                    : [new("code", code), new("minutes", "10")];
                if (plan.Title is { } title)
                {
                    parameters.Add(new("title", title));
                }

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

    // 账号类发送：验证码（登录、验证或更换联系方式）与注册欢迎邮件；主题按真实模板渲染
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

    // 机器人的出站审计：回复命令、发文件、被踢出群与限流各有一些
    private List<SysTelegramMessage> TelegramAudit(IReadOnlyList<SysTelegramBot> bots, DateTimeOffset now)
    {
        var rows = new List<SysTelegramMessage>();
        foreach (var bot in bots)
        {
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

    private static async ValueTask<Result> CollectOwnersAsync(InvocationContext context, string side, List<(string Side, string Kind, TelegramBindingOwnerOption Owner)> owners)
    {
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

    // 绑定的几种状态轮着来：已生效、等确认、绑定码未用（有效与已过期）
    private async ValueTask<Result> WriteBindingsAsync(InvocationContext context, IReadOnlyList<(string Side, string Kind, TelegramBindingOwnerOption Owner)> owners, DateTimeOffset now)
    {
        var connection = context.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysTelegramChatBinding));
        var bots = await context.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysTelegramBot)).Queryable<SysTelegramBot>()
            .Where(b => b.Name == OpsBotName && !b.IsDeleted).ToListAsync(context.CancellationToken).ConfigureAwait(false);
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
            var position = index++;
            if (existing.Any(b => b.OwnerTenantId == side && b.OwnerKind == kind && b.OwnerKey == owner.Key))
            {
                continue;
            }

            var status = (position % 5) switch
            {
                0 or 1 => TelegramChatBindingStatus.Active,
                2 => TelegramChatBindingStatus.AwaitingConfirmation,
                _ => TelegramChatBindingStatus.CodeIssued,
            };
            var created = status == TelegramChatBindingStatus.CodeIssued && position % 5 == 3 ? now.AddMinutes(-6) : now.AddDays(-(4 + (position * 3.5)));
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

    private sealed class Fresh
    {
        public Dictionary<string, Guid> EmailDefaults { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, SysSmsConfig> SmsDefaults { get; } = new(StringComparer.Ordinal);

        public List<SysTelegramBot> TelegramBots { get; } = [];

        public bool HasRecords => EmailDefaults.Count > 0 || SmsDefaults.Count > 0 || TelegramBots.Count > 0;
    }

    private sealed record EmailPlan(string Owner, string Code, string Name, string Host, int Port, bool UseSsl, bool AcceptInvalidCertificate, string From, string? FromName, string? UserName, bool IsDefault, bool IsEnabled, int Order, string? Remark, int CreatedDaysAgo);

    private sealed record SmsPlan(string Owner, string Code, string Name, SmsProvider Provider, string AccessKeyId, string? SdkAppId, string SignName, string? Region, string? TemplateMap, bool IsDefault, bool IsEnabled, int Order, string? Remark, int CreatedDaysAgo);

    private sealed record BotPlan(string Owner, string Code, string Name, BotProvider Provider, string Webhook, string? Secret, string? Keyword, bool IsDefault, bool IsEnabled, int Order, int CreatedDaysAgo);

    private sealed record TemplatePlan(string Owner, string Code, TemplateChannel Channel, string Name, string? Subject, string Content, bool IsHtml, string? Description, bool IsEnabled, int Order, string? Remark, int CreatedDaysAgo);

    private sealed record TelegramPlan(string Name, string Token, string? AdminUsers, string? AllowedGroups, string? Commands, bool FallbackReply, string? BroadcastChats, bool IsEnabled, int Order, string? Remark, int CreatedDaysAgo);

    private sealed record FlowPlan(string UserName, TemplateChannel Channel, string Code, string? Title, bool ByUser, double DaysAgo, DemoSend Send);
}
