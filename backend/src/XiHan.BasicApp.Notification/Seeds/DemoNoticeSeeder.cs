// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Organization;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Seeds;

/// <summary>
/// 演示通知公告种子：各侧自己发的通知、收件箱与外发记录
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 40 + 2（排在演示渠道之后），<c>BasicApp:Seed:EnableDemoData</c> 打开才写；平台、<c>demo</c> 为主，<c>sample-tech</c>、<c>startup</c> 与 <c>trial</c> 各几条
/// 五种类型、四档优先级、四种定向；草稿、已发布、已过期、定时生效与已撤回（已删除，列表里看不到）都有；横幅、登录弹窗、必读与确认若干
/// 发布的照发布的口径展开收件人（同一套收件人来源与通知偏好），收件箱的已读、已确认按发布距今的时长分布；
/// 访客会登录的账号（<see cref="DemoSeedRows.KeyAccounts"/>）收到的必读与登录弹窗都写成已读、已确认、弹过
/// 开了邮件、短信或机器人渠道的连同外发记录一起写，都是终态；按标题只首写，含已删除的；部门、角色或作者不在即跳过那一条
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="ids">ID 生成器</param>
/// <param name="clock">时间源</param>
/// <param name="options">种子配置</param>
public sealed partial class DemoNoticeSeeder(ITenantScopeRunner runner, IIdGenerator<Guid> ids, TimeProvider clock, SeedOptions options) : ISeeder
{
    private static readonly string[] _emailErrors = ["550 5.2.2 Mailbox full", "550 5.1.1 Recipient address rejected: User unknown in virtual mailbox table", "421 4.7.0 Try again later, closing connection."];

    private static readonly string[] _smsErrors = ["isv.BUSINESS_LIMIT_CONTROL: 触发号码天级流控", "isv.MOBILE_NUMBER_ILLEGAL: 非法手机号"];

    private static readonly string[] _botErrors = ["errcode 310000: keywords not in content", "errcode 93000: invalid webhook url"];

    /// <inheritdoc />
    public string Name => "notification.demo-notices";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 4) + 2;

    /// <summary>
    /// 各侧的演示通知
    /// </summary>
    internal static IEnumerable<(string Side, IReadOnlyList<NoticePlan> Plans)> Plans()
    {
        yield return (TenantIds.Platform, _platformPlans);
        yield return (DemoRoster.TenantId, _demoPlans);
        yield return ("sample-tech", _sampleTechPlans);
        yield return ("startup", _startupPlans);
        yield return ("trial", _trialPlans);
    }

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 每一侧另起一次调用（各自的事务）；这次调用本身不写，免得与它们抢写锁（SQLite）
        var now = clock.GetUtcNow();
        foreach (var (side, plans) in Plans())
        {
            var written = await DemoSeedRows.RunOnSideAsync(runner, side, DemoSeedRows.IsRequired(side), ctx => SeedSideAsync(ctx, plans, now), context.CancellationToken).ConfigureAwait(false);
            if (written.IsFailure)
            {
                return written;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 写一侧的演示通知，已发布的连同收件箱与外发记录
    /// </summary>
    /// <param name="context">这一侧的调用</param>
    /// <param name="plans">这一侧的通知计划</param>
    /// <param name="now">此刻</param>
    /// <returns>哪条发布失败就返回那个失败</returns>
    private async ValueTask<Result> SeedSideAsync(InvocationContext context, IReadOnlyList<NoticePlan> plans, DateTimeOffset now)
    {
        var side = SideRows.SideOf(context);
        var cancellationToken = context.CancellationToken;
        // 名字是中文，IN 的值走参数：SqlSugar 拼成字面量时不带 N 前缀，SQL Server 的非中文排序规则下匹配不到
        var titles = plans.Select(static p => p.Title).ToList();
        var written = await context.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysNotification)).Queryable<SysNotification>()
            .Where(n => n.TenantId == side && SqlFunc.ContainsArrayUseSqlParameters(titles, n.Title))
            .Select(static n => n.Title)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var missing = plans.Where(p => !written.Contains(p.Title, StringComparer.Ordinal)).ToList();
        // 标题都写过了，这一侧不用再写
        if (missing.Count == 0)
        {
            return Result.Success();
        }

        // 计划按登录名与编码引用作者和目标，先备好账号、部门与角色的对照
        var users = await DemoSeedRows.UsersAsync(context, side).ConfigureAwait(false);
        var byId = users.Values.ToDictionary(static u => u.Id);
        var departments = (await context.Services.GetRequiredService<IOrganizationDirectory>().DepartmentsAsync(context).ConfigureAwait(false)).ToDictionary(static d => d.Code, static d => d.Id, StringComparer.Ordinal);
        var roles = (await context.Services.GetRequiredService<IRoleMemberDirectory>().RolesAsync(context).ConfigureAwait(false)).ToDictionary(static r => r.Code, static r => r.Id, StringComparer.Ordinal);
        var batch = new Batch();
        foreach (var plan in missing)
        {
            // 作者或任一目标不在即跳过这一条
            if (!users.TryGetValue(plan.Author, out var author) || Targets(plan, users, departments, roles) is not { } targets)
            {
                continue;
            }

            var notification = Build(side, plan, author, targets, now);
            batch.Notifications.Add(notification);
            // 草稿只写通知；已发布的再展开收件人，拼出收件箱与外发记录
            if (notification.IsPublished)
            {
                var published = await PublishAsync(context, plan, notification, byId, batch, now).ConfigureAwait(false);
                if (published.IsFailure)
                {
                    return published;
                }
            }
        }

        // 全部拼好，再按表批量落库
        await DemoSeedRows.InsertAsync(context, batch.Notifications).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, batch.Inbox).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, batch.Emails).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, batch.Sms).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, batch.Bots).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 把计划里的目标换成主键
    /// </summary>
    /// <param name="plan">通知计划</param>
    /// <param name="users">这一侧的账号，按登录名索引</param>
    /// <param name="departments">这一侧的部门主键，按编码索引</param>
    /// <param name="roles">这一侧的角色主键，按编码索引</param>
    /// <returns>目标主键（面向全员的没有目标）；有一个找不到即为空</returns>
    private static List<Guid>? Targets(NoticePlan plan, IReadOnlyDictionary<string, UserSummary> users, Dictionary<string, Guid> departments, Dictionary<string, Guid> roles)
    {
        var found = new List<Guid>();
        foreach (var target in plan.Targets)
        {
            Guid? id = plan.Target switch
            {
                NotificationTargetType.Role => roles.TryGetValue(target, out var role) ? role : null,
                NotificationTargetType.Department => departments.TryGetValue(target, out var department) ? department : null,
                NotificationTargetType.User => users.TryGetValue(target, out var user) ? user.Id : null,
                _ => null,
            };
            // 缺一个就整条放弃，不按残缺的目标发
            if (id is null)
            {
                return null;
            }

            found.Add(id.Value);
        }

        return found;
    }

    /// <summary>
    /// 按计划拼出一条通知
    /// </summary>
    /// <param name="side">一侧</param>
    /// <param name="plan">通知计划</param>
    /// <param name="author">作者，也是发布人与撤回人</param>
    /// <param name="targets">目标主键</param>
    /// <param name="now">此刻</param>
    /// <returns>通知（未写库）</returns>
    private SysNotification Build(string side, NoticePlan plan, UserSummary author, IReadOnlyList<Guid> targets, DateTimeOffset now)
    {
        // 没有发布时间的是草稿：发布时间与发布人都留空
        var publishedAt = plan.PublishedDaysAgo is { } published ? now.AddDays(-published) : (DateTimeOffset?)null;
        var notification = new SysNotification
        {
            Id = ids.NewId(),
            TenantId = side,
            Title = plan.Title,
            Content = plan.Content,
            ContentFormat = plan.Format,
            NotificationType = plan.Type,
            Priority = plan.Priority,
            Icon = plan.Icon,
            Link = plan.Link,
            DeliveryChannels = plan.Channels,
            TargetType = plan.Target,
            TargetIds = NotificationTargets.Serialize(plan.Target, targets),
            NeedConfirm = plan.NeedConfirm,
            IsMandatory = plan.Mandatory,
            IsBanner = plan.Banner,
            IsPopup = plan.Popup,
            StartsAt = plan.StartsInDays is { } starts ? now.AddDays(starts) : null,
            ExpiresAt = plan.ExpiresInDays is { } expires ? now.AddDays(expires) : null,
            IsPublished = publishedAt is not null,
            PublishedAt = publishedAt,
            PublisherId = publishedAt is null ? null : author.Id,
            Remark = plan.Remark,
            CreatedAt = now.AddDays(-plan.CreatedDaysAgo),
            CreatedBy = author.Id.ToString(),
        };
        // 写了删除时间的是已撤回的，直接写成已删除
        if (plan.DeletedDaysAgo is { } deleted)
        {
            notification.IsDeleted = true;
            notification.DeletedAt = now.AddDays(-deleted);
            notification.DeletedBy = author.Id.ToString();
        }

        notification.ModifiedAt = notification.DeletedAt ?? publishedAt;
        return notification;
    }

    /// <summary>
    /// 展开收件人，拼出收件箱条目与各渠道的外发记录
    /// </summary>
    /// <param name="context">这一侧的调用</param>
    /// <param name="plan">通知计划</param>
    /// <param name="notification">已发布的通知，接收人数在这里填上</param>
    /// <param name="users">这一侧的账号，按主键索引</param>
    /// <param name="batch">收件箱条目与外发记录补进这里</param>
    /// <param name="now">此刻</param>
    /// <returns>渲染模板时取品牌名失败即返回那个失败</returns>
    private async Task<Result> PublishAsync(InvocationContext context, NoticePlan plan, SysNotification notification, Dictionary<Guid, UserSummary> users, Batch batch, DateTimeOffset now)
    {
        var side = notification.TenantId;
        // 先按目标解析收件人，再按通知偏好筛出愿意收站内信的
        var recipients = await DemoSeedRows.RecipientsAsync(context, notification.TargetType, NotificationTargets.Parse(notification.TargetIds)).ConfigureAwait(false);
        var readers = await DemoSeedRows.AcceptingAsync(context, notification, recipients, NotificationPreferenceChannel.InApp).ConfigureAwait(false);
        // 计划里点名的收件人用指定的阅读状态，其余的由条目自己推出
        var wanted = plan.Receipts.ToDictionary(static r => r.UserName, static r => r.Receipt, StringComparer.Ordinal);
        var delivered = 0;
        foreach (var user in readers.Where(users.ContainsKey).Select(id => users[id]))
        {
            delivered++;
            var receipt = DemoSeedRows.Receipt(notification, user, wanted.TryGetValue(user.UserName, out var state) ? state : null, now, ids.NewId());
            // 通知已撤回的，收件箱条目跟着删
            if (notification.IsDeleted)
            {
                receipt.IsDeleted = true;
                receipt.DeletedAt = notification.DeletedAt;
                receipt.DeletedBy = notification.DeletedBy;
            }

            batch.Inbox.Add(receipt);
        }

        notification.RecipientCount = delivered;
        // 只走站内信的到此为止
        if (notification.DeliveryChannels == MessageChannels.InApp)
        {
            return Result.Success();
        }

        // 外发与发布同一刻排队，几秒内由发送循环发出
        var queuedAt = notification.PublishedAt!.Value;
        var sender = notification.PublisherId;
        var businessId = notification.Id.ToString("D");
        var contacts = recipients.Where(users.ContainsKey).Select(id => users[id]).ToList();
        // 邮件：发给愿意收邮件又留了邮箱的；没有可用的模板即一封都不写
        if (notification.DeliveryChannels.HasFlag(MessageChannels.Email))
        {
            var rendered = await DemoSeedRows.RenderAsync(context, side, TemplateChannel.Email, NotificationService.EmailTemplate, [new("title", notification.Title), new("content", notification.Content), new("link", notification.Link)]).ConfigureAwait(false);
            if (!rendered.TryGetValue(out var found))
            {
                return rendered.Error!;
            }

            var config = await context.Services.GetRequiredService<ChannelConfigService>().ResolveEmailAsync(side, context.CancellationToken).ConfigureAwait(false);
            var accepting = (await DemoSeedRows.AcceptingAsync(context, notification, recipients, NotificationPreferenceChannel.Email).ConfigureAwait(false)).ToHashSet();
            if (found.TryGetValue(out var email))
            {
                batch.Emails.AddRange(contacts.Where(u => accepting.Contains(u.Id) && !string.IsNullOrWhiteSpace(u.Email)).Select((u, i) =>
                    DemoSeedRows.Email(side, ids.NewId(), u, email, DemoSeedRows.Outcome(notification.Title, u.UserName, _emailErrors), queuedAt.AddMilliseconds(i * 40), sender, config?.Id, "notification", businessId)));
            }
        }

        // 短信：规则同邮件，看的是手机号
        if (notification.DeliveryChannels.HasFlag(MessageChannels.Sms))
        {
            var rendered = await DemoSeedRows.RenderAsync(context, side, TemplateChannel.Sms, NotificationService.SmsTemplate, [new("title", notification.Title)]).ConfigureAwait(false);
            if (!rendered.TryGetValue(out var found))
            {
                return rendered.Error!;
            }

            var config = await context.Services.GetRequiredService<ChannelConfigService>().ResolveSmsAsync(side, context.CancellationToken).ConfigureAwait(false);
            var accepting = (await DemoSeedRows.AcceptingAsync(context, notification, recipients, NotificationPreferenceChannel.Sms).ConfigureAwait(false)).ToHashSet();
            if (found.TryGetValue(out var sms))
            {
                batch.Sms.AddRange(contacts.Where(u => accepting.Contains(u.Id) && !string.IsNullOrWhiteSpace(u.PhoneNumber)).Select((u, i) =>
                    DemoSeedRows.Sms(side, ids.NewId(), u, sms, DemoSeedRows.Outcome(notification.Title, u.UserName, _smsErrors), queuedAt.AddMilliseconds(i * 40), sender, config, "notification", businessId)));
            }
        }

        // 机器人：不分收件人，本侧每个服务商的缺省机器人各一条
        if (notification.DeliveryChannels.HasFlag(MessageChannels.Bot))
        {
            var rendered = await DemoSeedRows.RenderAsync(context, side, TemplateChannel.Bot, NotificationService.BotTemplate, [new("title", notification.Title), new("content", notification.Content), new("link", notification.Link)]).ConfigureAwait(false);
            if (!rendered.TryGetValue(out var found))
            {
                return rendered.Error!;
            }

            if (found.TryGetValue(out var bot))
            {
                var defaults = await context.Services.GetRequiredService<BotConfigService>().DefaultsAsync(side, context.CancellationToken).ConfigureAwait(false);
                batch.Bots.AddRange(defaults.Select(c => DemoSeedRows.Bot(side, ids.NewId(), c, bot.Content.Trim(), DemoSeedRows.Outcome(notification.Title, c.Code, _botErrors), queuedAt, sender, "notification", businessId)));
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 一侧这次要写的全部行
    /// </summary>
    private sealed class Batch
    {
        /// <summary>
        /// 通知
        /// </summary>
        public List<SysNotification> Notifications { get; } = [];

        /// <summary>
        /// 收件箱条目
        /// </summary>
        public List<SysUserNotification> Inbox { get; } = [];

        /// <summary>
        /// 邮件记录
        /// </summary>
        public List<SysEmail> Emails { get; } = [];

        /// <summary>
        /// 短信记录
        /// </summary>
        public List<SysSms> Sms { get; } = [];

        /// <summary>
        /// 机器人消息记录
        /// </summary>
        public List<SysBotMessage> Bots { get; } = [];
    }
}
