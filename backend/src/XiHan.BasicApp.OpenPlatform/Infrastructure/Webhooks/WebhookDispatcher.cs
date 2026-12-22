// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Webhooks;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Messaging.Abstractions.Envelopes;
using XiHan.Framework.Messaging.Abstractions.Publishing;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;

/// <summary>
/// 出站 Webhook 的入队与排期
/// </summary>
/// <remarks>
/// 投递记录写在当前调用的工作单元里，每次尝试经 <see cref="IMessageScheduler"/> 排一条内部消息（<see cref="DeliverTopic"/>）：有工作单元时进发件箱、随事务提交，提交之后才发出
/// 只匹配调用所在一侧启用中的订阅；公开事件的投递主键由事件 ID 与订阅派生，同一条消息重投时已有的不再写
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
/// <param name="scheduler">延迟消息排期</param>
/// <param name="urls">推送地址的核对</param>
/// <param name="clock">时间源</param>
public sealed class WebhookDispatcher(SqlSugarUnitOfWork unitOfWork, IMessageScheduler scheduler, WebhookUrls urls, TimeProvider clock) : IWebhookDispatcher
{
    /// <summary>
    /// 一次尝试的内部消息主题
    /// </summary>
    /// <remarks>
    /// 数据 <c>{"deliveryId":"…","attempt":n}</c>，竞争消费；尝试次数与投递记录对不上的（重复或过时的消息）直接忽略
    /// </remarks>
    public const string DeliverTopic = "basicapp.openplatform.webhook-delivery";

    /// <summary>
    /// 按主键找月表时前后放宽的余量
    /// </summary>
    /// <remarks>
    /// 库的时间精度不到毫秒时（如 MySQL 的秒级 datetime 会四舍五入），存下的值与主键里的毫秒时间戳差不过一秒
    /// </remarks>
    public static readonly TimeSpan Slack = TimeSpan.FromSeconds(1);

    private const int PageSize = 500;

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<Guid>>> EnqueueAsync(InvocationContext context, WebhookOwner owner, string eventType, JsonElement payload, Uri? urlOverride = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(owner);
        // 订阅只能选公开事件，别的类型发出去也没人收，直接拒绝
        if (PublicEvents.Find(eventType) is null)
        {
            return Error.Validation(OpenPlatformErrors.WebhookEventTypeUnsupported, OpenPlatformMessages.WebhookEventTypeUnsupported, MessageArguments.Of(("value", eventType)));
        }

        string? target = null;
        // 临时改投的地址与订阅地址过同一道核对
        if (urlOverride is not null)
        {
            var checkedUrl = urls.Check(urlOverride.OriginalString);
            if (!checkedUrl.TryGetValue(out var uri))
            {
                return checkedUrl.Error!;
            }

            target = uri.AbsoluteUri;
        }

        var subscriptions = await MatchAsync(context, eventType, owner.UserId).ConfigureAwait(false);
        // 没人订阅就没有投递，不算失败
        if (subscriptions.Count == 0)
        {
            return Result.Success<IReadOnlyList<Guid>>([]);
        }

        // 时刻截到毫秒，入队时间才与主键里的时间戳一致，日后按主键找得到月表
        var now = Truncate(clock.GetUtcNow());
        var eventId = WebhookProtocol.IdAt(now).ToString("D");
        var body = WebhookProtocol.Envelope(eventId, eventType, now, Encoding.UTF8.GetBytes(payload.GetRawText()));
        // 每个订阅一条投递，同一次入队的共用事件 ID 与请求体
        var rows = subscriptions.Select(s => NewDelivery(s, WebhookProtocol.IdAt(now), now, eventId, eventType, body, null, target ?? s.Url)).ToList();
        var written = await WriteAsync(rows, context.CancellationToken).ConfigureAwait(false);
        return written.IsFailure ? written.Error! : Result.Success<IReadOnlyList<Guid>>([.. rows.Select(static r => r.Id)]);
    }

    /// <summary>
    /// 为一个公开事件给本侧订阅了它的订阅入队
    /// </summary>
    /// <param name="context">投递这条消息的调用</param>
    /// <param name="eventType">事件类型（主题）</param>
    /// <param name="envelope">消息信封</param>
    /// <returns>结果</returns>
    public async ValueTask<Result> RelayAsync(InvocationContext context, string eventType, MessageEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(envelope);
        var subscriptions = await MatchAsync(context, eventType, null).ConfigureAwait(false);
        if (subscriptions.Count == 0)
        {
            return Result.Success();
        }

        // 主键里的时刻取事件的发生时间：重投时算出同样的主键、落在同一张月表
        var occurredAt = Truncate(envelope.Time ?? clock.GetUtcNow());
        var body = WebhookProtocol.Envelope(envelope.Id, eventType, occurredAt, envelope.Data.Span);
        var businessKey = Texts.Clip(envelope.Subject, 128);
        var rows = subscriptions.Select(s => NewDelivery(s, WebhookProtocol.IdAt(occurredAt, $"{envelope.Id}\n{s.Id:N}"), occurredAt, envelope.Id, eventType, body, businessKey, s.Url)).ToList();
        // 主键是派生的，先按主键查一遍：这条消息重投时已经写过的不再写
        var candidates = rows.Select(static r => r.Id).ToList();
        var existing = await ClientOf<SysWebhookDelivery>().Queryable<SysWebhookDelivery>()
            .Where(d => candidates.Contains(d.Id))
            .SplitTable(occurredAt.UtcDateTime - Slack, occurredAt.UtcDateTime + Slack)
            .Select(d => d.Id)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        rows.RemoveAll(r => existing.Contains(r.Id));
        return rows.Count == 0 ? Result.Success() : await WriteAsync(rows, context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 批量重推
    /// </summary>
    /// <remarks>
    /// 每一项另起一条新的投递（同一个事件 ID、同一个目标地址、同一份请求体），立即排期；还在等待的、订阅已删除或没启用的逐项失败
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="deliveryIds">投递 ID</param>
    /// <returns>逐项结果，成功项是原来的投递 ID</returns>
    public async ValueTask<Result<BatchResult>> RedeliverAsync(InvocationContext context, IReadOnlyList<Guid> deliveryIds)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(deliveryIds);
        var side = SideRows.SideOf(context);
        var keys = deliveryIds.Distinct().ToList();
        // 别的侧的投递当作不存在，不透露它在
        var found = (await FindManyAsync(keys, context.CancellationToken).ConfigureAwait(false))
            .Where(d => string.Equals(d.OwnerTenantId, side, StringComparison.Ordinal))
            .ToDictionary(static d => d.Id);
        var subscriptionIds = found.Values.Select(static d => d.SubscriptionId).Distinct().ToList();
        var subscriptions = (await (await TenantScopedQuery.ForAsync<SysWebhookSubscription>(context).ConfigureAwait(false))
            .Where(s => subscriptionIds.Contains(s.Id))
            .ToListAsync(context.CancellationToken).ConfigureAwait(false))
            .ToDictionary(static s => s.Id);

        var now = Truncate(clock.GetUtcNow());
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        var rows = new List<SysWebhookDelivery>();
        // 逐项判定：不存在、还在等待、订阅已删除、订阅没启用的记成失败，其余另起一条新投递
        foreach (var id in keys)
        {
            if (!found.TryGetValue(id, out var original))
            {
                failed.Add(BatchFailure.From(id, NotFound(id)));
            }
            else if (original.Status == WebhookDeliveryStatus.Pending)
            {
                failed.Add(BatchFailure.From(id, Error.Conflict(OpenPlatformErrors.WebhookDeliveryPending, OpenPlatformMessages.WebhookDeliveryPending)));
            }
            else if (!subscriptions.TryGetValue(original.SubscriptionId, out var subscription))
            {
                failed.Add(BatchFailure.From(id, WebhookSubscriptionService.NotFound(original.SubscriptionId)));
            }
            else if (subscription.Status != WebhookSubscriptionStatus.Enabled)
            {
                failed.Add(BatchFailure.From(id, Error.Conflict(OpenPlatformErrors.WebhookSubscriptionNotEnabled, OpenPlatformMessages.WebhookSubscriptionNotEnabled, MessageArguments.Of(("name", subscription.Name)))));
            }
            else
            {
                // 事件、请求体与地址照原来那条，主键与入队时间是新的，并记下重推自哪条
                var row = NewDelivery(subscription, WebhookProtocol.IdAt(now), now, original.EventId, original.EventType, original.Payload, original.BusinessKey, original.TargetUrl);
                row.RedeliveryOf = original.Id;
                rows.Add(row);
                succeeded.Add(id);
            }
        }

        // 判定完一次写入；写入或排期失败则整次失败，不给部分成功
        if (rows.Count > 0)
        {
            var written = await WriteAsync(rows, context.CancellationToken).ConfigureAwait(false);
            if (written.IsFailure)
            {
                return written.Error!;
            }
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 排期一次尝试
    /// </summary>
    /// <param name="deliveryId">投递 ID</param>
    /// <param name="attempt">第几次尝试（从 1 起）</param>
    /// <param name="notBefore">最早的时刻</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public async ValueTask<Result> ScheduleAsync(Guid deliveryId, int attempt, DateTimeOffset notBefore, CancellationToken cancellationToken)
    {
        var results = await scheduler.ScheduleManyAsync(DeliverTopic, [Message(deliveryId, attempt, notBefore)], cancellationToken).ConfigureAwait(false);
        return results[0];
    }

    /// <summary>
    /// 按主键取一批投递
    /// </summary>
    /// <remarks>
    /// 主键里带着入队时刻，只查涉及的月表；不是 v7 的主键查全部月表
    /// </remarks>
    /// <param name="deliveryIds">投递主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>找到的投递，两侧的都在内；找不到的不在结果里</returns>
    public async Task<List<SysWebhookDelivery>> FindManyAsync(IReadOnlyCollection<Guid> deliveryIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(deliveryIds);
        var client = ClientOf<SysWebhookDelivery>();
        var found = new List<SysWebhookDelivery>();
        // 主键带着入队时刻的，只扫那一段的月表
        var timed = deliveryIds.Where(static k => WebhookProtocol.TimeOf(k) is not null).ToList();
        if (timed.Count > 0)
        {
            var times = timed.Select(static k => WebhookProtocol.TimeOf(k)!.Value).ToList();
            found.AddRange(await client.Queryable<SysWebhookDelivery>().Where(d => timed.Contains(d.Id)).SplitTable(times.Min() - Slack, times.Max() + Slack).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        // 主键里没有时刻的，只好扫全部月表
        var untimed = deliveryIds.Where(static k => WebhookProtocol.TimeOf(k) is null).ToList();
        if (untimed.Count > 0)
        {
            found.AddRange(await client.Queryable<SysWebhookDelivery>().Where(d => untimed.Contains(d.Id)).SplitTable().ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        return found;
    }

    /// <summary>
    /// 抢占一条投递的回写，同时只有一方抢得到
    /// </summary>
    /// <remarks>
    /// 按读到的并发戳换上新戳：行还是读到时的样子才换得成，换成后行锁持有到事务结束，别处的抢占等到提交再比对
    /// 抢到之后才能动与这次结果有关的数据（投递、订阅的连续失败、下一次排期）
    /// </remarks>
    /// <param name="row">投递行，抢到时并发戳换成新的</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>抢到为真；读取之后被别处改过或已清理为假</returns>
    public async Task<bool> TryClaimAsync(SysWebhookDelivery row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var client = ClientOf<SysWebhookDelivery>();
        var id = row.Id;
        var read = row.ConcurrencyStamp;
        var stamp = Guid.NewGuid().ToString("N");
        var claimed = await client.Updateable<SysWebhookDelivery>()
            .AS(client.SplitHelper(row).GetTableName())
            .SetColumns(d => d.ConcurrencyStamp == stamp)
            .Where(d => d.Id == id && d.ConcurrencyStamp == read)
            .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        if (claimed == 0)
        {
            return false;
        }

        row.ConcurrencyStamp = stamp;
        return true;
    }

    /// <summary>
    /// 回写一条投递（所在的月表由入队时间定）
    /// </summary>
    /// <remarks>
    /// 整行写入、不再比对并发戳：只能写同一个事务里经 <see cref="TryClaimAsync"/> 抢到的行
    /// </remarks>
    /// <param name="row">抢到的投递行</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task UpdateAsync(SysWebhookDelivery row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        var client = ClientOf<SysWebhookDelivery>();
        await client.Updateable(row).AS(client.SplitHelper(row).GetTableName()).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 投递不存在
    /// </summary>
    /// <param name="id">投递 ID</param>
    /// <returns><c>OPENPLATFORM_NOTFOUND_006</c></returns>
    public static Error NotFound(Guid id)
        => Error.NotFound(OpenPlatformErrors.WebhookDeliveryNotFound, OpenPlatformMessages.WebhookDeliveryNotFound, MessageArguments.Of(("id", id)));

    /// <summary>
    /// 本侧启用中、订阅了这个事件的订阅
    /// </summary>
    /// <remarks>
    /// 事件类型先按包含粗筛、再逐个核对（存的是空格分隔的主题）；按主键分页读完
    /// </remarks>
    /// <param name="context">调用上下文，决定看哪一侧</param>
    /// <param name="eventType">事件类型（主题）</param>
    /// <param name="userId">只看这个账号的订阅；为空即本侧全部</param>
    /// <returns>匹配的订阅，没有为空集合</returns>
    private static async Task<List<SysWebhookSubscription>> MatchAsync(InvocationContext context, string eventType, Guid? userId)
    {
        var side = SideRows.SideOf(context);
        var matched = new List<SysWebhookSubscription>();
        for (var page = 1; ; page++)
        {
            var query = (await TenantScopedQuery.ForAsync<SysWebhookSubscription>(context).ConfigureAwait(false))
                .Where(s => s.OwnerTenantId == side && s.Status == WebhookSubscriptionStatus.Enabled && s.EventTypes.Contains(eventType));
            if (userId is { } owner)
            {
                query = query.Where(s => s.UserId == owner);
            }

            var rows = await query.OrderBy(s => s.Id).ToPageListAsync(page, PageSize, context.CancellationToken).ConfigureAwait(false);
            // 库里按包含只能粗筛，主题恰好是另一个主题的一部分时在这里剔掉
            matched.AddRange(rows.Where(s => WebhookSubscriptionService.EventTypesOf(s).Contains(eventType, StringComparer.Ordinal)));
            if (rows.Count < PageSize)
            {
                return matched;
            }
        }
    }

    /// <summary>
    /// 写下投递并为每一条排期首次尝试
    /// </summary>
    /// <param name="rows">待写入的投递</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪条排期失败就返回那个失败</returns>
    private async Task<Result> WriteAsync(List<SysWebhookDelivery> rows, CancellationToken cancellationToken)
    {
        // 投递记录与排期消息在同一个事务里：提交之后消息才发出，轮到它时一定查得到记录
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        await ClientOf<SysWebhookDelivery>().Insertable(rows).SplitTable().ExecuteCommandAsync().ConfigureAwait(false);
        var results = await scheduler.ScheduleManyAsync(DeliverTopic, [.. rows.Select(r => Message(r.Id, 1, r.NextAt!.Value))], cancellationToken).ConfigureAwait(false);
        foreach (var result in results)
        {
            if (result.IsFailure)
            {
                return result;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 拼出一条等待首次尝试的投递
    /// </summary>
    /// <param name="subscription">订阅</param>
    /// <param name="id">投递主键，里面带着入队时刻</param>
    /// <param name="at">入队时间，也是首次尝试的时间</param>
    /// <param name="eventId">事件 ID</param>
    /// <param name="eventType">事件类型（主题）</param>
    /// <param name="body">请求体（事件信封）</param>
    /// <param name="businessKey">业务键；没有为空</param>
    /// <param name="targetUrl">推送地址</param>
    /// <returns>还没写库的投递</returns>
    private static SysWebhookDelivery NewDelivery(SysWebhookSubscription subscription, Guid id, DateTimeOffset at, string eventId, string eventType, string body, string? businessKey, string targetUrl) => new()
    {
        Id = id,
        ConcurrencyStamp = Guid.NewGuid().ToString("N"),
        OwnerTenantId = subscription.OwnerTenantId,
        SubscriptionId = subscription.Id,
        EventId = Texts.Clip(eventId, 128)!,
        EventType = eventType,
        TargetUrl = targetUrl,
        Payload = body,
        BusinessKey = businessKey,
        Status = WebhookDeliveryStatus.Pending,
        NextAt = at,
        CreatedAt = WebhookProtocol.TimeOf(id) ?? at.UtcDateTime,
    };

    /// <summary>
    /// 拼出一次尝试的内部消息
    /// </summary>
    /// <param name="deliveryId">投递 ID</param>
    /// <param name="attempt">第几次尝试（从 1 起）</param>
    /// <param name="notBefore">最早什么时候发出</param>
    /// <returns>待排期的消息</returns>
    private static ScheduledMessage Message(Guid deliveryId, int attempt, DateTimeOffset notBefore)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("deliveryId", deliveryId.ToString("N"));
            writer.WriteNumber("attempt", attempt);
            writer.WriteEndObject();
        }

        // 消息 ID 由投递与第几次尝试拼成，同一次尝试排多少遍都是同一个 ID
        var envelope = new MessageEnvelope
        {
            Id = string.Create(CultureInfo.InvariantCulture, $"{deliveryId:N}.{attempt}"),
            Source = "/openplatform/webhooks",
            Type = DeliverTopic,
            Subject = deliveryId.ToString("D"),
            Data = buffer.WrittenMemory.ToArray(),
        };
        return new ScheduledMessage(envelope, notBefore);
    }

    /// <summary>
    /// 截到毫秒：与 UUID v7 的时间戳同一精度
    /// </summary>
    /// <param name="value">时刻</param>
    /// <returns>截断后的时刻</returns>
    private static DateTimeOffset Truncate(DateTimeOffset value) => DateTimeOffset.FromUnixTimeMilliseconds(value.ToUnixTimeMilliseconds());

    /// <summary>
    /// 实体所在的连接
    /// </summary>
    /// <returns>连接</returns>
    private ISqlSugarClient ClientOf<TEntity>() => unitOfWork.ConnectionFor(typeof(TEntity));

    /// <summary>
    /// 读一条尝试消息
    /// </summary>
    /// <remarks>
    /// 消息只由本类写出，格式不对是缺陷：抛出，投递失败由代理重试直至死信
    /// </remarks>
    /// <param name="data">消息数据（JSON）</param>
    /// <returns>投递 ID 与第几次尝试</returns>
    /// <exception cref="InvalidOperationException">格式不对</exception>
    public static (Guid DeliveryId, int Attempt) ReadMessage(ReadOnlyMemory<byte> data)
    {
        using var document = JsonDocument.Parse(data);
        var root = document.RootElement;
        return root.TryGetProperty("deliveryId", out var id) && Guid.TryParseExact(id.GetString(), "N", out var deliveryId)
            && root.TryGetProperty("attempt", out var attempt) && attempt.TryGetInt32(out var number) && number > 0
            ? (deliveryId, number)
            : throw new InvalidOperationException($"The webhook delivery message '{Encoding.UTF8.GetString(data.Span)}' is malformed.");
    }
}
