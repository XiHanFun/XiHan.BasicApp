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
        if (missing.Count == 0)
        {
            return Result.Success();
        }

        var users = await DemoSeedRows.UsersAsync(context, side).ConfigureAwait(false);
        var byId = users.Values.ToDictionary(static u => u.Id);
        var departments = (await context.Services.GetRequiredService<IOrganizationDirectory>().DepartmentsAsync(context).ConfigureAwait(false)).ToDictionary(static d => d.Code, static d => d.Id, StringComparer.Ordinal);
        var roles = (await context.Services.GetRequiredService<IRoleMemberDirectory>().RolesAsync(context).ConfigureAwait(false)).ToDictionary(static r => r.Code, static r => r.Id, StringComparer.Ordinal);
        var batch = new Batch();
        foreach (var plan in missing)
        {
            if (!users.TryGetValue(plan.Author, out var author) || Targets(plan, users, departments, roles) is not { } targets)
            {
                continue;
            }

            var notification = Build(side, plan, author, targets, now);
            batch.Notifications.Add(notification);
            if (notification.IsPublished)
            {
                var published = await PublishAsync(context, plan, notification, byId, batch, now).ConfigureAwait(false);
                if (published.IsFailure)
                {
                    return published;
                }
            }
        }

        await DemoSeedRows.InsertAsync(context, batch.Notifications).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, batch.Inbox).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, batch.Emails).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, batch.Sms).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, batch.Bots).ConfigureAwait(false);
        return Result.Success();
    }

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
            if (id is null)
            {
                return null;
            }

            found.Add(id.Value);
        }

        return found;
    }

    private SysNotification Build(string side, NoticePlan plan, UserSummary author, IReadOnlyList<Guid> targets, DateTimeOffset now)
    {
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
        if (plan.DeletedDaysAgo is { } deleted)
        {
            notification.IsDeleted = true;
            notification.DeletedAt = now.AddDays(-deleted);
            notification.DeletedBy = author.Id.ToString();
        }

        notification.ModifiedAt = notification.DeletedAt ?? publishedAt;
        return notification;
    }

    private async Task<Result> PublishAsync(InvocationContext context, NoticePlan plan, SysNotification notification, Dictionary<Guid, UserSummary> users, Batch batch, DateTimeOffset now)
    {
        var side = notification.TenantId;
        var recipients = await DemoSeedRows.RecipientsAsync(context, notification.TargetType, NotificationTargets.Parse(notification.TargetIds)).ConfigureAwait(false);
        var readers = await DemoSeedRows.AcceptingAsync(context, notification, recipients, NotificationPreferenceChannel.InApp).ConfigureAwait(false);
        var wanted = plan.Receipts.ToDictionary(static r => r.UserName, static r => r.Receipt, StringComparer.Ordinal);
        var delivered = 0;
        foreach (var user in readers.Where(users.ContainsKey).Select(id => users[id]))
        {
            delivered++;
            var receipt = DemoSeedRows.Receipt(notification, user, wanted.TryGetValue(user.UserName, out var state) ? state : null, now, ids.NewId());
            if (notification.IsDeleted)
            {
                receipt.IsDeleted = true;
                receipt.DeletedAt = notification.DeletedAt;
                receipt.DeletedBy = notification.DeletedBy;
            }

            batch.Inbox.Add(receipt);
        }

        notification.RecipientCount = delivered;
        if (notification.DeliveryChannels == MessageChannels.InApp)
        {
            return Result.Success();
        }

        // 外发与发布同一刻排队，几秒内由发送循环发出
        var queuedAt = notification.PublishedAt!.Value;
        var sender = notification.PublisherId;
        var businessId = notification.Id.ToString("D");
        var contacts = recipients.Where(users.ContainsKey).Select(id => users[id]).ToList();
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

    private sealed class Batch
    {
        public List<SysNotification> Notifications { get; } = [];

        public List<SysUserNotification> Inbox { get; } = [];

        public List<SysEmail> Emails { get; } = [];

        public List<SysSms> Sms { get; } = [];

        public List<SysBotMessage> Bots { get; } = [];
    }
}
