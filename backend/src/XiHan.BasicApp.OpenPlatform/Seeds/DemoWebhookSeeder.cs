// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Organization;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;
using XiHan.BasicApp.Runtime.Security;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Webhooks;
using XiHan.Framework.Protocols.Webhooks.Inbound;
using XiHan.Framework.Protocols.Webhooks.Receivers;

namespace XiHan.BasicApp.OpenPlatform.Seeds;

/// <summary>
/// 演示 Webhook 种子
/// </summary>
/// <remarks>
/// 号段 900 + 56，<c>BasicApp:Seed:EnableDemoData</c> 打开才写。出站订阅平台与主演示租户两侧都有，覆盖启用、停用与连续失败后自动停用，订阅的都是 Contracts 的公开事件；
/// 每个订阅带近 30 天的投递记录，只有终态：成功（含重试后成功与手工重推）、重试用尽或触发自动停用的失败（状态码、成功标记不符、超时、网络、出站策略拦截）、订阅停用后取消
/// 没有等待中的投递：投递靠延迟消息排期，这里不排期，所以不会有请求真的发出去。入站报文是 Telegram 接收方的已处理、签名不符、重复推送、处理失败与已验签未处理
/// 地址都在 <c>example.com</c> 下，事件数据按名册里的人、部门与租户拼出，同一事件投给几个订阅时共用事件 ID 与请求体；订阅的签名密钥是随机值，原文不留
/// 时间按演示时间线回写（投递与入站报文按时间分表），所以经工作单元的连接直接插入；运营数据只首写：订阅按一侧与名称（含已删除的），
/// 投递只随新写的订阅一起写，入站报文只在演示订阅一个都还没有时写，写过就不再碰
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="unitOfWork">工作单元</param>
/// <param name="secrets">密钥保护</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoWebhookSeeder(
    IRepository<SysUser, Guid> users,
    ITenantScopeRunner runner,
    SqlSugarUnitOfWork unitOfWork,
    ISecretProtector secrets,
    SeedOptions options,
    TimeProvider clock,
    IIdGenerator<Guid> ids) : ISeeder
{
    // 接收方是 Notification 的 Telegram 机器人：类型、签名头与它的错误码、消息键
    private const string TelegramKind = "telegram";
    private const string TelegramSecretHeader = "X-Telegram-Bot-Api-Secret-Token";
    private const string TelegramUpdateInvalid = "NOTIFICATION_VALIDATION_018";
    private const string TelegramUpdateInvalidKey = "notification.telegram.update_invalid";
    private const string TelegramBotNotRunning = "NOTIFICATION_UNAVAILABLE_005";
    private const string TelegramBotNotRunningKey = "notification.telegram.bot_not_running";
    private const string DemoBot = "xihan_demo_bot";
    private const string OpsBot = "xihan_ops_bot";
    private const string TelegramAddress = "149.154.167.220";

    private static readonly DemoSubscription[] _subscriptions =
    [
        new("crm", TenantIds.Platform, SeedOptions.SuperAdminUserName, "租户开通同步到 CRM", "https://crm.example.com/webhooks/xihan/tenant-created", [Topics.TenancyTenantCreated], WebhookSubscriptionStatus.Enabled, 27),
        new("archive", TenantIds.Platform, "platform.audit", "平台账号变更推送到审计归档", "https://archive.example.com/hooks/accounts", [Topics.IdentityUserCreated, Topics.IdentityUserStatusChanged], WebhookSubscriptionStatus.Disabled, 26, Remark: "归档系统迁移中，暂停推送"),
        new("alert", TenantIds.Platform, "platform.ops", "运维告警机器人", "https://alert.example.com/robot/xihan", [Topics.TenancyTenantCreated], WebhookSubscriptionStatus.AutoDisabled, 25, SuccessText: "\"errcode\":0", Remark: "机器人令牌过期后连续失败，已自动停用"),
        new("mailer", TenantIds.Platform, "platform.support", "新租户欢迎邮件服务", "https://mailer.example.com/hooks/tenant-created", [Topics.TenancyTenantCreated], WebhookSubscriptionStatus.Disabled, 21, Remark: "改由通知中心发欢迎邮件"),
        new("erp", DemoRoster.TenantId, DemoRoster.AdminUserName, "通讯录同步到 ERP", "https://erp.example.com/api/webhooks/directory", [Topics.IdentityUserCreated, Topics.IdentityUserStatusChanged, Topics.OrganizationMembershipChanged], WebhookSubscriptionStatus.Enabled, 27),
        new("oa", DemoRoster.TenantId, DemoRoster.AdminUserName, "审批结果回写 OA", "https://oa.example.com/open/webhooks/approval", [Topics.WorkflowApprovalCompleted], WebhookSubscriptionStatus.Enabled, 26, SuccessText: "SUCCESS"),
        new("wecom", DemoRoster.TenantId, "lead", "待办提醒推送到企业微信", "https://wecom.example.com/hooks/xihan/todo", [Topics.WorkflowTaskCreated, Topics.WorkflowTaskTransferred, Topics.WorkflowTaskUrged], WebhookSubscriptionStatus.Enabled, 24),
        new("flow", DemoRoster.TenantId, "songtao", "流程退回与撤销通知", "https://notify.example.com/webhooks/flow", [Topics.WorkflowTaskRemoved, Topics.WorkflowTaskReturned, Topics.WorkflowTaskRevoked], WebhookSubscriptionStatus.Disabled, 22, Remark: "改用站内信通知"),
        new("hr-legacy", DemoRoster.TenantId, "hr", "旧版 HR 系统对接", "https://hr-legacy.example.com/notify/user", [Topics.IdentityUserCreated], WebhookSubscriptionStatus.AutoDisabled, 25, Remark: "旧系统下线后接口返回 404，已自动停用"),
        new("bi", DemoRoster.TenantId, "manager", "审批与办结统计", "https://bi.example.com/ingest/workflow", [Topics.WorkflowApprovalCompleted, Topics.WorkflowTaskCompleted], WebhookSubscriptionStatus.Enabled, 20),
        new("door", DemoRoster.TenantId, DemoRoster.AdminUserName, "门禁系统同步", "https://door.example.com/api/hooks/xihan", [Topics.IdentityUserStatusChanged, Topics.OrganizationMembershipChanged], WebhookSubscriptionStatus.Enabled, 9),
    ];

    /// <inheritdoc />
    public string Name => "openplatform.demo-webhooks";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 56;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 演示数据开关没打开，什么都不写
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var ct = context.CancellationToken;
        var now = clock.GetUtcNow();

        // 部门在租户库：另起调用、用自己的连接，放在本调用读写库之前
        Dictionary<string, Guid> departments = [];
        var read = await runner.RunAsync(DemoRoster.TenantId, async ctx =>
        {
            var found = await ctx.Services.GetRequiredService<IOrganizationDirectory>().DepartmentsAsync(ctx).ConfigureAwait(false);
            departments = found.ToDictionary(static d => d.Code, static d => d.Id, StringComparer.Ordinal);
            return Result.Success();
        }, ct).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read;
        }

        // 订阅只首写：同一侧有过同名的（含已删除的）就不再写；演示订阅一个都没写过才算首次，入站报文只在首次写
        var client = unitOfWork.ConnectionFor(typeof(SysWebhookSubscription));
        string[] sides = [TenantIds.Platform, DemoRoster.TenantId];
        var existing = (await client.Queryable<SysWebhookSubscription>().Where(s => sides.Contains(s.OwnerTenantId)).Select(s => new { s.OwnerTenantId, s.Name }).ToListAsync(ct).ConfigureAwait(false))
            .Select(static s => (s.OwnerTenantId, s.Name)).ToHashSet();
        var firstRun = !_subscriptions.Any(s => existing.Contains((s.Side, s.Name)));

        // 订阅的所属账号与事件数据里的人都按注册地和登录名取
        var people = (await users.ListAsync(
                EntityQuery.All<SysUser>().Where(new Specification<SysUser>(static u => u.HomeTenantId == DemoRoster.TenantId || u.HomeTenantId == TenantIds.Platform)),
                ct).ConfigureAwait(false))
            .ToDictionary(static u => (u.HomeTenantId, u.UserName));
        var plan = new Plan(now, people, departments, ids);
        var subscriptions = new List<SysWebhookSubscription>();
        foreach (var demo in _subscriptions.Where(s => !existing.Contains((s.Side, s.Name))))
        {
            // 所属账号不在库里，这条订阅没法归属，跳过
            if (!people.TryGetValue((demo.Side, demo.Owner), out var owner))
            {
                continue;
            }

            var subscription = new SysWebhookSubscription
            {
                Id = ids.NewId(),
                ConcurrencyStamp = Stamp(),
                CreatedAt = now.AddDays(-demo.CreatedDaysAgo),
                OwnerTenantId = demo.Side,
                UserId = owner.Id,
                Name = demo.Name,
                Url = demo.Url,
                EventTypes = string.Join(' ', demo.Events.Order(StringComparer.Ordinal)),
                Status = demo.Status,
                SigningSecret = secrets.Protect(WebhookSubscriptionService.SecretPurpose, WebhookProtocol.NewSecret()),
                SuccessText = demo.SuccessText,
                Remark = demo.Remark,
            };
            // 投递记录随新写的订阅排出，连续失败数与自动停用时刻一并写回订阅
            plan.Deliveries(demo.Key, subscription);
            subscriptions.Add(subscription);
        }

        // 下面经连接直接插入、不走仓储，先确保事务已经打开；投递与入站报文按时间分表写入
        await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
        if (subscriptions.Count > 0)
        {
            await client.Insertable(subscriptions).ExecuteCommandAsync(ct).ConfigureAwait(false);
        }

        if (plan.Rows.Count > 0)
        {
            await unitOfWork.ConnectionFor(typeof(SysWebhookDelivery)).Insertable(plan.Rows).SplitTable().ExecuteCommandAsync().ConfigureAwait(false);
        }

        if (firstRun)
        {
            await unitOfWork.ConnectionFor(typeof(SysInboundWebhook)).Insertable(InboundWebhooks(now)).SplitTable().ExecuteCommandAsync().ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 新的并发戳
    /// </summary>
    /// <remarks>
    /// 直接插入不经仓储，并发戳要自己给
    /// </remarks>
    /// <returns>32 位十六进制文本</returns>
    private static string Stamp() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// 两个 Telegram 机器人收到的演示报文
    /// </summary>
    /// <remarks>
    /// 覆盖正常处理、同一条 update 推了两次、签名头不对、报文不是 Update、机器人没在运行（重放过一次）、已验签但没记下结果
    /// </remarks>
    /// <param name="now">演示时间线的当前时刻</param>
    /// <returns>入站报文行，收到一次就是一行，重复推送的是两行</returns>
    private List<SysInboundWebhook> InboundWebhooks(DateTimeOffset now)
    {
        // 距今若干天的时刻
        DateTimeOffset At(double daysAgo) => now.AddDays(-daysAgo);
        var botDown = Error.Unavailable(TelegramBotNotRunning, TelegramBotNotRunningKey, MessageArguments.Of(("bot", OpsBot)));
        return
        [
            Processed(Inbound(At(24.1), DemoBot, Message(At(24.1), 81200101, "lin_siyuan", "/start")), 81200101, 1),
            Processed(Inbound(At(22.2), DemoBot, Message(At(22.2), 81200117, "lin_siyuan", "/bind")), 81200117, 1),
            Rejected(Inbound(At(20.0), DemoBot, Message(At(20.0), 81200126, "unknown_sender", "/start"), secret: null, remote: "203.0.113.45")),
            Processed(Inbound(At(19.3), DemoBot, Callback(81200140, "wang_jianguo", "approve:EXP-202611-0032")), 81200140, 1),
            Processed(Inbound(At(19.3).AddSeconds(31), DemoBot, Callback(81200140, "wang_jianguo", "approve:EXP-202611-0032")), 81200140, 1),
            Failed(Inbound(At(15.1), DemoBot, """{"ok":true,"result":[]}"""), Error.Validation(TelegramUpdateInvalid, TelegramUpdateInvalidKey), 1),
            Failed(Inbound(At(12.4), OpsBot, Message(At(12.4), 55300021, "ops_oncall", "/status")), botDown, 2),
            Processed(Inbound(At(9.2), DemoBot, Message(At(9.2), 81200188, "li_mingxuan", "/todo")), 81200188, 1),
            Rejected(Inbound(At(6.5), OpsBot, Message(At(6.5), 55300034, "ops_oncall", "/status"), secret: "rotated-before-update", remote: "198.51.100.23")),
            Processed(Inbound(At(5.3), OpsBot, Message(At(5.3), 55300041, "ops_oncall", "/alerts")), 55300041, 2),
            Processed(Inbound(At(3.1), DemoBot, Message(At(3.1), 81200215, "zhang_wei", "/todo")), 81200215, 1),
            Processed(Inbound(At(3.1).AddSeconds(58), DemoBot, Message(At(3.1), 81200215, "zhang_wei", "/todo")), 81200215, 1),
            Processed(Inbound(At(1.3), DemoBot, Callback(81200231, "lin_siyuan", "read:notice-202612-0007")), 81200231, 1),
            Verified(Inbound(At(1.0), DemoBot, Message(At(1.0), 81200236, "huang_li", "/help"))),
            Processed(Inbound(At(0.2), OpsBot, Message(At(0.2), 55300058, "ops_oncall", "/ack ALERT-1127")), 55300058, 1),
        ];
    }

    /// <summary>
    /// 一条刚存下、还没验签的入站报文
    /// </summary>
    /// <remarks>
    /// 经 <see cref="InboundWebhookCodec"/> 换成表行，打码与加密和真实收到的报文一样
    /// </remarks>
    /// <param name="receivedAt">接收时刻，主键的 UUID v7 也按它生成</param>
    /// <param name="bot">机器人的用户名，也是接收地址的子路径</param>
    /// <param name="body">请求体原文</param>
    /// <param name="secret">签名头的值；为空即没带签名头</param>
    /// <param name="remote">来源地址</param>
    /// <returns>状态为已存下的行</returns>
    private SysInboundWebhook Inbound(DateTimeOffset receivedAt, string bot, string body, string? secret = "xihan-demo-telegram-secret", string remote = TelegramAddress)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        List<KeyValuePair<string, string>> headers =
        [
            new("Host", "demo.example.com"),
            new("Content-Type", "application/json"),
            new("Content-Length", bytes.Length.ToString(CultureInfo.InvariantCulture)),
            new("Accept-Encoding", "gzip, deflate"),
        ];
        // 没带签名头的报文用来演示验签不通过
        if (secret is not null)
        {
            headers.Add(new(TelegramSecretHeader, secret));
        }

        var webhook = new InboundWebhook
        {
            Id = Guid.CreateVersion7(receivedAt).ToString("N"),
            Kind = TelegramKind,
            Method = "POST",
            Path = $"{WebhooksEndpointRouteBuilderExtensions.DefaultPrefix}/{TelegramKind}/{bot}",
            Subpath = bot,
            Headers = headers,
            Body = bytes,
            RemoteAddress = remote,
            ReceivedAt = receivedAt,
        };
        return InboundWebhookCodec.ToEntity(webhook, secrets, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)));
    }

    /// <summary>
    /// 把报文置为处理成功
    /// </summary>
    /// <remarks>
    /// 只处理一次的几十毫秒就完成，重放过的（尝试 2 次）隔了一小时才处理成
    /// </remarks>
    /// <param name="row">入站报文行，直接改它</param>
    /// <param name="updateId">update 的序号，与机器人名拼成业务键</param>
    /// <param name="attempts">处理次数，2 即重放过一次</param>
    /// <returns>传入的那一行</returns>
    private static SysInboundWebhook Processed(SysInboundWebhook row, long updateId, int attempts)
    {
        // 处理之前先要验签通过
        Verified(row);
        row.Status = InboundWebhookStatus.Succeeded;
        row.Attempts = attempts;
        row.BusinessKey = $"{row.Subpath}:{updateId}";
        row.ProcessedAt = row.VerifiedAt!.Value.AddMilliseconds(attempts == 1 ? 37 : 3_600_000);
        return row;
    }

    /// <summary>
    /// 把报文置为验签不通过
    /// </summary>
    /// <param name="row">入站报文行，直接改它</param>
    /// <returns>传入的那一行</returns>
    private static SysInboundWebhook Rejected(SysInboundWebhook row)
    {
        // 借它记下验签时刻，状态随即改成不通过
        Verified(row);
        row.Status = InboundWebhookStatus.Rejected;
        InboundWebhookCodec.WriteError(row, Error.Denied(WebhooksErrors.SignatureInvalid, WebhooksMessages.SignatureInvalid, MessageArguments.Of(("kind", TelegramKind))));
        return row;
    }

    /// <summary>
    /// 把报文置为处理失败
    /// </summary>
    /// <remarks>
    /// 重放过的（尝试 2 次）最后一次失败在半小时之后
    /// </remarks>
    /// <param name="row">入站报文行，直接改它</param>
    /// <param name="error">失败原因</param>
    /// <param name="attempts">处理次数，2 即重放过一次</param>
    /// <returns>传入的那一行</returns>
    private static SysInboundWebhook Failed(SysInboundWebhook row, Error error, int attempts)
    {
        // 验签已经通过，失败在处理这一步
        Verified(row);
        row.Status = InboundWebhookStatus.Failed;
        row.Attempts = attempts;
        row.ProcessedAt = row.VerifiedAt!.Value.AddMilliseconds(attempts == 1 ? 12 : 1_800_000);
        InboundWebhookCodec.WriteError(row, error);
        return row;
    }

    /// <summary>
    /// 把报文置为验签通过、还没有处理结果
    /// </summary>
    /// <remarks>
    /// 验签时刻在接收之后几毫秒；接收时刻存的是不带时区的 UTC，换算时补上
    /// </remarks>
    /// <param name="row">入站报文行，直接改它</param>
    /// <returns>传入的那一行</returns>
    private static SysInboundWebhook Verified(SysInboundWebhook row)
    {
        row.Status = InboundWebhookStatus.Verified;
        row.VerifiedAt = new DateTimeOffset(row.ReceivedAt, TimeSpan.Zero).AddMilliseconds(3);
        return row;
    }

    /// <summary>
    /// Telegram 一条文字消息的 update 报文
    /// </summary>
    /// <param name="at">消息的发送时刻</param>
    /// <param name="updateId">update 的序号，消息与发送人的编号也由它推出</param>
    /// <param name="from">发送人的用户名</param>
    /// <param name="text">消息文本</param>
    /// <returns>JSON 文本</returns>
    private static string Message(DateTimeOffset at, long updateId, string from, string text)
        => $$$"""{"update_id":{{{updateId}}},"message":{"message_id":{{{updateId % 1000}}},"from":{"id":{{{5_000_000_000 + (updateId % 100_000)}}},"is_bot":false,"username":"{{{from}}}"},"chat":{"id":{{{5_000_000_000 + (updateId % 100_000)}}},"type":"private"},"date":{{{at.ToUnixTimeSeconds()}}},"text":"{{{text}}}"}}""";

    /// <summary>
    /// Telegram 一次按钮回调的 update 报文
    /// </summary>
    /// <param name="updateId">update 的序号，回调与点按人的编号也由它推出</param>
    /// <param name="from">点按钮的人的用户名</param>
    /// <param name="data">按钮带的数据</param>
    /// <returns>JSON 文本</returns>
    private static string Callback(long updateId, string from, string data)
        => $$$"""{"update_id":{{{updateId}}},"callback_query":{"id":"{{{updateId}}}9","from":{"id":{{{5_000_000_000 + (updateId % 100_000)}}},"is_bot":false,"username":"{{{from}}}"},"chat_instance":"{{{updateId}}}","data":"{{{data}}}"}}""";

    /// <summary>
    /// 一个演示订阅
    /// </summary>
    /// <param name="Key">订阅的键，<see cref="Plan"/> 按它排投递记录</param>
    /// <param name="Side">归属的一侧：平台或主演示租户</param>
    /// <param name="Owner">所属账号的登录名</param>
    /// <param name="Name">订阅名称，与一侧一起判断有没有写过</param>
    /// <param name="Url">投递地址</param>
    /// <param name="Events">订阅的事件类型</param>
    /// <param name="Status">订阅状态</param>
    /// <param name="CreatedDaysAgo">多少天前创建的</param>
    /// <param name="SuccessText">成功判定的约定文本；为空即响应 2xx 就算成功</param>
    /// <param name="Remark">备注</param>
    private sealed record DemoSubscription(
        string Key,
        string Side,
        string Owner,
        string Name,
        string Url,
        string[] Events,
        WebhookSubscriptionStatus Status,
        int CreatedDaysAgo,
        string? SuccessText = null,
        string? Remark = null);

    /// <summary>
    /// 一次投递的终态
    /// </summary>
    /// <remarks>
    /// 回应与失败记的是最后一次尝试；重试的间隔按缺省配置
    /// </remarks>
    /// <param name="Status">投递的终态</param>
    /// <param name="Attempts">一共尝试了几次</param>
    /// <param name="ResponseStatus">响应状态码；没收到响应为空</param>
    /// <param name="ElapsedMs">最后一次尝试的耗时（毫秒）</param>
    /// <param name="Body">响应体；没收到响应为空</param>
    /// <param name="Failure">失败原因；成功为空</param>
    /// <param name="Error">错误说明；收到响应的不写</param>
    private sealed record Outcome(WebhookDeliveryStatus Status, int Attempts, int? ResponseStatus, int ElapsedMs, string? Body, WebhookDeliveryFailure? Failure, string? Error)
    {
        /// <summary>
        /// 投递成功
        /// </summary>
        /// <param name="body">响应体</param>
        /// <param name="ms">耗时（毫秒）</param>
        /// <param name="attempts">尝试次数，大于 1 即重试后成功</param>
        /// <returns>成功的终态</returns>
        public static Outcome Ok(string? body, int ms, int attempts = 1) => new(WebhookDeliveryStatus.Succeeded, attempts, 200, ms, body, null, null);

        /// <summary>
        /// 接收方返回的状态码不是 2xx
        /// </summary>
        /// <param name="attempts">尝试次数</param>
        /// <param name="status">响应状态码</param>
        /// <param name="ms">耗时（毫秒）</param>
        /// <param name="body">响应体</param>
        /// <returns>失败的终态</returns>
        public static Outcome HttpError(int attempts, int status, int ms, string? body) => new(WebhookDeliveryStatus.Failed, attempts, status, ms, body, WebhookDeliveryFailure.Status, null);

        /// <summary>
        /// 返回 200 但响应体里没有约定文本
        /// </summary>
        /// <param name="attempts">尝试次数</param>
        /// <param name="ms">耗时（毫秒）</param>
        /// <param name="body">响应体</param>
        /// <returns>失败的终态</returns>
        public static Outcome TextMismatch(int attempts, int ms, string body) => new(WebhookDeliveryStatus.Failed, attempts, 200, ms, body, WebhookDeliveryFailure.Text, null);

        /// <summary>
        /// 等响应超时
        /// </summary>
        /// <param name="attempts">尝试次数</param>
        /// <returns>失败的终态，没有响应</returns>
        public static Outcome TimedOut(int attempts) => new(WebhookDeliveryStatus.Failed, attempts, null, 10_000, null, WebhookDeliveryFailure.Timeout, "The request was canceled due to the configured HttpClient.Timeout of 10 seconds elapsing.");

        /// <summary>
        /// 连不上接收方
        /// </summary>
        /// <param name="attempts">尝试次数</param>
        /// <param name="host">接收方的主机名</param>
        /// <returns>失败的终态，没有响应</returns>
        public static Outcome Unreachable(int attempts, string host) => new(WebhookDeliveryStatus.Failed, attempts, null, 21, null, WebhookDeliveryFailure.Network, $"Connection refused ({host}:443)");

        /// <summary>
        /// 目标地址被出站策略拦下
        /// </summary>
        /// <param name="attempts">尝试次数</param>
        /// <param name="host">接收方的主机名</param>
        /// <returns>失败的终态，没有响应</returns>
        public static Outcome Denied(int attempts, string host) => new(WebhookDeliveryStatus.Failed, attempts, null, 3, null, WebhookDeliveryFailure.Blocked, $"The outbound address policy does not allow connecting to '{host}'. ({host}:443)");

        /// <summary>
        /// 等着重试时订阅停用，改为取消
        /// </summary>
        /// <returns>状态为取消的副本，最后一次尝试的结果保留</returns>
        public Outcome Canceled() => this with { Status = WebhookDeliveryStatus.Canceled };
    }

    /// <summary>
    /// 按订阅排出投递记录
    /// </summary>
    /// <remarks>
    /// 主键是带投递时刻的 UUID v7，与分表的时间列对得上；同一时刻的同一事件投给几个订阅时共用事件 ID 与请求体；
    /// 连续失败数与自动停用时刻按最后几次尝试写回订阅
    /// </remarks>
    /// <param name="now">演示时间线的当前时刻</param>
    /// <param name="people">演示账号，按注册地与登录名索引</param>
    /// <param name="departments">主演示租户的部门主键，按编码索引</param>
    /// <param name="ids">标识生成器</param>
    private sealed class Plan(DateTimeOffset now, Dictionary<(string Tenant, string UserName), SysUser> people, Dictionary<string, Guid> departments, IIdGenerator<Guid> ids)
    {
        // 缺省重试间隔（秒）：首次之后最多再试 5 次
        private static readonly int[] _retryDelays = [60, 300, 1800, 7200, 21600];

        // 已经生成过的事件，按事件类型、对象与时刻索引
        private readonly Dictionary<string, (string EventId, string Payload)> _events = new(StringComparer.Ordinal);
        // 已经分配的流程实例 ID，按单据编号索引
        private readonly Dictionary<string, Guid> _instances = new(StringComparer.Ordinal);

        /// <summary>
        /// 排出的全部投递记录
        /// </summary>
        public List<SysWebhookDelivery> Rows { get; } = [];

        /// <summary>
        /// 排出一个订阅的全部投递记录
        /// </summary>
        /// <param name="key">订阅的键</param>
        /// <param name="s">订阅；连续失败数与自动停用时刻直接写回它</param>
        public void Deliveries(string key, SysWebhookSubscription s)
        {
            const string WecomOk = """{"errcode":0,"errmsg":"ok"}""";
            const string CrmOk = """{"code":0,"message":"ok"}""";
            // 每个订阅一段，按时间先后排：尝试次数与终态要和订阅当前的状态、连续失败数对得上
            switch (key)
            {
                case "crm":
                    Add(s, Topics.TenancyTenantCreated, 24.2, Tenant("sample-tech"), Outcome.Ok(CrmOk, 186));
                    Add(s, Topics.TenancyTenantCreated, 22.6, Tenant("edu"), Outcome.Ok(CrmOk, 241, attempts: 2));
                    var badGateway = Add(s, Topics.TenancyTenantCreated, 18.4, Tenant("startup"), Outcome.HttpError(6, 502, 67, "<html><body><h1>502 Bad Gateway</h1></body></html>"));
                    // 重试用尽之后手工重推成功，重推另记一条，原来那条仍是失败
                    Redeliver(s, badGateway, 17.9, Outcome.Ok(CrmOk, 203));
                    Add(s, Topics.TenancyTenantCreated, 15.3, Tenant("retail"), Outcome.Ok(CrmOk, 158));
                    Add(s, Topics.TenancyTenantCreated, 5.1, Tenant("trial"), Outcome.Ok(CrmOk, 174));
                    break;
                case "archive":
                    Add(s, Topics.IdentityUserCreated, 25.5, Created(TenantIds.Platform, "platform.support"), Outcome.Ok("accepted", 92));
                    Add(s, Topics.IdentityUserCreated, 25.4, Created(TenantIds.Platform, "platform.dev"), Outcome.Ok("accepted", 88));
                    Add(s, Topics.IdentityUserStatusChanged, 19.7, StatusChanged(TenantIds.Platform, "platform.dev", "Disabled"), Outcome.Ok("accepted", 105));
                    Add(s, Topics.IdentityUserStatusChanged, 8.2, StatusChanged(TenantIds.Platform, "platform.support", "Locked"), Outcome.Unreachable(2, "archive.example.com").Canceled());
                    // 试了两次都连不上，没等到下一次重试订阅就停用了，连续失败停在 2
                    s.ConsecutiveFailures = 2;
                    break;
                case "alert":
                    Add(s, Topics.TenancyTenantCreated, 24.2, Tenant("sample-tech"), Outcome.Ok(WecomOk, 133));
                    Add(s, Topics.TenancyTenantCreated, 18.4, Tenant("startup"), Outcome.Ok(WecomOk, 121));
                    Add(s, Topics.TenancyTenantCreated, 15.3, Tenant("retail"), Outcome.TextMismatch(6, 97, """{"errcode":40014,"errmsg":"invalid access_token"}"""));
                    var disabledBy = Add(s, Topics.TenancyTenantCreated, 5.1, Tenant("trial"), Outcome.TextMismatch(4, 102, """{"errcode":40014,"errmsg":"invalid access_token"}"""));
                    // 两次投递先后失败 6 次与 4 次，累计到缺省阈值 10 次，订阅在重试中自动停用
                    s.ConsecutiveFailures = 10;
                    s.AutoDisabledAt = disabledBy.LastAttemptAt;
                    break;
                case "mailer":
                    Add(s, Topics.TenancyTenantCreated, 18.4, Tenant("startup"), Outcome.Ok("queued", 64));
                    Add(s, Topics.TenancyTenantCreated, 15.3, Tenant("retail"), Outcome.Ok("queued", 71));
                    break;
                case "erp":
                    Add(s, Topics.IdentityUserCreated, 26.1, Created(DemoRoster.TenantId, "pengfei"), Outcome.Ok("ok", 143));
                    Add(s, Topics.IdentityUserCreated, 26.1, Created(DemoRoster.TenantId, "jiangbo"), Outcome.Ok("ok", 151));
                    Add(s, Topics.OrganizationMembershipChanged, 26.0, Membership("pengfei", joined: true), Outcome.Ok("ok", 139));
                    Add(s, Topics.OrganizationMembershipChanged, 26.0, Membership("jiangbo", joined: true), Outcome.Ok("ok", 412, attempts: 2));
                    Add(s, Topics.IdentityUserStatusChanged, 20.3, StatusChanged(DemoRoster.TenantId, "linxue", "Disabled"), Outcome.Ok("ok", 128));
                    Add(s, Topics.OrganizationMembershipChanged, 12.5, Membership("yuhang", joined: true), Outcome.Ok("ok", 136));
                    var unavailable = Add(s, Topics.IdentityUserStatusChanged, 6.4, StatusChanged(DemoRoster.TenantId, "zhoujie", "Locked"), Outcome.HttpError(6, 503, 45, """{"error":"service unavailable","retryAfter":600}"""));
                    Redeliver(s, unavailable, 5.8, Outcome.Ok("ok", 167));
                    Add(s, Topics.OrganizationMembershipChanged, 2.2, Membership("duwei", joined: false), Outcome.Ok("ok", 119));
                    break;
                case "oa":
                    Add(s, Topics.WorkflowApprovalCompleted, 20.4, Approval("expense", "EXP-202611-0032", "Approved", "zhangwei"), Outcome.Ok("SUCCESS", 214));
                    Add(s, Topics.WorkflowApprovalCompleted, 14.1, Approval("leave", "LEV-202611-0108", "Approved", "wangfang"), Outcome.Ok("SUCCESS", 198));
                    var missing = Add(s, Topics.WorkflowApprovalCompleted, 9.3, Approval("procurement", "PUR-202612-0005", "Rejected", "hejun"), Outcome.TextMismatch(6, 231, "FAIL: 单据 PUR-202612-0005 不存在"));
                    Redeliver(s, missing, 8.6, Outcome.Ok("SUCCESS", 187));
                    Add(s, Topics.WorkflowApprovalCompleted, 2.4, Approval("expense", "EXP-202612-0019", "Approved", "sunhao"), Outcome.Ok("SUCCESS", 176));
                    break;
                case "wecom":
                    Add(s, Topics.WorkflowTaskCreated, 19.2, Task("demo-expense", "EXP-202611-0032", "费用报销 - 张伟", "dept-leader", "lead", null, null, null), Outcome.Ok(WecomOk, 88));
                    Add(s, Topics.WorkflowTaskUrged, 11.6, Task("demo-leave", "LEV-202611-0108", "请假申请 - 王芳", "dept-leader", "lead", "wangfang", null, "明天要出发，麻烦尽快审批"), Outcome.Ok(WecomOk, 95));
                    Add(s, Topics.WorkflowTaskUrged, 9.8, Task("demo-procurement", "PUR-202612-0005", "采购申请 - 何军", "finance", "denghui", "hejun", null, "供应商在等合同，请帮忙看一下"), Outcome.TimedOut(6));
                    Add(s, Topics.WorkflowTaskTransferred, 6.3, Task("demo-procurement", "PUR-202612-0011", "采购申请 - 郭强", "finance", "xiaoyan", "denghui", null, "出差期间转肖燕处理"), Outcome.Ok(WecomOk, 102, attempts: 3));
                    Add(s, Topics.WorkflowTaskCreated, 1.3, Task("demo-onboarding", "ONB-202612-0003", "入职办理 - 赵磊", "hr-confirm", "hr", null, null, null), Outcome.Ok(WecomOk, 91));
                    break;
                case "flow":
                    Add(s, Topics.WorkflowTaskReturned, 17.5, Task("demo-expense", "EXP-202611-0041", "费用报销 - 孙浩", "submit", "sunhao", "liuyang", "Returned", "发票抬头不对，请重新上传"), Outcome.Ok("received", 77));
                    Add(s, Topics.WorkflowTaskRevoked, 13.2, Task("demo-leave", "LEV-202611-0115", "请假申请 - 吴婷", "dept-leader", "liuyang", "liuyang", null, "误点同意，撤回重审"), Outcome.Unreachable(1, "notify.example.com").Canceled());
                    // 只试了一次订阅就停用了，连续失败停在 1
                    s.ConsecutiveFailures = 1;
                    break;
                case "hr-legacy":
                    Add(s, Topics.IdentityUserCreated, 24.0, Created(DemoRoster.TenantId, "caixin"), Outcome.Ok("OK", 312));
                    Add(s, Topics.IdentityUserCreated, 8.5, Created(DemoRoster.TenantId, "xiaoyan"), Outcome.HttpError(6, 404, 58, "Not Found"));
                    var gone = Add(s, Topics.IdentityUserCreated, 7.1, Created(DemoRoster.TenantId, "denghui"), Outcome.HttpError(4, 404, 61, "Not Found"));
                    // 同样是 6 次加 4 次，累计到缺省阈值自动停用
                    s.ConsecutiveFailures = 10;
                    s.AutoDisabledAt = gone.LastAttemptAt;
                    break;
                case "bi":
                    Add(s, Topics.WorkflowTaskCompleted, 15.2, Task("demo-leave", "LEV-202611-0108", "请假申请 - 王芳", "dept-leader", "lead", "lead", "Approved", "同意"), Outcome.Ok("""{"accepted":1}""", 64));
                    Add(s, Topics.WorkflowApprovalCompleted, 14.1, Approval("leave", "LEV-202611-0108", "Approved", "wangfang"), Outcome.Ok("""{"accepted":1}""", 58));
                    Add(s, Topics.WorkflowTaskCompleted, 4.6, Task("demo-procurement", "PUR-202612-0011", "采购申请 - 郭强", "finance", "xiaoyan", "xiaoyan", "Approved", "预算内，同意"), Outcome.Denied(6, "bi.example.com"));
                    Add(s, Topics.WorkflowApprovalCompleted, 2.4, Approval("expense", "EXP-202612-0019", "Approved", "sunhao"), Outcome.Ok("""{"accepted":1}""", 71));
                    break;
                case "door":
                    Add(s, Topics.IdentityUserStatusChanged, 6.4, StatusChanged(DemoRoster.TenantId, "zhoujie", "Locked"), Outcome.Ok("done", 49));
                    Add(s, Topics.OrganizationMembershipChanged, 2.2, Membership("duwei", joined: false), Outcome.Ok("done", 53));
                    break;
            }
        }

        /// <summary>
        /// 排一条首次投递的记录
        /// </summary>
        /// <remarks>
        /// 事件类型、对象与时刻都相同的是同一个事件，投给几个订阅时共用事件 ID 与请求体
        /// </remarks>
        /// <param name="s">订阅</param>
        /// <param name="topic">事件类型</param>
        /// <param name="daysAgo">事件发生在多少天前</param>
        /// <param name="data">按发生时刻给出事件数据与事件的对象</param>
        /// <param name="outcome">投递的终态</param>
        /// <returns>排出的投递记录</returns>
        private SysWebhookDelivery Add(SysWebhookSubscription s, string topic, double daysAgo, Func<DateTimeOffset, (byte[] Data, string Subject)> data, Outcome outcome)
        {
            // 截到毫秒：主键与事件 ID 里的时间戳只到毫秒
            var at = DateTimeOffset.FromUnixTimeMilliseconds(now.AddDays(-daysAgo).ToUnixTimeMilliseconds());
            var (body, subject) = data(at);
            var key = $"{topic}\n{subject}\n{at.ToUnixTimeMilliseconds()}";
            // 这个事件头一次出现才生成事件 ID 与请求体，之后的订阅沿用
            if (!_events.TryGetValue(key, out var shared))
            {
                var eventId = WebhookProtocol.IdAt(at).ToString("D");
                shared = (eventId, WebhookProtocol.Envelope(eventId, topic, at, body));
                _events[key] = shared;
            }

            return Write(s, at, shared.EventId, shared.Payload, topic, subject, outcome, null);
        }

        /// <summary>
        /// 排一条手工重推的记录
        /// </summary>
        /// <remarks>
        /// 事件 ID 与请求体沿用原投递，记下重推自哪一条
        /// </remarks>
        /// <param name="s">订阅</param>
        /// <param name="original">原投递</param>
        /// <param name="daysAgo">多少天前重推的</param>
        /// <param name="outcome">重推的终态</param>
        private void Redeliver(SysWebhookSubscription s, SysWebhookDelivery original, double daysAgo, Outcome outcome)
            => Write(s, now.AddDays(-daysAgo), original.EventId, original.Payload, original.EventType, original.BusinessKey, outcome, original.Id);

        /// <summary>
        /// 拼出投递记录并加进 <see cref="Rows"/>
        /// </summary>
        /// <param name="s">订阅</param>
        /// <param name="at">投递时刻</param>
        /// <param name="eventId">事件 ID</param>
        /// <param name="payload">请求体</param>
        /// <param name="topic">事件类型</param>
        /// <param name="businessKey">事件的对象</param>
        /// <param name="outcome">投递的终态</param>
        /// <param name="redeliveryOf">重推自哪条投递；不是重推为空</param>
        /// <returns>投递记录</returns>
        private SysWebhookDelivery Write(SysWebhookSubscription s, DateTimeOffset at, string eventId, string payload, string topic, string? businessKey, Outcome outcome, Guid? redeliveryOf)
        {
            var id = WebhookProtocol.IdAt(at);
            // 最后一次尝试之前已经等过的重试间隔，用来推出最后一次尝试的时刻
            var waited = _retryDelays.Take(outcome.Attempts - 1).Sum();
            var row = new SysWebhookDelivery
            {
                Id = id,
                ConcurrencyStamp = Stamp(),
                OwnerTenantId = s.OwnerTenantId,
                SubscriptionId = s.Id,
                EventId = eventId,
                EventType = topic,
                TargetUrl = s.Url,
                Payload = payload,
                BusinessKey = businessKey,
                Status = outcome.Status,
                Attempts = outcome.Attempts,
                LastAttemptAt = at.AddSeconds(waited).AddMilliseconds(outcome.ElapsedMs),
                ResponseStatus = outcome.ResponseStatus,
                ElapsedMs = outcome.ElapsedMs,
                ResponseBody = outcome.Body,
                Failure = outcome.Failure,
                ErrorMessage = outcome.Error,
                RedeliveryOf = redeliveryOf,
                CreatedAt = WebhookProtocol.TimeOf(id)!.Value,
            };
            Rows.Add(row);
            return row;
        }

        /// <summary>
        /// 租户开通事件的数据
        /// </summary>
        /// <param name="tenantId">演示租户的 ID</param>
        /// <returns>按发生时刻给出事件数据；对象是租户 ID</returns>
        private static Func<DateTimeOffset, (byte[] Data, string Subject)> Tenant(string tenantId)
        {
            var tenant = DemoRoster.OtherTenants.Single(t => t.TenantId == tenantId);
            return at => (JsonSerializer.SerializeToUtf8Bytes(new TenantCreated(tenant.TenantId, tenant.Name, null, at), PublicEventsJsonContext.Default.TenantCreated), tenant.TenantId);
        }

        /// <summary>
        /// 用户创建事件的数据
        /// </summary>
        /// <param name="tenant">注册地：平台或主演示租户</param>
        /// <param name="userName">登录名</param>
        /// <returns>按发生时刻给出事件数据；对象是用户 ID</returns>
        private Func<DateTimeOffset, (byte[] Data, string Subject)> Created(string tenant, string userName)
        {
            var user = people[(tenant, userName)];
            return at => (JsonSerializer.SerializeToUtf8Bytes(new UserCreated(user.Id, user.HomeTenantId, user.UserName, user.DisplayName, at), PublicEventsJsonContext.Default.UserCreated), user.Id.ToString("D"));
        }

        /// <summary>
        /// 用户状态变化事件的数据
        /// </summary>
        /// <param name="tenant">注册地：平台或主演示租户</param>
        /// <param name="userName">登录名</param>
        /// <param name="status">变成的状态</param>
        /// <returns>按发生时刻给出事件数据；对象是用户 ID</returns>
        private Func<DateTimeOffset, (byte[] Data, string Subject)> StatusChanged(string tenant, string userName, string status)
        {
            var user = people[(tenant, userName)];
            return at => (JsonSerializer.SerializeToUtf8Bytes(new UserStatusChanged(user.Id, user.HomeTenantId, status, at), PublicEventsJsonContext.Default.UserStatusChanged), user.Id.ToString("D"));
        }

        /// <summary>
        /// 部门归属变化事件的数据
        /// </summary>
        /// <remarks>
        /// 部门取这个人在名册里的主部门
        /// </remarks>
        /// <param name="userName">登录名</param>
        /// <param name="joined">加入为真，移出为假</param>
        /// <returns>按发生时刻给出事件数据；对象是用户 ID</returns>
        private Func<DateTimeOffset, (byte[] Data, string Subject)> Membership(string userName, bool joined)
        {
            var user = people[(DemoRoster.TenantId, userName)];
            var department = departments.GetValueOrDefault(DemoRoster.People.Single(p => p.UserName == userName).Department);
            return at => (JsonSerializer.SerializeToUtf8Bytes(new MembershipChanged(user.Id, department, joined, at), PublicEventsJsonContext.Default.MembershipChanged), user.Id.ToString("D"));
        }

        /// <summary>
        /// 审批办结事件的数据
        /// </summary>
        /// <param name="business">审批业务</param>
        /// <param name="documentNumber">单据编号</param>
        /// <param name="outcome">审批结论</param>
        /// <param name="starter">发起人的登录名</param>
        /// <returns>按发生时刻给出事件数据；对象是单据编号</returns>
        private Func<DateTimeOffset, (byte[] Data, string Subject)> Approval(string business, string documentNumber, string outcome, string starter)
        {
            var starterId = people[(DemoRoster.TenantId, starter)].Id;
            var instanceId = InstanceOf(documentNumber);
            return at => (JsonSerializer.SerializeToUtf8Bytes(new ApprovalCompleted(business, documentNumber, instanceId, outcome, starterId, at), PublicEventsJsonContext.Default.ApprovalCompleted), documentNumber);
        }

        /// <summary>
        /// 流程待办事件的数据
        /// </summary>
        /// <param name="definition">流程定义</param>
        /// <param name="documentNumber">单据编号</param>
        /// <param name="title">流程标题</param>
        /// <param name="node">待办所在的节点</param>
        /// <param name="assignee">办理人的登录名</param>
        /// <param name="actor">操作人的登录名；没有操作人为空</param>
        /// <param name="outcome">处理结论；没有结论为空</param>
        /// <param name="comment">处理意见；没写为空</param>
        /// <returns>按发生时刻给出事件数据；对象是待办 ID</returns>
        private Func<DateTimeOffset, (byte[] Data, string Subject)> Task(string definition, string documentNumber, string title, string node, string assignee, string? actor, string? outcome, string? comment)
        {
            // 流程实例按单据共用，待办每次都是新的一条
            var instanceId = InstanceOf(documentNumber);
            var taskId = ids.NewId();
            var assigneeId = people[(DemoRoster.TenantId, assignee)].Id;
            Guid? actorId = actor is null ? null : people[(DemoRoster.TenantId, actor)].Id;
            return at => (JsonSerializer.SerializeToUtf8Bytes(new WorkflowTaskChanged(definition, instanceId, title, documentNumber, node, taskId, assigneeId, actorId, outcome, comment, at), PublicEventsJsonContext.Default.WorkflowTaskChanged), taskId.ToString("D"));
        }

        /// <summary>
        /// 一张单据的流程实例 ID
        /// </summary>
        /// <remarks>
        /// 同一张单据的审批与待办属于同一个流程实例，头一次用到时分配
        /// </remarks>
        /// <param name="documentNumber">单据编号</param>
        /// <returns>流程实例 ID</returns>
        private Guid InstanceOf(string documentNumber)
        {
            if (!_instances.TryGetValue(documentNumber, out var id))
            {
                id = ids.NewId();
                _instances[documentNumber] = id;
            }

            return id;
        }
    }
}
