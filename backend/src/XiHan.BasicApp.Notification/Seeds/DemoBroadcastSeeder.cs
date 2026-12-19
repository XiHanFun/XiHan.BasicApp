// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Seeds;

/// <summary>
/// 演示平台群发种子：投给租户的通知、各家的投递结果与租户里的副本
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 40 + 3（排在演示通知之后），<c>BasicApp:Seed:EnableDemoData</c> 打开才写；全部租户、按套餐与指定租户三种目标，面向全员或只给管理员
/// 照投递作业的口径：平台一侧写通知与每家的投递（已送达或失败，不写排队中、撤回中，免得作业再去处理），
/// 已送达的进那一家建副本、展开收件箱，再把接收、已读与确认人数写回投递、把送达人数汇总回通知；
/// 失败的是发布时还在、送达时已经进不去的租户（到期的 <c>edu</c>），错误取自真去进那一家时的结果
/// 平台通知按标题只首写（含已删除的）；副本按来源通知只首写，删掉（撤回）的不补
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="ids">ID 生成器</param>
/// <param name="clock">时间源</param>
/// <param name="options">种子配置</param>
public sealed class DemoBroadcastSeeder(ITenantScopeRunner runner, IIdGenerator<Guid> ids, TimeProvider clock, SeedOptions options) : ISeeder
{
    private const string SuperAdmin = SeedOptions.SuperAdminUserName;

    private static readonly BroadcastPlan[] _plans =
    [
        new("服务协议与隐私政策更新说明", NotificationType.System, NotificationPriority.High, NotificationTargetType.AllTenants, TenantAudience.AllUsers, SuperAdmin, 5.6)
        {
            Content = "## 本次更新\n\n- 明确租户数据的归属与导出方式；\n- 补充第三方登录与短信服务的数据处理说明；\n- 新增数据保留期限条款。\n\n继续使用即视为同意，请阅读后点击「确认」。",
            Format = NotificationContentFormat.Markdown, PublishedDaysAgo = 5.4, NeedConfirm = true, Mandatory = true, Popup = true, Icon = "lucide:scroll-text",
        },
        new("新功能上线：数据大屏与报表中心", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.Editions, TenantAudience.Admins, "platform.ops", 3.3)
        {
            Content = "专业版与企业版已上线数据大屏与报表中心，管理员可在「报表」中授权成员使用。",
            Editions = [DemoRoster.TenantId, "sample-tech"], PublishedDaysAgo = 3.1, ExpiresInDays = 27, Banner = true, Icon = "lucide:chart-pie", Link = "/reporting/reports",
        },
        new("试用即将到期：请及时续费", NotificationType.Todo, NotificationPriority.High, NotificationTargetType.Tenants, TenantAudience.Admins, "platform.support", 1.3)
        {
            Content = "贵租户的试用期将在 5 天后结束，到期后成员无法登录。如需继续使用，请联系客户经理办理续费或升级。",
            Tenants = ["trial"], PublishedDaysAgo = 1.2, NeedConfirm = true, Icon = "lucide:hourglass",
        },
        new("年度服务满意度调查", NotificationType.Business, NotificationPriority.Low, NotificationTargetType.AllTenants, TenantAudience.AllUsers, SuperAdmin, 12.2)
        {
            Content = "感谢一年来的支持！请花 3 分钟填写年度满意度问卷，帮助我们改进产品与服务。",
            PublishedDaysAgo = 12.01, NeedConfirm = true, Icon = "lucide:smile", Late = ["edu"],
        },
        new("平台计划停机维护（已完成）", NotificationType.System, NotificationPriority.Normal, NotificationTargetType.AllTenants, TenantAudience.AllUsers, "platform.ops", 9.7)
        {
            Content = "平台于本周日凌晨完成数据库升级，服务已全部恢复。本通知已过期。",
            PublishedDaysAgo = 9.5, ExpiresInDays = -8.9, Banner = true, Icon = "lucide:wrench",
        },
        new("2027 年套餐价格调整预告", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.AllTenants, TenantAudience.AllUsers, SuperAdmin, 0.7)
        {
            Content = "明年起专业版与企业版价格调整，老客户续费享原价，草稿待商务确认。",
            Icon = "lucide:tags",
        },
        new("企业版专属：单点登录接入指引", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.Editions, TenantAudience.Admins, "platform.support", 2.2)
        {
            Content = "企业版可接入企业自有的身份提供方，接入前请准备好回调地址与证书。草稿待技术支持补充截图。",
            Editions = [DemoRoster.TenantId], Icon = "lucide:key-round",
        },
    ];

    /// <inheritdoc />
    public string Name => "notification.demo-broadcasts";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 4) + 3;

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
        var cancellationToken = context.CancellationToken;
        var titles = new HashSet<string>(StringComparer.Ordinal);
        var read = await runner.RunAsync(TenantIds.Platform, ctx => WrittenTitlesAsync(ctx, titles), cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read;
        }

        // 发布时还在、送达时进不去的那几家：真去进一次，拿到的错误记进投递
        var probes = new Dictionary<string, Error?>(StringComparer.Ordinal);
        foreach (var tenantId in _plans.Where(p => !titles.Contains(p.Title)).SelectMany(static p => p.Late).Distinct(StringComparer.Ordinal))
        {
            var probe = await runner.RunAsync(tenantId, static _ => ValueTask.FromResult(Result.Success()), cancellationToken).ConfigureAwait(false);
            probes[tenantId] = probe.IsFailure ? probe.Error : null;
        }

        // 平台一侧写通知与逐租户投递，已送达、要进租户建副本的列进 copies
        var copies = new List<Copy>();
        var written = await runner.RunAsync(TenantIds.Platform, ctx => WritePlatformAsync(ctx, titles, probes, copies, now), cancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            return written;
        }

        // 逐家进租户建副本、展开收件箱，人数记进 counts，最后回平台一次写回
        var counts = new List<(Copy Copy, int Recipients, int Read, int Confirmed)>();
        foreach (var tenant in copies.GroupBy(static c => c.TenantId, StringComparer.Ordinal))
        {
            var delivered = await DemoSeedRows.RunOnSideAsync(runner, tenant.Key, DemoSeedRows.IsRequired(tenant.Key), ctx => WriteCopiesAsync(ctx, [.. tenant], counts, now), cancellationToken).ConfigureAwait(false);
            if (delivered.IsFailure)
            {
                return delivered;
            }
        }

        return counts.Count == 0
            ? Result.Success()
            : await runner.RunAsync(TenantIds.Platform, ctx => WriteCountsAsync(ctx, counts, now), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 查出平台一侧已写过的群发标题，含已删除的
    /// </summary>
    /// <param name="context">平台一侧的调用</param>
    /// <param name="titles">写过的标题补进这个集合</param>
    /// <returns>总是成功</returns>
    private static async ValueTask<Result> WrittenTitlesAsync(InvocationContext context, HashSet<string> titles)
    {
        var side = SideRows.SideOf(context);
        // 名字是中文，IN 的值走参数：SqlSugar 拼成字面量时不带 N 前缀，SQL Server 的非中文排序规则下匹配不到
        var wanted = _plans.Select(static p => p.Title).ToList();
        var found = await context.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysNotification)).Queryable<SysNotification>()
            .Where(n => n.TenantId == side && SqlFunc.ContainsArrayUseSqlParameters(wanted, n.Title))
            .Select(static n => n.Title)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        titles.UnionWith(found);
        return Result.Success();
    }

    /// <summary>
    /// 平台一侧写通知与逐租户投递，再列出要建的副本
    /// </summary>
    /// <param name="context">平台一侧的调用</param>
    /// <param name="titles">已写过的标题</param>
    /// <param name="probes">已进不去的租户试进的结果，按租户 ID 索引；进得去为空</param>
    /// <param name="copies">已送达、要进租户建的副本补进这里</param>
    /// <param name="now">此刻</param>
    /// <returns>总是成功</returns>
    private async ValueTask<Result> WritePlatformAsync(InvocationContext context, HashSet<string> titles, Dictionary<string, Error?> probes, List<Copy> copies, DateTimeOffset now)
    {
        var side = SideRows.SideOf(context);
        var cancellationToken = context.CancellationToken;
        // 只写标题还没写过的
        var missing = _plans.Where(p => !titles.Contains(p.Title)).ToList();
        if (missing.Count > 0)
        {
            var users = await DemoSeedRows.UsersAsync(context, side).ConfigureAwait(false);
            var active = (await context.Services.GetRequiredService<ITenantDirectory>().SelectAsync(context, TenantSelection.All, []).ConfigureAwait(false)).Tenants;
            var notifications = new List<SysNotification>();
            var deliveries = new List<SysNotificationTenantDelivery>();
            foreach (var plan in missing)
            {
                // 作者账号不在即跳过这一条
                if (!users.TryGetValue(plan.Author, out var author))
                {
                    continue;
                }

                var (targetIds, tenants) = Targets(plan, active);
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
                    DeliveryChannels = MessageChannels.InApp,
                    TargetType = plan.Target,
                    TargetIds = NotificationTargets.Serialize(plan.Target, targetIds),
                    TenantAudience = plan.Audience,
                    NeedConfirm = plan.NeedConfirm,
                    IsMandatory = plan.Mandatory,
                    IsBanner = plan.Banner,
                    IsPopup = plan.Popup,
                    ExpiresAt = plan.ExpiresInDays is { } expires ? now.AddDays(expires) : null,
                    IsPublished = publishedAt is not null,
                    PublishedAt = publishedAt,
                    PublisherId = publishedAt is null ? null : author.Id,
                    CreatedAt = now.AddDays(-plan.CreatedDaysAgo),
                    CreatedBy = author.Id.ToString(),
                    ModifiedAt = publishedAt,
                };
                notifications.Add(notification);
                // 草稿只写通知，还没有投递
                if (publishedAt is not { } queuedAt)
                {
                    continue;
                }

                // 已发布的逐家记一条投递：此刻生效的租户，加上发布时还在、如今进不去的那几家
                var index = 0;
                foreach (var (tenantId, tenantName) in tenants.Select(static t => (t.TenantId, t.Name)).Concat(plan.Late.Select(LateTenant)))
                {
                    var delivery = new SysNotificationTenantDelivery
                    {
                        Id = ids.NewId(),
                        TenantId = side,
                        NotificationId = notification.Id,
                        TargetTenantId = tenantId,
                        TargetTenantName = tenantName,
                        CreatedAt = queuedAt,
                    };
                    // 试进失败的记为失败，错误码与文案取试进时拿到的；其余记为已送达
                    if (probes.TryGetValue(tenantId, out var error) && error is not null)
                    {
                        delivery.Status = NotificationTenantDeliveryStatus.Failed;
                        delivery.ErrorCode = error.Code;
                        delivery.ErrorMessage = error.Message.Length <= 1024 ? error.Message : error.Message[..1024];
                        delivery.ErrorMessageKey = error.MessageKey;
                        delivery.ErrorArguments = StoredErrors.ArgumentsOf(error) is { Length: <= 1024 } arguments ? arguments : null;
                        delivery.ModifiedAt = queuedAt.AddMinutes(15);
                    }
                    else
                    {
                        // 发布提交后投递作业立即入队，各家依次送达
                        delivery.Status = NotificationTenantDeliveryStatus.Delivered;
                        delivery.CopyId = ids.NewId();
                        delivery.DeliveredAt = queuedAt.AddMinutes(1).AddSeconds(index * 3);
                        delivery.ModifiedAt = delivery.DeliveredAt;
                    }

                    deliveries.Add(delivery);
                    index++;
                }
            }

            await DemoSeedRows.InsertAsync(context, notifications).ConfigureAwait(false);
            await DemoSeedRows.InsertAsync(context, deliveries).ConfigureAwait(false);
        }

        // 已送达的都去核对一遍副本：上次中途失败没建上的这次补上
        var titleList = _plans.Select(static p => p.Title).ToList();
        var rows = context.Services.GetRequiredService<SideRows>();
        var sources = await rows.Query<SysNotification>(side).Where(n => SqlFunc.ContainsArrayUseSqlParameters(titleList, n.Title) && n.IsPublished).ToListAsync(cancellationToken).ConfigureAwait(false);
        var sourceIds = sources.Select(static n => n.Id).ToList();
        var delivered = sourceIds.Count == 0
            ? []
            : await rows.Query<SysNotificationTenantDelivery>(side).Where(d => sourceIds.Contains(d.NotificationId) && d.Status == NotificationTenantDeliveryStatus.Delivered && d.CopyId != null).ToListAsync(cancellationToken).ConfigureAwait(false);
        var byId = sources.ToDictionary(static n => n.Id);
        copies.AddRange(delivered.Select(d => new Copy(d.Id, d.TargetTenantId, d.CopyId!.Value, d.DeliveredAt ?? d.CreatedAt, byId[d.NotificationId])));
        return Result.Success();
    }

    /// <summary>
    /// 把计划里的目标换成目标 ID 与落到的租户
    /// </summary>
    /// <param name="plan">群发计划</param>
    /// <param name="active">此刻生效的全部租户</param>
    /// <returns>存进通知的目标 ID（全部租户时为空），与要投递的租户</returns>
    private static (IReadOnlyList<Guid> TargetIds, IReadOnlyList<TenantEntry> Tenants) Targets(BroadcastPlan plan, IReadOnlyList<TenantEntry> active)
    {
        switch (plan.Target)
        {
            // 计划里用租户指代套餐：取这些租户所在的套餐，再投给这些套餐的全部租户
            case NotificationTargetType.Editions:
                var editions = active.Where(t => plan.Editions.Contains(t.TenantId, StringComparer.Ordinal) && t.EditionId.HasValue).Select(static t => t.EditionId!.Value).Distinct().ToList();
                return (editions, [.. active.Where(t => t.EditionId.HasValue && editions.Contains(t.EditionId.Value))]);
            case NotificationTargetType.Tenants:
                var chosen = active.Where(t => plan.Tenants.Contains(t.TenantId, StringComparer.Ordinal)).ToList();
                return ([.. chosen.Select(static t => t.Id)], chosen);
            // 全部租户：不存目标 ID
            default:
                return ([], active);
        }
    }

    /// <summary>
    /// 已进不去的租户的 ID 与名称
    /// </summary>
    /// <remarks>
    /// 这样的租户不在生效的租户目录里，名称取自演示名册
    /// </remarks>
    /// <param name="tenantId">租户 ID</param>
    /// <returns>租户 ID 与名称；名册里没有即以 ID 当名称</returns>
    private static (string TenantId, string Name) LateTenant(string tenantId)
        => (tenantId, DemoRoster.OtherTenants.FirstOrDefault(t => string.Equals(t.TenantId, tenantId, StringComparison.Ordinal))?.Name ?? tenantId);

    /// <summary>
    /// 在一家租户里建群发的副本并展开收件箱
    /// </summary>
    /// <param name="context">目标租户里的调用</param>
    /// <param name="copies">这一家要建的副本</param>
    /// <param name="counts">每条副本的接收、已读与确认人数补进这里</param>
    /// <param name="now">此刻</param>
    /// <returns>总是成功</returns>
    private async ValueTask<Result> WriteCopiesAsync(InvocationContext context, IReadOnlyList<Copy> copies, List<(Copy Copy, int Recipients, int Read, int Confirmed)> counts, DateTimeOffset now)
    {
        var side = SideRows.SideOf(context);
        // 按来源通知查建过的副本，连已删除（撤回）的一起算，建过就不再补
        var sourceIds = copies.Select(static c => c.Source.Id).ToList();
        var existing = await context.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysNotification)).Queryable<SysNotification>()
            .Where(n => n.TenantId == side && n.SourceNotificationId != null && sourceIds.Contains(n.SourceNotificationId.Value))
            .Select(static n => n.SourceNotificationId)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var pending = copies.Where(c => !existing.Contains(c.Source.Id)).ToList();
        if (pending.Count == 0)
        {
            return Result.Success();
        }

        var users = (await DemoSeedRows.UsersAsync(context, side).ConfigureAwait(false)).Values.ToDictionary(static u => u.Id);
        // 有只给管理员的群发才去查本租户的管理员
        var admins = pending.Any(static c => c.Source.TenantAudience == TenantAudience.Admins)
            ? await context.Services.GetRequiredService<ITenantDirectory>().AdminsAsync(context).ConfigureAwait(false)
            : [];
        var notifications = new List<SysNotification>();
        var inbox = new List<SysUserNotification>();
        foreach (var copy in pending)
        {
            var source = copy.Source;
            // 口径同投递：只给管理员的改成指定用户，其余发给全员；机器人渠道不带进副本
            var targetType = source.TenantAudience == TenantAudience.Admins ? NotificationTargetType.User : NotificationTargetType.All;
            IReadOnlyList<Guid> targets = targetType == NotificationTargetType.User ? admins : [];
            var notification = new SysNotification
            {
                Id = copy.CopyId,
                TenantId = side,
                SourceNotificationId = source.Id,
                Title = source.Title,
                Content = source.Content,
                ContentFormat = source.ContentFormat,
                NotificationType = source.NotificationType,
                Priority = source.Priority,
                Icon = source.Icon,
                Link = source.Link,
                BusinessType = source.BusinessType,
                BusinessId = source.BusinessId,
                DeliveryChannels = source.DeliveryChannels & ~MessageChannels.Bot,
                TargetType = targetType,
                TargetIds = NotificationTargets.Serialize(targetType, targets),
                NeedConfirm = source.NeedConfirm,
                IsMandatory = source.IsMandatory,
                IsBanner = source.IsBanner,
                IsPopup = source.IsPopup,
                StartsAt = source.StartsAt,
                ExpiresAt = source.ExpiresAt,
                IsPublished = true,
                PublishedAt = copy.DeliveredAt,
                CreatedAt = copy.DeliveredAt,
                ModifiedAt = copy.DeliveredAt,
            };
            // 该给管理员而这一家没有管理员：没有接收人，不建副本
            if (targetType == NotificationTargetType.User && targets.Count == 0)
            {
                continue;
            }

            // 按发布的口径解析收件人、套通知偏好，展开成带阅读状态的收件箱条目
            var recipients = await DemoSeedRows.RecipientsAsync(context, targetType, targets).ConfigureAwait(false);
            var readers = await DemoSeedRows.AcceptingAsync(context, notification, recipients, NotificationPreferenceChannel.InApp).ConfigureAwait(false);
            var receipts = readers.Where(users.ContainsKey).Select(id => DemoSeedRows.Receipt(notification, users[id], null, now, ids.NewId())).ToList();
            notification.RecipientCount = receipts.Count;
            notifications.Add(notification);
            inbox.AddRange(receipts);
            counts.Add((copy, receipts.Count, receipts.Count(static r => r.Status == UserNotificationStatus.Read), receipts.Count(static r => r.ConfirmedAt.HasValue)));
        }

        await DemoSeedRows.InsertAsync(context, notifications).ConfigureAwait(false);
        await DemoSeedRows.InsertAsync(context, inbox).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 把各家的人数写回投递，并汇总到平台那条通知
    /// </summary>
    /// <remarks>
    /// 统计作业每 10 分钟回写一次，统计时间写成几分钟之前；送达人数汇总回平台那条通知
    /// </remarks>
    /// <param name="context">平台一侧的调用</param>
    /// <param name="counts">各副本的接收、已读与确认人数</param>
    /// <param name="now">此刻</param>
    /// <returns>总是成功</returns>
    private static async ValueTask<Result> WriteCountsAsync(InvocationContext context, IReadOnlyList<(Copy Copy, int Recipients, int Read, int Confirmed)> counts, DateTimeOffset now)
    {
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        await unitOfWork.EnsureTransactionAsync(context.CancellationToken).ConfigureAwait(false);
        var connection = unitOfWork.ConnectionFor(typeof(SysNotificationTenantDelivery));
        var statsAt = now.AddMinutes(-4);
        // 先把人数写到各家的投递上
        foreach (var (copy, recipients, read, confirmed) in counts)
        {
            var id = copy.DeliveryId;
            await connection.Updateable<SysNotificationTenantDelivery>()
                .SetColumns(d => new SysNotificationTenantDelivery { RecipientCount = recipients, ReadCount = read, ConfirmedCount = confirmed, StatsAt = statsAt })
                .Where(d => d.Id == id)
                .ExecuteCommandAsync(context.CancellationToken).ConfigureAwait(false);
        }

        var rows = context.Services.GetRequiredService<SideRows>();
        var side = SideRows.SideOf(context);
        // 再逐条通知把已送达各家的接收人数加总，写回通知
        foreach (var notificationId in counts.Select(static c => c.Copy.Source.Id).Distinct())
        {
            var delivered = await rows.Query<SysNotificationTenantDelivery>(side)
                .Where(d => d.NotificationId == notificationId && d.Status == NotificationTenantDeliveryStatus.Delivered)
                .Select(static d => d.RecipientCount)
                .ToListAsync(context.CancellationToken).ConfigureAwait(false);
            var total = delivered.Sum();
            await unitOfWork.ConnectionFor(typeof(SysNotification)).Updateable<SysNotification>()
                .SetColumns(n => new SysNotification { RecipientCount = total })
                .Where(n => n.Id == notificationId)
                .ExecuteCommandAsync(context.CancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 一条要在租户里建的群发副本
    /// </summary>
    /// <param name="DeliveryId">投递 ID，人数写回到它</param>
    /// <param name="TenantId">目标租户 ID</param>
    /// <param name="CopyId">副本的 ID，投递上已先记下</param>
    /// <param name="DeliveredAt">送达时间，也是副本的创建与发布时间</param>
    /// <param name="Source">平台那条通知</param>
    private sealed record Copy(Guid DeliveryId, string TenantId, Guid CopyId, DateTimeOffset DeliveredAt, SysNotification Source);

    /// <summary>
    /// 一条演示群发
    /// </summary>
    /// <remarks>
    /// 时间都是距此刻的天数
    /// </remarks>
    /// <param name="Title">标题（首写的业务键）</param>
    /// <param name="Type">类型</param>
    /// <param name="Priority">优先级</param>
    /// <param name="Target">目标：全部租户、按套餐或指定租户</param>
    /// <param name="Audience">每个租户里发给谁</param>
    /// <param name="Author">作者的登录名</param>
    /// <param name="CreatedDaysAgo">创建距今的天数</param>
    private sealed record BroadcastPlan(string Title, NotificationType Type, NotificationPriority Priority, NotificationTargetType Target, TenantAudience Audience, string Author, double CreatedDaysAgo)
    {
        /// <summary>
        /// 正文
        /// </summary>
        public string Content { get; init; } = string.Empty;

        /// <summary>
        /// 正文格式
        /// </summary>
        public NotificationContentFormat Format { get; init; } = NotificationContentFormat.Text;

        /// <summary>
        /// 用来指代套餐的租户 ID，取它们所在的套餐
        /// </summary>
        public IReadOnlyList<string> Editions { get; init; } = [];

        /// <summary>
        /// 指定租户时的租户 ID
        /// </summary>
        public IReadOnlyList<string> Tenants { get; init; } = [];

        /// <summary>
        /// 发布时还在、送达时已进不去的租户 ID
        /// </summary>
        public IReadOnlyList<string> Late { get; init; } = [];

        /// <summary>
        /// 发布距今的天数，空即草稿
        /// </summary>
        public double? PublishedDaysAgo { get; init; }

        /// <summary>
        /// 到期时间距今的天数，负数即已过期
        /// </summary>
        public double? ExpiresInDays { get; init; }

        /// <summary>
        /// 是否需要确认
        /// </summary>
        public bool NeedConfirm { get; init; }

        /// <summary>
        /// 是否必读
        /// </summary>
        public bool Mandatory { get; init; }

        /// <summary>
        /// 是否顶部横幅
        /// </summary>
        public bool Banner { get; init; }

        /// <summary>
        /// 是否登录弹窗
        /// </summary>
        public bool Popup { get; init; }

        /// <summary>
        /// 图标
        /// </summary>
        public string? Icon { get; init; }

        /// <summary>
        /// 跳转链接
        /// </summary>
        public string? Link { get; init; }
    }
}
