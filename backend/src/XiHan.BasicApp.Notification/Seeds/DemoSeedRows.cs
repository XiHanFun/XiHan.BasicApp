// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Seeds;

/// <summary>
/// 演示收件人的阅读状态
/// </summary>
internal enum DemoReceipt
{
    /// <summary>
    /// 未读
    /// </summary>
    Unread = 0,

    /// <summary>
    /// 已读（需要确认的还没确认）
    /// </summary>
    Read = 1,

    /// <summary>
    /// 已读并已确认
    /// </summary>
    Confirmed = 2,
}

/// <summary>
/// 消息中心演示种子共用的写入与取值
/// </summary>
/// <remarks>
/// 演示数据要回填过去的时间：框架仓储与 <c>SideRows</c> 新增时都把创建时间改成此刻，所以这里直接用工作单元的连接批量插入
/// 阅读状态按标题与登录名算出固定的分桶，重跑与换库都得到同一份分布
/// </remarks>
internal static partial class DemoSeedRows
{
    /// <summary>
    /// 访客会登录的演示账号
    /// </summary>
    /// <remarks>
    /// 演示环境开只读模式，访客标不了已读：必读与登录弹窗投给这些人的都写成已读、已确认、弹过，否则一登录就被拦住关不掉
    /// </remarks>
    public static readonly IReadOnlySet<string> KeyAccounts = new HashSet<string>(StringComparer.Ordinal)
    {
        SeedOptions.SuperAdminUserName, DemoRoster.AdminUserName, "manager", "lead", "hr", "platform.ops", "platform.support", "platform.audit",
    };

    /// <summary>
    /// 进一侧执行，进不去的可选一侧即跳过
    /// </summary>
    /// <remarks>
    /// 可选一侧指平台与主演示租户以外的租户，停用或到期即进不去
    /// 失败后再空跑一次分辨原因：空跑也进不去就是这一侧不可用，演示数据不写；空跑进得去就是动作本身的错误，照样返回
    /// </remarks>
    /// <param name="runner">按租户发起调用的运行器</param>
    /// <param name="side">一侧</param>
    /// <param name="required">是否必需（平台与主演示租户）</param>
    /// <param name="action">动作</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>动作的结果；跳过即成功</returns>
    public static async Task<Result> RunOnSideAsync(ITenantScopeRunner runner, string side, bool required, Func<InvocationContext, ValueTask<Result>> action, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(side, action, cancellationToken).ConfigureAwait(false);
        // 成功的与必需的一侧原样返回：必需的进不去也算失败
        if (result.IsSuccess || required)
        {
            return result;
        }

        // 可选的一侧空跑一次：也进不去即跳过，进得去说明是动作本身出错
        var probe = await runner.RunAsync(side, static _ => ValueTask.FromResult(Result.Success()), cancellationToken).ConfigureAwait(false);
        return probe.IsFailure ? Result.Success() : result;
    }

    /// <summary>
    /// 是否必需的一侧：平台与主演示租户
    /// </summary>
    /// <param name="side">一侧</param>
    /// <returns>必需为真，进不去就算种子失败</returns>
    public static bool IsRequired(string side) => side is TenantIds.Platform or DemoRoster.TenantId;

    /// <summary>
    /// 批量插入，保留调用方填的创建时间
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="rows">行，已填 ID、归属与创建时间</param>
    public static async Task InsertAsync<T>(InvocationContext context, IReadOnlyList<T> rows)
        where T : AppEntity, new()
    {
        if (rows.Count == 0)
        {
            return;
        }

        // 直接用连接写不会自动开事务，先开好，与这次调用的其余写入一起提交或回滚
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        await unitOfWork.EnsureTransactionAsync(context.CancellationToken).ConfigureAwait(false);
        foreach (var row in rows)
        {
            row.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        }

        // 分批写，一条语句的参数个数有上限
        foreach (var chunk in rows.Chunk(500))
        {
            await unitOfWork.ConnectionFor(typeof(T)).Insertable(chunk.ToList()).ExecuteCommandAsync(context.CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 一侧的账号（含停用的与成员），按登录名索引
    /// </summary>
    /// <remarks>
    /// 别家来的成员可能与本家账号同名，同名的取先列出的那个
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="side">一侧</param>
    /// <returns>账号，最多 200 个</returns>
    public static async Task<IReadOnlyDictionary<string, UserSummary>> UsersAsync(InvocationContext context, string side)
    {
        var users = await context.Services.GetRequiredService<IUserDirectory>().SearchInSideAsync(side, null, 200, context.CancellationToken).ConfigureAwait(false);
        var byName = new Dictionary<string, UserSummary>(StringComparer.Ordinal);
        foreach (var user in users)
        {
            byName.TryAdd(user.UserName, user);
        }

        return byName;
    }

    /// <summary>
    /// 按目标解析收件人，口径同发布
    /// </summary>
    /// <remarks>
    /// 全部与指定用户直接给出当前一侧此刻正常的账号，角色与部门的候选再经指定用户的来源筛一遍
    /// </remarks>
    /// <param name="context">目标所在一侧的调用</param>
    /// <param name="target">定向方式</param>
    /// <param name="targetIds">目标 ID；面向全员时为空</param>
    /// <returns>收件人的用户 ID</returns>
    public static async Task<IReadOnlyCollection<Guid>> RecipientsAsync(InvocationContext context, NotificationTargetType target, IReadOnlyList<Guid> targetIds)
    {
        var kind = target switch
        {
            NotificationTargetType.Role => RecipientKind.Role,
            NotificationTargetType.Department => RecipientKind.Department,
            NotificationTargetType.User => RecipientKind.User,
            _ => RecipientKind.All,
        };
        var sources = context.Services.GetServices<IRecipientSource>().ToList();
        var filter = sources.FirstOrDefault(static s => s.Kind == RecipientKind.User);
        var source = sources.FirstOrDefault(s => s.Kind == kind);
        // 没装提供这类收件人的包，解析不出人
        if (filter is null || source is null)
        {
            return [];
        }

        var candidates = await source.ResolveAsync(context, targetIds).ConfigureAwait(false);
        // 角色与部门的候选里可能有停用的账号，再过一遍指定用户的来源
        return kind is RecipientKind.User or RecipientKind.All ? candidates : await filter.ResolveAsync(context, candidates).ConfigureAwait(false);
    }

    /// <summary>
    /// 收件人里愿意从这个渠道收这类通知的那些，口径同发布
    /// </summary>
    /// <remarks>
    /// 必读与紧急通知不筛；没装偏好即全部
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">通知</param>
    /// <param name="users">候选收件人</param>
    /// <param name="channel">渠道</param>
    /// <returns>愿意收的人，保持原先的先后</returns>
    public static async Task<IReadOnlyCollection<Guid>> AcceptingAsync(InvocationContext context, SysNotification notification, IReadOnlyCollection<Guid> users, NotificationPreferenceChannel channel)
    {
        var preferences = context.Services.GetServices<INotificationPreferences>().FirstOrDefault();
        // 没装偏好、没有候选、必读或紧急通知，都不看偏好
        if (preferences is null || users.Count == 0 || notification.IsMandatory || notification.NotificationType == NotificationType.Emergency)
        {
            return users;
        }

        // 通知类型归到偏好的类别，安全与待办之外都算公告
        var topic = notification.NotificationType switch
        {
            NotificationType.Security => NotificationPreferenceTopic.Security,
            NotificationType.Todo => NotificationPreferenceTopic.Task,
            _ => NotificationPreferenceTopic.Announcement,
        };
        var accepting = await preferences.AcceptingAsync(users, channel, topic, context.CancellationToken).ConfigureAwait(false);
        return [.. users.Where(accepting.Contains)];
    }

    /// <summary>
    /// 0–99 的固定分桶
    /// </summary>
    /// <param name="first">第一个键（如标题）</param>
    /// <param name="second">第二个键（如登录名）</param>
    /// <returns>同样的两个键总落在同一个桶</returns>
    public static int Bucket(string first, string second)
    {
        // FNV-1a：string.GetHashCode 每个进程都不一样
        var hash = 2166136261u;
        foreach (var c in first + "\n" + second)
        {
            hash = unchecked((hash ^ c) * 16777619u);
        }

        return (int)(hash % 100);
    }

    /// <summary>
    /// 一位收件人的收件箱条目
    /// </summary>
    /// <param name="notification">已发布的通知</param>
    /// <param name="user">收件人</param>
    /// <param name="wanted">指定的状态；空即按发布距今的时长随分桶</param>
    /// <param name="now">此刻</param>
    /// <param name="id">条目 ID</param>
    /// <returns>条目</returns>
    public static SysUserNotification Receipt(SysNotification notification, UserSummary user, DemoReceipt? wanted, DateTimeOffset now, Guid id)
    {
        var published = notification.PublishedAt ?? now;
        var row = new SysUserNotification { Id = id, TenantId = notification.TenantId, NotificationId = notification.Id, UserId = user.Id, CreatedAt = published };
        // 可见期：从发布（定时生效的从生效）起，到过期或此刻为止
        var from = notification.StartsAt is { } starts && starts > published ? starts : published;
        var until = notification.ExpiresAt is { } expires && expires < now ? expires : now.AddMinutes(-1);
        var bucket = Bucket(notification.Title, user.UserName);
        var state = wanted ?? Generic(notification, now - from, bucket);
        // 访客会登录的账号不能被必读与弹窗拦住，一律写成已读并确认
        if ((notification.IsMandatory || notification.IsPopup) && KeyAccounts.Contains(user.UserName))
        {
            state = DemoReceipt.Confirmed;
        }

        // 未读，或可见还不到两分钟（来不及读），就只留条目
        var span = until - from;
        if (state == DemoReceipt.Unread || span <= TimeSpan.FromMinutes(2))
        {
            return row;
        }

        // 多数人在发布后几小时内读到，最晚的拖到三天；落在可见期内
        var window = (int)Math.Min(span.TotalMinutes - 1, 3 * 24 * 60);
        var readAt = from.AddMinutes(1 + (bucket * 97 % window));
        row.Status = UserNotificationStatus.Read;
        row.ReadAt = readAt;
        if (notification.IsPopup)
        {
            row.PopupShownAt = readAt.AddSeconds(-20) < from ? from : readAt.AddSeconds(-20);
        }

        if (notification.NeedConfirm && state == DemoReceipt.Confirmed)
        {
            var confirmed = readAt.AddMinutes(1 + (bucket % 8));
            row.ConfirmedAt = confirmed > until ? until : confirmed;
        }

        row.ModifiedAt = row.ConfirmedAt ?? readAt;
        return row;
    }

    /// <summary>
    /// 没有指定状态的收件人按发布时长推出阅读状态
    /// </summary>
    /// <param name="notification">通知</param>
    /// <param name="age">从可见到此刻的时长</param>
    /// <param name="bucket">收件人的固定分桶（0–99）</param>
    /// <returns>阅读状态</returns>
    private static DemoReceipt Generic(SysNotification notification, TimeSpan age, int bucket)
    {
        // 已读的百分比随时长涨：不到一天 25，满一天 45，满五天 65，满两周 85
        var share = age >= TimeSpan.FromDays(14) ? 85 : age >= TimeSpan.FromDays(5) ? 65 : age >= TimeSpan.FromDays(1) ? 45 : 25;
        if (bucket >= share)
        {
            return DemoReceipt.Unread;
        }

        // 需要确认的，读过的人里约四分之一停在未确认
        return notification.NeedConfirm && bucket % 4 == 3 ? DemoReceipt.Read : DemoReceipt.Confirmed;
    }
}
