// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.BasicApp.Notification.Middleware;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Notification.Domain.Services;

/// <summary>
/// 新建与修改共用的通知内容
/// </summary>
/// <param name="Title">标题</param>
/// <param name="Content">正文</param>
/// <param name="ContentFormat">正文格式</param>
/// <param name="NotificationType">类型</param>
/// <param name="Priority">优先级</param>
/// <param name="TargetType">投递目标</param>
/// <param name="TargetIds">目标 ID</param>
/// <param name="Icon">图标</param>
/// <param name="Link">链接</param>
/// <param name="BusinessType">关联的业务类型</param>
/// <param name="BusinessId">关联的业务 ID</param>
/// <param name="NeedConfirm">需要确认</param>
/// <param name="IsMandatory">强制阅读</param>
/// <param name="IsBanner">横幅</param>
/// <param name="IsPopup">登录后弹窗</param>
/// <param name="StartsAt">可见起始时间</param>
/// <param name="ExpiresAt">到期时间</param>
/// <param name="Remark">备注</param>
/// <param name="Channels">投递渠道</param>
/// <param name="TenantAudience">投给租户时每个租户里发给谁</param>
public sealed record NotificationDraft(
    string Title,
    string? Content,
    NotificationContentFormat ContentFormat,
    NotificationType NotificationType,
    NotificationPriority Priority,
    NotificationTargetType TargetType,
    IReadOnlyList<Guid> TargetIds,
    string? Icon,
    string? Link,
    string? BusinessType,
    string? BusinessId,
    bool NeedConfirm,
    bool IsMandatory,
    bool IsBanner,
    bool IsPopup,
    DateTimeOffset? StartsAt,
    DateTimeOffset? ExpiresAt,
    string? Remark,
    MessageChannels Channels,
    TenantAudience TenantAudience = TenantAudience.AllUsers);

/// <summary>
/// 投递渠道在请求与响应里按名称列出，在实体里按位组合
/// </summary>
public static class NotificationChannelSet
{
    /// <summary>
    /// 把渠道列表换成按位组合
    /// </summary>
    /// <remarks>
    /// 没给即只有站内信
    /// </remarks>
    /// <param name="channels">渠道</param>
    /// <returns>按位组合</returns>
    public static MessageChannels FromList(IReadOnlyList<DeliveryChannel>? channels)
        => channels is null ? MessageChannels.InApp : channels.Aggregate(MessageChannels.None, static (all, c) => all | (MessageChannels)(int)c);

    /// <summary>
    /// 把按位组合换成渠道列表
    /// </summary>
    /// <param name="channels">按位组合</param>
    /// <returns>渠道</returns>
    public static IReadOnlyList<DeliveryChannel> ToList(MessageChannels channels)
        => [.. Enum.GetValues<DeliveryChannel>().Where(c => channels.HasFlag((MessageChannels)(int)c))];
}

/// <summary>
/// 目标 ID 在实体里存成 JSON 数组
/// </summary>
public static class NotificationTargets
{
    /// <summary>
    /// 解析目标 ID 的 JSON
    /// </summary>
    /// <remarks>
    /// 空或坏的 JSON 即空列表
    /// </remarks>
    /// <param name="json">JSON</param>
    /// <returns>目标 ID</returns>
    public static IReadOnlyList<Guid> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize(json, NotificationJsonContext.Default.ListGuid) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// 把目标 ID 序列化成 JSON
    /// </summary>
    /// <remarks>
    /// 全部（本侧或全部租户）与空列表存为 <see langword="null"/>
    /// </remarks>
    /// <param name="type">投递目标</param>
    /// <param name="ids">目标 ID</param>
    /// <returns>JSON</returns>
    public static string? Serialize(NotificationTargetType type, IReadOnlyList<Guid> ids)
        => type is NotificationTargetType.All or NotificationTargetType.AllTenants || ids.Count == 0 ? null : JsonSerializer.Serialize(ids.Distinct().ToList(), NotificationJsonContext.Default.ListGuid);

    /// <summary>
    /// 是不是投给租户的目标
    /// </summary>
    /// <param name="type">投递目标</param>
    /// <returns>全部租户、按套餐或指定的租户</returns>
    public static bool IsTenantTarget(NotificationTargetType type) => type is NotificationTargetType.AllTenants or NotificationTargetType.Editions or NotificationTargetType.Tenants;

    /// <summary>
    /// 不用指定目标 ID 的目标
    /// </summary>
    /// <param name="type">投递目标</param>
    /// <returns>本侧全部或全部租户</returns>
    public static bool IsWholeTarget(NotificationTargetType type) => type is NotificationTargetType.All or NotificationTargetType.AllTenants;
}

/// <summary>
/// <c>ReceiveNotification</c> 的推送载荷
/// </summary>
/// <remarks>
/// 与壳层 <c>use-signalr-integration</c> 读的字段一致。<see cref="Type"/> 是提示的色调，
/// 由类型换算（紧急 → Error、安全 → Warning、业务 → Success、其余 Info）；各人收件箱的那一条 ID 不同，载荷里不带，客户端收到后重取收件箱
/// </remarks>
/// <param name="Type">提示色调：Info、Success、Warning、Error</param>
/// <param name="Title">标题</param>
/// <param name="Content">正文</param>
/// <param name="ContentFormat">正文格式</param>
/// <param name="NotificationId">通知 ID</param>
/// <param name="NotificationType">类型</param>
/// <param name="NotificationStatus">阅读状态（推送时都是未读）</param>
/// <param name="SendTime">发布时间</param>
public sealed record NotificationPushPayload(string Type, string Title, string? Content, NotificationContentFormat ContentFormat, Guid NotificationId, NotificationType NotificationType, UserNotificationStatus NotificationStatus, DateTimeOffset SendTime);

/// <summary>
/// 通知公告的规则
/// </summary>
/// <remarks>
/// 草稿可改可删；发布时按目标解析出当前一侧此刻正常的接收人（角色、部门的候选再经 <see cref="RecipientKind.User"/> 筛一遍），
/// 写进各自的收件箱，调用提交之后经实时连接推送；提醒只推给未读或未确认的；删除已发布的通知同时从收件箱里移除
/// 平台一侧投给租户的通知（群发）：发布只按目标展开成逐租户的投递行，由投递作业进各租户建副本（<see cref="DeliverCopyAsync"/>）；删除即把投递转为撤回，由作业删各租户里的副本（<see cref="WithdrawCopiesAsync"/>）
/// </remarks>
/// <param name="rows">按侧读写</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时钟</param>
/// <param name="sources">接收人来源</param>
/// <param name="pushes">实时推送（没装 Realtime 即没有）</param>
/// <param name="sender">邮件与短信的发送（扇出）</param>
/// <param name="directory">用户目录（接收人的邮箱与手机号）</param>
/// <param name="locales">接收人收消息用的语言（邮件与短信按它挑模板）</param>
/// <param name="bots">群机器人的消息</param>
/// <param name="preferences">用户的通知偏好（没装 Identity 即不过滤）</param>
/// <param name="tenants">租户目录（没装 Tenancy 即不能群发）</param>
/// <param name="broadcasts">提交后入队投递作业</param>
public sealed class NotificationService(SideRows rows, IIdGenerator<Guid> ids, TimeProvider clock, IEnumerable<IRecipientSource> sources, IEnumerable<IRealtimePush> pushes, IMessageSender sender, IEnumerable<IUserDirectory> directory, IEnumerable<IUserLocales> locales, IBotMessenger bots, IEnumerable<INotificationPreferences> preferences, IEnumerable<ITenantDirectory> tenants, BroadcastSignal broadcasts)
{
    /// <summary>
    /// 通知邮件的模板编码
    /// </summary>
    public const string EmailTemplate = "email-notification";

    /// <summary>
    /// 通知短信的模板编码
    /// </summary>
    public const string SmsTemplate = "sms-notification";

    /// <summary>
    /// 机器人渠道的通知模板编码
    /// </summary>
    /// <remarks>
    /// 变量 <c>title / content / link / brand</c>，空的正文与链接为空值
    /// </remarks>
    public const string BotTemplate = "bot-notification";

    private readonly IRecipientSource[] _sources = sources.ToArray();
    private readonly IRealtimePush? _push = pushes.FirstOrDefault();
    private readonly IUserDirectory? _directory = directory.FirstOrDefault();
    private readonly IUserLocales? _locales = locales.FirstOrDefault();
    private readonly INotificationPreferences? _preferences = preferences.FirstOrDefault();
    private readonly ITenantDirectory? _tenants = tenants.FirstOrDefault();

    /// <summary>
    /// 调用方本人（访问令牌的 <c>sub</c>）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>用户 ID；外部令牌不是本应用用户即为 <see langword="null"/></returns>
    public static Guid? CallerOf(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Guid.TryParse(context.GetSecurity().Principal.Id, out var id) ? id : null;
    }

    /// <summary>
    /// 校验草稿内容
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="draft">草稿</param>
    /// <returns>结果</returns>
    public static Result Validate(InvocationContext context, NotificationDraft draft)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(draft);
        // 先核对与谁发无关的：标题、可见时段、目标，渠道里必须有站内信
        if (string.IsNullOrWhiteSpace(draft.Title))
        {
            return Error.Validation(NotificationErrors.TitleBlank, NotificationMessages.TitleBlank);
        }

        if (draft.StartsAt is { } starts && draft.ExpiresAt is { } expires && expires <= starts)
        {
            return Error.Validation(NotificationErrors.WindowInvalid, NotificationMessages.WindowInvalid);
        }

        if (!NotificationTargets.IsWholeTarget(draft.TargetType) && draft.TargetIds.Count == 0)
        {
            return Error.Validation(NotificationErrors.TargetsRequired, NotificationMessages.TargetsRequired, MessageArguments.Of(("targetType", draft.TargetType.ToString())));
        }

        if (!draft.Channels.HasFlag(MessageChannels.InApp))
        {
            return Error.Validation(NotificationErrors.ChannelsInvalid, NotificationMessages.ChannelsInvalid);
        }

        // 再核对这一侧能不能投：部门只在租户里有；投给租户的只能由平台发，且不走机器人渠道
        if (draft.TargetType == NotificationTargetType.Department && context.GetSecurity().Tenant is null)
        {
            return Error.Validation(NotificationErrors.DepartmentNeedsTenant, NotificationMessages.DepartmentNeedsTenant);
        }

        if (NotificationTargets.IsTenantTarget(draft.TargetType))
        {
            if (context.GetSecurity().Tenant is not null)
            {
                return Error.Validation(NotificationErrors.TenantTargetPlatformOnly, NotificationMessages.TenantTargetPlatformOnly);
            }

            if (draft.Channels.HasFlag(MessageChannels.Bot))
            {
                return Error.Validation(NotificationErrors.TenantTargetBotChannel, NotificationMessages.TenantTargetBotChannel);
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 新建草稿
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="draft">内容</param>
    /// <returns>新通知</returns>
    public async Task<Result<SysNotification>> CreateAsync(InvocationContext context, NotificationDraft draft)
    {
        ArgumentNullException.ThrowIfNull(context);
        var valid = Validate(context, draft);
        if (valid.IsFailure)
        {
            return valid.Error!;
        }

        // 只落草稿，接收人与推送留到发布时处理
        var notification = new SysNotification { Id = ids.NewId(), TenantId = SideRows.SideOf(context) };
        Apply(notification, draft);
        await rows.InsertAsync(notification, context.CancellationToken).ConfigureAwait(false);
        return notification;
    }

    /// <summary>
    /// 发一条系统投递：不经草稿，接收人与渠道核对过了才落库
    /// </summary>
    /// <remarks>
    /// 系统投递不进通知公告管理，发不出去时没有人能去补发，所以失败时不留通知；调用方多半只记下失败、照常提交自己的事务
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="draft">内容，只能投给本侧的人</param>
    /// <param name="ignorePreferences">不看接收人的通知偏好（账号安全提醒）</param>
    /// <returns>送达的人数</returns>
    public async Task<Result<int>> DeliverAsync(InvocationContext context, NotificationDraft draft, bool ignorePreferences)
    {
        ArgumentNullException.ThrowIfNull(context);
        var valid = Validate(context, draft);
        if (valid.IsFailure)
        {
            return valid.Error!;
        }

        var notification = new SysNotification { Id = ids.NewId(), TenantId = SideRows.SideOf(context), IsSystem = true };
        Apply(notification, draft);
        return await SendAsync(context, notification, isNew: true, ignorePreferences).ConfigureAwait(false);
    }

    /// <summary>
    /// 修改草稿
    /// </summary>
    /// <remarks>
    /// 已发布的不能改
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">通知</param>
    /// <param name="draft">新内容</param>
    /// <returns>结果</returns>
    public async Task<Result> UpdateAsync(InvocationContext context, SysNotification notification, NotificationDraft draft)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(notification);
        // 已发布的内容接收人可能看过了，不能再改
        if (notification.IsPublished)
        {
            return Published(notification);
        }

        var valid = Validate(context, draft);
        if (valid.IsFailure)
        {
            return valid;
        }

        Apply(notification, draft);
        await rows.UpdateAsync(notification, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 按 ID 取当前一侧的通知
    /// </summary>
    /// <remarks>
    /// 系统投递与平台群发在租户里的副本不归通知公告管理，当作不存在
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="id">通知 ID</param>
    /// <returns>通知；不存在即 <c>NOTIFICATION_NOTFOUND_001</c></returns>
    public async Task<Result<SysNotification>> FindAsync(InvocationContext context, Guid id)
    {
        ArgumentNullException.ThrowIfNull(context);
        var found = await rows.FindAsync<SysNotification>(SideRows.SideOf(context), id, context.CancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var notification) && !notification.IsSystem && notification.SourceNotificationId is null
            ? notification
            : Error.NotFound(NotificationErrors.NotificationNotFound, NotificationMessages.NotificationNotFound, MessageArguments.Of(("id", id)));
    }

    /// <summary>
    /// 发布：解析接收人、写收件箱、提交后推送
    /// </summary>
    /// <remarks>
    /// 投给租户的只记下逐租户的投递，见 <see cref="QueueTenantDeliveriesAsync"/>
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">草稿</param>
    /// <returns>送达的人数；投给租户的是排队投递的租户数</returns>
    public async Task<Result<int>> PublishAsync(InvocationContext context, SysNotification notification)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(notification);
        if (notification.IsPublished)
        {
            return Published(notification);
        }

        // 投给租户的另走群发：这里只排队，由作业逐家投递
        return NotificationTargets.IsTenantTarget(notification.TargetType)
            ? await QueueTenantDeliveriesAsync(context, notification).ConfigureAwait(false)
            : await SendAsync(context, notification, isNew: false, ignorePreferences: false).ConfigureAwait(false);
    }

    /// <summary>
    /// 把一条投给本侧的通知发出去
    /// </summary>
    /// <remarks>
    /// 依次核对接收人与渠道、写收件箱、记为已发布、外发，提交后推送；核对不过时什么都没写
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">要发的通知，成功后为已发布</param>
    /// <param name="isNew">还没落库的（系统投递与群发的副本），直接以已发布的样子插入；否则是库里的草稿，改成已发布</param>
    /// <param name="ignorePreferences">不看接收人的通知偏好（账号安全提醒）</param>
    /// <returns>送达的人数</returns>
    private async Task<Result<int>> SendAsync(InvocationContext context, SysNotification notification, bool isNew, bool ignorePreferences)
    {
        var resolved = await RecipientsAsync(context, notification).ConfigureAwait(false);
        if (!resolved.TryGetValue(out var recipients))
        {
            return resolved.Error!;
        }

        if (recipients.Count == 0)
        {
            return Error.Validation(NotificationErrors.NoRecipients, NotificationMessages.NoRecipients);
        }

        // 渠道先核对能发再写：开了邮件或短信却没有可用的配置与模板即整次发布失败，不悄悄只发站内信
        var channels = notification.DeliveryChannels;
        foreach (var (flag, kind, template) in new[] { (MessageChannels.Email, MessageKind.Email, EmailTemplate), (MessageChannels.Sms, MessageKind.Sms, SmsTemplate) })
        {
            if (channels.HasFlag(flag) && !await sender.CanSendAsync(context, kind, template).ConfigureAwait(false))
            {
                return Error.Unavailable(NotificationErrors.ChannelUnavailable, NotificationMessages.ChannelUnavailable, MessageArguments.Of(("kind", kind.ToString())));
            }
        }

        if (channels.HasFlag(MessageChannels.Bot) && !await bots.CanSendAsync(context, BotTemplate).ConfigureAwait(false))
        {
            return Error.Unavailable(NotificationErrors.ChannelUnavailable, NotificationMessages.ChannelUnavailable, MessageArguments.Of(("kind", "Bot")));
        }

        // 通知偏好：站内信只发给愿意收站内信的人，邮件与短信在扇出时各按自己的渠道筛；强制阅读与紧急通知不筛
        var side = SideRows.SideOf(context);
        var readers = ignorePreferences ? recipients : await AcceptingAsync(notification, recipients, NotificationPreferenceChannel.InApp, context.CancellationToken).ConfigureAwait(false);
        var inbox = readers.Select(userId => new SysUserNotification { Id = ids.NewId(), TenantId = side, NotificationId = notification.Id, UserId = userId }).ToList();
        if (inbox.Count > 0)
        {
            await rows.InsertRangeAsync(inbox, context.CancellationToken).ConfigureAwait(false);
        }

        // 记为已发布；接收人数记的是收件箱里有这条的人数
        notification.IsPublished = true;
        notification.PublishedAt = clock.GetUtcNow();
        notification.PublisherId = CallerOf(context);
        notification.RecipientCount = readers.Count;
        if (isNew)
        {
            await rows.InsertAsync(notification, context.CancellationToken).ConfigureAwait(false);
        }
        else
        {
            await rows.UpdateAsync(notification, context.CancellationToken).ConfigureAwait(false);
        }

        var fanned = await FanOutAsync(context, notification, channels, recipients).ConfigureAwait(false);
        if (fanned.IsFailure)
        {
            return fanned.Error!;
        }

        // 推送随提交发出，事务回滚就不会推
        await PushAsync(context, notification, readers).ConfigureAwait(false);
        return readers.Count;
    }

    /// <summary>
    /// 一次发布的进度任务标识
    /// </summary>
    /// <remarks>
    /// 同一次调用的几条进度共用，灵动岛靠它复用同一条
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>任务标识</returns>
    public static string PublishTaskIdOf(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return $"notification-publish:{context.TraceId}";
    }

    /// <summary>
    /// 把发布成功的进度推给发布人，随提交发出
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="recipients">接收人数；投给租户的是排队投递的租户数</param>
    /// <param name="tenants">是投给租户的</param>
    /// <returns>记下即完成</returns>
    public async Task PushPublishedAsync(InvocationContext context, int recipients, bool tenants = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没装实时推送，或发布人不是本应用用户（外部令牌），没处可推
        if (_push is null || CallerOf(context) is not { } publisher)
        {
            return;
        }

        var payload = TaskProgressPayload.Succeeded(
            PublishTaskIdOf(context),
            context.Localize(NotificationMessages.PublishProgressSucceeded),
            context.Localize(tenants ? NotificationMessages.PublishProgressQueuedDetail : NotificationMessages.PublishProgressSucceededDetail, MessageArguments.Of(("count", recipients))),
            NotificationPages.Notifications.Route);
        await _push.SendAsync(RealtimeHubs.Notification, RealtimeAudience.UsersIn(SideRows.SideOf(context), [publisher]), RealtimeMethods.TaskProgress, payload, NotificationJsonContext.Default.TaskProgressPayload, context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 提醒：再推给未读或（需要确认时）未确认的接收人
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">已发布的通知</param>
    /// <returns>推送的人数</returns>
    public async Task<Result<int>> RemindAsync(InvocationContext context, SysNotification notification)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(notification);
        // 草稿还没有接收人，无从提醒
        if (!notification.IsPublished)
        {
            return Error.Conflict(NotificationErrors.NotPublished, NotificationMessages.NotPublished, MessageArguments.Of(("id", notification.Id), ("title", notification.Title)));
        }

        var pending = await rows.Query<SysUserNotification>(SideRows.SideOf(context))
            .Where(u => u.NotificationId == notification.Id)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        // 只提醒还有事没做的：没读的，以及需要确认却没确认的
        var users = pending.Where(u => u.Status == UserNotificationStatus.Unread || (notification.NeedConfirm && u.ConfirmedAt is null)).Select(static u => u.UserId).ToList();
        await PushAsync(context, notification, users).ConfigureAwait(false);
        return users.Count;
    }

    /// <summary>
    /// 批量删除通知
    /// </summary>
    /// <remarks>
    /// 已发布的连同收件箱里的那一条一起软删除；投给租户的把各租户的投递转为撤回，由投递作业删各租户里的副本；系统投递与群发的副本当作不存在
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="notificationIds">通知 ID</param>
    /// <returns>批量结果</returns>
    public async Task<BatchResult> DeleteAsync(InvocationContext context, IReadOnlyList<Guid> notificationIds)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(notificationIds);
        var side = SideRows.SideOf(context);
        var wanted = notificationIds.Distinct().ToList();
        var found = (await rows.Query<SysNotification>(side).Where(n => wanted.Contains(n.Id) && !n.IsSystem && n.SourceNotificationId == null).ToListAsync(context.CancellationToken).ConfigureAwait(false)).ToDictionary(static n => n.Id);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in wanted)
        {
            if (!found.TryGetValue(id, out var notification))
            {
                failed.Add(new BatchFailure(id, NotificationErrors.NotificationNotFound, NotificationMessages.NotificationNotFound.L(("id", id))));
                continue;
            }

            await rows.SoftDeleteAsync(notification, context.CancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        await RemoveInboxAsync(side, [.. succeeded.Where(id => found[id].IsPublished)], context.CancellationToken).ConfigureAwait(false);
        var broadcast = succeeded.Where(id => found[id].IsPublished && NotificationTargets.IsTenantTarget(found[id].TargetType)).ToList();
        if (broadcast.Count > 0)
        {
            var deliveries = await rows.Query<SysNotificationTenantDelivery>(side).Where(d => broadcast.Contains(d.NotificationId)).ToListAsync(context.CancellationToken).ConfigureAwait(false);
            foreach (var delivery in deliveries)
            {
                // 送达过的要进租户删副本；还没送达、失败的租户里没有副本，直接记为已撤回
                delivery.Status = delivery.Status == NotificationTenantDeliveryStatus.Delivered ? NotificationTenantDeliveryStatus.Withdrawing : NotificationTenantDeliveryStatus.Withdrawn;
            }

            await rows.UpdateRangeAsync(deliveries, context.CancellationToken).ConfigureAwait(false);
            broadcasts.Request();
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 把平台群发投进当前租户：建一条副本并按租户内接收人展开收件箱
    /// </summary>
    /// <remarks>
    /// 在目标租户的调用里执行（投递作业经 <c>ITenantScopeRunner</c> 进来），副本的读写、接收人解析、偏好与外发渠道都按这个租户来。已经有这条群发的副本即视为已送达，作业重入不会重复投
    /// </remarks>
    /// <param name="context">目标租户里的调用</param>
    /// <param name="source">平台一侧那条已发布的通知（在平台一侧读出的快照）</param>
    /// <returns>副本 ID 与接收人数；没有接收人、渠道不可用等即失败</returns>
    public async Task<Result<(Guid CopyId, int Recipients)>> DeliverCopyAsync(InvocationContext context, SysNotification source)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(source);
        var side = SideRows.SideOf(context);
        var sourceId = source.Id;
        // 先看这个租户投过没有：作业可能重跑，投过的直接返回上次的结果
        var existing = await rows.Query<SysNotification>(side).Where(n => n.SourceNotificationId == sourceId).Take(1).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        if (existing.Count > 0)
        {
            return (existing[0].Id, existing[0].RecipientCount);
        }

        // 受众缺省是租户全员；只发管理员的换成指定用户，一个管理员都没有就是没有接收人
        var targetType = NotificationTargetType.All;
        IReadOnlyList<Guid> targets = [];
        if (source.TenantAudience == TenantAudience.Admins)
        {
            targets = _tenants is null ? [] : await _tenants.AdminsAsync(context).ConfigureAwait(false);
            if (targets.Count == 0)
            {
                return Error.Validation(NotificationErrors.NoRecipients, NotificationMessages.NoRecipients);
            }

            targetType = NotificationTargetType.User;
        }

        // 照源通知建副本并当场发出，发不出去就不留副本；机器人渠道去掉，平台的群发不进租户的群
        var copy = new SysNotification { Id = ids.NewId(), TenantId = side, SourceNotificationId = sourceId };
        Apply(copy, new NotificationDraft(
            source.Title, source.Content, source.ContentFormat, source.NotificationType, source.Priority, targetType, targets, source.Icon, source.Link, source.BusinessType, source.BusinessId,
            source.NeedConfirm, source.IsMandatory, source.IsBanner, source.IsPopup, source.StartsAt, source.ExpiresAt, null, source.DeliveryChannels & ~MessageChannels.Bot));
        var published = await SendAsync(context, copy, isNew: true, ignorePreferences: false).ConfigureAwait(false);
        return published.TryGetValue(out var count) ? (copy.Id, count) : published.Error!;
    }

    /// <summary>
    /// 撤回平台群发在当前租户里的副本，连同收件箱条目
    /// </summary>
    /// <param name="context">目标租户里的调用</param>
    /// <param name="sourceId">平台那条通知的 ID</param>
    /// <returns>删掉的副本数（已经没有即 0）</returns>
    public async Task<int> WithdrawCopiesAsync(InvocationContext context, Guid sourceId)
    {
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        var copies = await rows.Query<SysNotification>(side).Where(n => n.SourceNotificationId == sourceId).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        foreach (var copy in copies)
        {
            await rows.SoftDeleteAsync(copy, context.CancellationToken).ConfigureAwait(false);
        }

        await RemoveInboxAsync(side, [.. copies.Select(static c => c.Id)], context.CancellationToken).ConfigureAwait(false);
        return copies.Count;
    }

    /// <summary>
    /// 把失败的租户投递改回排队，提交后入队投递作业
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">已发布、投给租户的通知</param>
    /// <param name="tenantIds">只重投这些租户；为空即全部失败的</param>
    /// <returns>改回排队的家数</returns>
    public async Task<Result<int>> RedeliverAsync(InvocationContext context, SysNotification notification, IReadOnlyCollection<string>? tenantIds)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(notification);
        var broadcast = EnsureBroadcast(notification);
        if (broadcast.IsFailure)
        {
            return broadcast.Error!;
        }

        var notificationId = notification.Id;
        // 只重投失败的：送达过的不再投，排队中的作业自会处理
        var failed = await rows.Query<SysNotificationTenantDelivery>(SideRows.SideOf(context))
            .Where(d => d.NotificationId == notificationId && d.Status == NotificationTenantDeliveryStatus.Failed)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var picked = tenantIds is { Count: > 0 } ? failed.Where(d => tenantIds.Contains(d.TargetTenantId, StringComparer.Ordinal)).ToList() : failed;
        // 失败转回排队，清掉上次的错误
        foreach (var delivery in picked)
        {
            delivery.Status = NotificationTenantDeliveryStatus.Pending;
            delivery.ErrorCode = null;
            delivery.ErrorMessage = null;
            delivery.ErrorMessageKey = null;
            delivery.ErrorArguments = null;
        }

        await rows.UpdateRangeAsync(picked, context.CancellationToken).ConfigureAwait(false);
        // 记下要入队，提交成功后投递作业才开始跑
        if (picked.Count > 0)
        {
            broadcasts.Request();
        }

        return picked.Count;
    }

    /// <summary>
    /// 只有已发布、投给租户的通知有逐租户的投递
    /// </summary>
    /// <param name="notification">通知</param>
    /// <returns>不是即冲突</returns>
    public static Result EnsureBroadcast(SysNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (!NotificationTargets.IsTenantTarget(notification.TargetType))
        {
            return Error.Conflict(NotificationErrors.NotTenantBroadcast, NotificationMessages.NotTenantBroadcast, MessageArguments.Of(("id", notification.Id), ("title", notification.Title)));
        }

        return notification.IsPublished
            ? Result.Success()
            : Error.Conflict(NotificationErrors.NotPublished, NotificationMessages.NotPublished, MessageArguments.Of(("id", notification.Id), ("title", notification.Title)));
    }

    /// <summary>
    /// 投给租户的通知只在平台一侧、另要群发权限
    /// </summary>
    /// <param name="permissions">权限检查器</param>
    /// <param name="context">调用上下文</param>
    /// <returns>租户一侧即 <c>NOTIFICATION_VALIDATION_019</c>，没有权限即 <c>NOTIFICATION_DENIED_003</c></returns>
    public static async Task<Result> EnsureCanBroadcastAsync(IPermissionChecker permissions, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentNullException.ThrowIfNull(context);
        if (context.GetSecurity().Tenant is not null)
        {
            return Error.Validation(NotificationErrors.TenantTargetPlatformOnly, NotificationMessages.TenantTargetPlatformOnly);
        }

        // 群发另要一个权限：能发本侧通知的不一定能发给各租户
        var granted = await permissions.HasPermissionAsync(context.GetSecurity(), NotificationPermissions.NotificationsBroadcast, context.CancellationToken).ConfigureAwait(false);
        if (!granted.TryGetValue(out var allowed))
        {
            return granted.Error!;
        }

        return allowed ? Result.Success() : Error.Denied(NotificationErrors.BroadcastDenied, NotificationMessages.BroadcastDenied);
    }

    /// <summary>
    /// 投给租户的通知不在平台这边逐人提醒、列接收人
    /// </summary>
    /// <param name="notification">通知</param>
    /// <returns>是群发即冲突</returns>
    public static Result EnsureNotBroadcast(SysNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return NotificationTargets.IsTenantTarget(notification.TargetType)
            ? Error.Conflict(NotificationErrors.BroadcastPerTenant, NotificationMessages.BroadcastPerTenant, MessageArguments.Of(("id", notification.Id), ("title", notification.Title)))
            : Result.Success();
    }

    /// <summary>
    /// 发布投给租户的通知：按目标选出租户、每家记一行排队的投递，提交后入队投递作业
    /// </summary>
    /// <remarks>
    /// 请求里不碰任何租户库。外发渠道按平台一侧核对能发（租户没有自己的配置即用平台的）；目标里认不出的套餐或租户即失败，一家也没选中即没有接收人
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">草稿，成功后转为已发布</param>
    /// <returns>排队投递的租户数</returns>
    private async Task<Result<int>> QueueTenantDeliveriesAsync(InvocationContext context, SysNotification notification)
    {
        // 发布时把存着的草稿再核对一遍
        var valid = Validate(context, new NotificationDraft(notification.Title, null, notification.ContentFormat, notification.NotificationType, notification.Priority, notification.TargetType, NotificationTargets.Parse(notification.TargetIds), null, null, null, null, false, false, false, false, notification.StartsAt, notification.ExpiresAt, null, notification.DeliveryChannels));
        if (valid.IsFailure)
        {
            return valid.Error!;
        }

        // 没装租户包就没有租户目录，选不出租户
        if (_tenants is null)
        {
            return Error.Unavailable(NotificationErrors.TenantDirectoryMissing, NotificationMessages.TenantDirectoryMissing);
        }

        // 开了邮件或短信却发不了，整次发布失败，不等到逐家投递时才发现
        foreach (var (flag, kind, template) in new[] { (MessageChannels.Email, MessageKind.Email, EmailTemplate), (MessageChannels.Sms, MessageKind.Sms, SmsTemplate) })
        {
            if (notification.DeliveryChannels.HasFlag(flag) && !await sender.CanSendAsync(context, kind, template).ConfigureAwait(false))
            {
                return Error.Unavailable(NotificationErrors.ChannelUnavailable, NotificationMessages.ChannelUnavailable, MessageArguments.Of(("kind", kind.ToString())));
            }
        }

        // 按目标选出租户：有认不出的套餐或租户就整次失败，不悄悄漏发
        var selection = notification.TargetType switch
        {
            NotificationTargetType.Editions => TenantSelection.Editions,
            NotificationTargetType.Tenants => TenantSelection.Tenants,
            _ => TenantSelection.All,
        };
        var selected = await _tenants.SelectAsync(context, selection, NotificationTargets.Parse(notification.TargetIds)).ConfigureAwait(false);
        if (selected.Unknown.Count > 0)
        {
            return Error.Validation(NotificationErrors.TenantTargetsUnknown, NotificationMessages.TenantTargetsUnknown, MessageArguments.Of(("ids", string.Join(", ", selected.Unknown))));
        }

        if (selected.Tenants.Count == 0)
        {
            return Error.Validation(NotificationErrors.NoRecipients, NotificationMessages.NoRecipients);
        }

        var side = SideRows.SideOf(context);
        // 每家记一行排队中的投递，通知转为已发布；接收人数先为 0，由投递作业汇总各家后写回
        var deliveries = selected.Tenants.Select(t => new SysNotificationTenantDelivery { Id = ids.NewId(), TenantId = side, NotificationId = notification.Id, TargetTenantId = t.TenantId, TargetTenantName = t.Name }).ToList();
        await rows.InsertRangeAsync(deliveries, context.CancellationToken).ConfigureAwait(false);
        notification.IsPublished = true;
        notification.PublishedAt = clock.GetUtcNow();
        notification.PublisherId = CallerOf(context);
        notification.RecipientCount = 0;
        await rows.UpdateAsync(notification, context.CancellationToken).ConfigureAwait(false);
        // 记下要入队，提交成功后投递作业才开始跑
        broadcasts.Request();
        return deliveries.Count;
    }

    /// <summary>
    /// 软删除这些通知在收件箱里的条目
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="notificationIds">通知 ID；为空即不处理</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task RemoveInboxAsync(string side, IReadOnlyList<Guid> notificationIds, CancellationToken cancellationToken)
    {
        if (notificationIds.Count == 0)
        {
            return;
        }

        var inbox = await rows.Query<SysUserNotification>(side).Where(u => notificationIds.Contains(u.NotificationId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        foreach (var row in inbox)
        {
            row.IsDeleted = true;
            row.DeletedAt = now;
        }

        await rows.UpdateRangeAsync(inbox, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 已发布过、不能再改或再发的错误
    /// </summary>
    /// <param name="notification">通知</param>
    /// <returns>冲突的错误</returns>
    private static Error Published(SysNotification notification) => Error.Conflict(NotificationErrors.AlreadyPublished, NotificationMessages.AlreadyPublished, MessageArguments.Of(("id", notification.Id), ("title", notification.Title)));

    /// <summary>
    /// 把内容写到通知上
    /// </summary>
    /// <param name="notification">通知，内容会被改写</param>
    /// <param name="draft">内容</param>
    private static void Apply(SysNotification notification, NotificationDraft draft)
    {
        notification.Title = draft.Title.Trim();
        notification.Content = draft.Content;
        notification.ContentFormat = draft.ContentFormat;
        notification.NotificationType = draft.NotificationType;
        notification.Priority = draft.Priority;
        notification.TargetType = draft.TargetType;
        notification.TargetIds = NotificationTargets.Serialize(draft.TargetType, draft.TargetIds);
        notification.Icon = Texts.Trimmed(draft.Icon);
        notification.Link = Texts.Trimmed(draft.Link);
        notification.BusinessType = Texts.Trimmed(draft.BusinessType);
        notification.BusinessId = Texts.Trimmed(draft.BusinessId);
        notification.NeedConfirm = draft.NeedConfirm;
        notification.IsMandatory = draft.IsMandatory;
        notification.IsBanner = draft.IsBanner;
        notification.IsPopup = draft.IsPopup;
        notification.StartsAt = draft.StartsAt;
        notification.ExpiresAt = draft.ExpiresAt;
        notification.Remark = Texts.Trimmed(draft.Remark);
        notification.DeliveryChannels = draft.Channels;
        // 只有投给租户的才分全员与管理员，其余固定为全员
        notification.TenantAudience = NotificationTargets.IsTenantTarget(draft.TargetType) ? draft.TenantAudience : TenantAudience.AllUsers;
    }

    /// <summary>
    /// 按目标找人
    /// </summary>
    /// <remarks>
    /// 只取当前一侧此刻正常的账号：全部与指定用户的来源自己就只给这些，角色与部门的候选再经 <see cref="RecipientKind.User"/> 过滤一遍
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">草稿</param>
    /// <returns>用户 ID，可能一个都没有；草稿不合规或没装对应的接收人来源即失败</returns>
    private async Task<Result<IReadOnlyCollection<Guid>>> RecipientsAsync(InvocationContext context, SysNotification notification)
    {
        var kind = notification.TargetType switch
        {
            NotificationTargetType.Role => RecipientKind.Role,
            NotificationTargetType.Department => RecipientKind.Department,
            NotificationTargetType.User => RecipientKind.User,
            _ => RecipientKind.All,
        };
        var targets = NotificationTargets.Parse(notification.TargetIds);
        // 发布时把存着的草稿再核对一遍
        var draft = new NotificationDraft(notification.Title, null, notification.ContentFormat, notification.NotificationType, notification.Priority, notification.TargetType, targets, null, null, null, null, false, false, false, false, notification.StartsAt, notification.ExpiresAt, null, MessageChannels.InApp);
        var valid = Validate(context, draft);
        if (valid.IsFailure)
        {
            return valid.Error!;
        }

        // 按目标类型取来源；「指定用户」的来源兼作过滤器，所以总要有
        var filter = _sources.FirstOrDefault(static s => s.Kind == RecipientKind.User);
        var source = _sources.FirstOrDefault(s => s.Kind == kind);
        if (filter is null || source is null)
        {
            return Error.Unavailable(NotificationErrors.RecipientSourceMissing, NotificationMessages.RecipientSourceMissing, MessageArguments.Of(("targetType", notification.TargetType.ToString())));
        }

        // 全部与指定用户的来源给出的已是正常账号，角色与部门的候选再过滤一遍
        var candidates = await source.ResolveAsync(context, targets).ConfigureAwait(false);
        return kind is RecipientKind.User or RecipientKind.All
            ? Result.Success(candidates)
            : Result.Success(await filter.ResolveAsync(context, candidates).ConfigureAwait(false));
    }

    /// <summary>
    /// 机器人消息的模板参数
    /// </summary>
    /// <remarks>
    /// 标题、正文与链接；空白的正文与链接给空值，模板里按有无分段；正文按通知的格式先转成 Markdown
    /// </remarks>
    /// <param name="notification">通知</param>
    /// <returns>参数</returns>
    public static IReadOnlyList<KeyValuePair<string, string?>> BotParametersOf(SysNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return
        [
            new("title", notification.Title),
            new("content", BotMarkdown.Of(notification.Content, notification.ContentFormat)),
            new("link", Texts.Trimmed(notification.Link)),
        ];
    }

    /// <summary>
    /// 机器人消息的按钮
    /// </summary>
    /// <param name="notification">通知</param>
    /// <returns>链接是完整的网址时给「查看详情」，站内的相对路径在群里打不开，不给</returns>
    public static IReadOnlyList<BotButton> BotButtonsOf(SysNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return Uri.TryCreate(Texts.Trimmed(notification.Link), UriKind.Absolute, out var link) && (link.Scheme == Uri.UriSchemeHttp || link.Scheme == Uri.UriSchemeHttps)
            ? [BotButton.Link(NotificationMessages.BotButtonDetails, link)]
            : [];
    }

    /// <summary>
    /// 邮件、短信与机器人的扇出
    /// </summary>
    /// <remarks>
    /// 给有邮箱（手机号）的接收人各排队一封（一条），没有的跳过；机器人按本侧每个服务商的缺省机器人各一条；随发布一起提交，由发送循环发出
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">通知</param>
    /// <param name="channels">投递渠道</param>
    /// <param name="recipients">没按站内偏好筛过的接收人</param>
    /// <returns>有一封（一条）排不进队即失败，整次发布随之回滚</returns>
    private async Task<Result> FanOutAsync(InvocationContext context, SysNotification notification, MessageChannels channels, IReadOnlyCollection<Guid> recipients)
    {
        // 机器人发到群里，与接收人无关；没开邮件与短信就到此为止
        if (channels.HasFlag(MessageChannels.Bot))
        {
            var broadcast = await bots.EnqueueAsync(context, new BotMessage(BotTemplate, BotParametersOf(notification), BotButtonsOf(notification), "notification", notification.Id.ToString("D"))).ConfigureAwait(false);
            if (broadcast.IsFailure)
            {
                return broadcast.Error!;
            }
        }

        if (!channels.HasFlag(MessageChannels.Email) && !channels.HasFlag(MessageChannels.Sms))
        {
            return Result.Success();
        }

        // 邮件与短信各按自己渠道的偏好筛人，联系方式合起来查一次
        var byEmail = channels.HasFlag(MessageChannels.Email) ? (await AcceptingAsync(notification, recipients, NotificationPreferenceChannel.Email, context.CancellationToken).ConfigureAwait(false)).ToHashSet() : [];
        var bySms = channels.HasFlag(MessageChannels.Sms) ? (await AcceptingAsync(notification, recipients, NotificationPreferenceChannel.Sms, context.CancellationToken).ConfigureAwait(false)).ToHashSet() : [];
        var wanted = byEmail.Union(bySms).ToList();
        var contacts = _directory is null || wanted.Count == 0 ? new Dictionary<Guid, UserSummary>() : await _directory.FindAsync(wanted, context.CancellationToken).ConfigureAwait(false);
        // 各人按自己的语言收，没有的由发送方定
        var languages = _locales is null || contacts.Count == 0 ? new Dictionary<Guid, string>() : await _locales.PreferredAsync([.. contacts.Keys], context.CancellationToken).ConfigureAwait(false);
        var id = notification.Id.ToString("D");
        foreach (var user in contacts.Values)
        {
            var language = languages.GetValueOrDefault(user.Id);
            // 没填邮箱的跳过邮件，没填手机号的跳过短信
            if (byEmail.Contains(user.Id) && !string.IsNullOrWhiteSpace(user.Email))
            {
                var queued = await sender.EnqueueAsync(context, new OutgoingMessage(MessageKind.Email, user.Email, EmailTemplate, [new("title", notification.Title), new("content", notification.Content), new("link", notification.Link)], user.Id, "notification", id, language)).ConfigureAwait(false);
                if (queued.IsFailure)
                {
                    return queued.Error!;
                }
            }

            if (bySms.Contains(user.Id) && !string.IsNullOrWhiteSpace(user.PhoneNumber))
            {
                var queued = await sender.EnqueueAsync(context, new OutgoingMessage(MessageKind.Sms, user.PhoneNumber, SmsTemplate, [new("title", notification.Title)], user.Id, "notification", id, language)).ConfigureAwait(false);
                if (queued.IsFailure)
                {
                    return queued.Error!;
                }
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 接收人里愿意从这个渠道收这类通知的那些
    /// </summary>
    /// <remarks>
    /// 保持原顺序。强制阅读、紧急通知或没装偏好即全部
    /// </remarks>
    /// <param name="notification">通知</param>
    /// <param name="users">候选接收人</param>
    /// <param name="channel">渠道</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>愿意收的用户</returns>
    private async Task<IReadOnlyCollection<Guid>> AcceptingAsync(SysNotification notification, IReadOnlyCollection<Guid> users, NotificationPreferenceChannel channel, CancellationToken cancellationToken)
    {
        if (_preferences is null || users.Count == 0 || notification.IsMandatory || notification.NotificationType == NotificationType.Emergency)
        {
            return users;
        }

        // 通知类型对到偏好里的类别，没有对应类别的都算公告
        var topic = notification.NotificationType switch
        {
            NotificationType.Security => NotificationPreferenceTopic.Security,
            NotificationType.Todo => NotificationPreferenceTopic.Task,
            _ => NotificationPreferenceTopic.Announcement,
        };
        var accepting = await _preferences.AcceptingAsync(users, channel, topic, cancellationToken).ConfigureAwait(false);
        return [.. users.Where(accepting.Contains)];
    }

    /// <summary>
    /// 把通知实时推给接收人，随提交发出
    /// </summary>
    /// <remarks>
    /// 没装实时推送或没有接收人即不推；不在线的人之后从收件箱看到
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">通知</param>
    /// <param name="users">接收人</param>
    private async Task PushAsync(InvocationContext context, SysNotification notification, IReadOnlyCollection<Guid> users)
    {
        if (_push is null || users.Count == 0)
        {
            return;
        }

        // 前端提示的色调按通知类型取
        var tone = notification.NotificationType switch
        {
            NotificationType.Emergency => "Error",
            NotificationType.Security => "Warning",
            NotificationType.Business => "Success",
            _ => "Info",
        };
        var payload = new NotificationPushPayload(tone, notification.Title, notification.Content, notification.ContentFormat, notification.Id, notification.NotificationType, UserNotificationStatus.Unread, notification.PublishedAt ?? clock.GetUtcNow());
        await _push.SendAsync(RealtimeHubs.Notification, RealtimeAudience.UsersIn(SideRows.SideOf(context), users), RealtimeMethods.ReceiveNotification, payload, NotificationJsonContext.Default.NotificationPushPayload, context.CancellationToken).ConfigureAwait(false);
    }
}
