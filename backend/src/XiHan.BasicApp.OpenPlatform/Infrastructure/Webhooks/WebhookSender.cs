// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;

/// <summary>
/// 出站 Webhook 的一次尝试
/// </summary>
/// <remarks>
/// 读投递与订阅、签名发出、判定结果、回写投递并按退避节奏排下一次；订阅轮到时已停用或删除即取消这条投递
/// 同一次尝试的消息重投时可能两处同时执行：先抢到回写的那次算数，另一次的结果不记，订阅的连续失败、通知与排期也都不动
/// 成功：响应 2xx，订阅配了约定文本的还要响应体包含它；其余（非 2xx、没有约定文本、超时、连不上、被出站策略拦下）都是失败，每次失败订阅的连续失败加一，成功清零
/// 连续失败达到阈值即自动停用订阅（这条投递不再重试）并给所属账号发一条站内通知；发通知失败只记日志
/// 请求在读库之后、写库之前发出：SQLite 上不会在等对方响应时占着写锁
/// </remarks>
/// <param name="dispatcher">入队与排期</param>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
/// <param name="clients">具名 HttpClient 工厂</param>
/// <param name="secrets">解开签名密钥</param>
/// <param name="options">出站 Webhook 的配置</param>
/// <param name="deliveries">站内投递（Notification 实现）</param>
/// <param name="locales">用户的界面语言</param>
/// <param name="localizer">消息本地化</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed partial class WebhookSender(
    WebhookDispatcher dispatcher,
    SqlSugarUnitOfWork unitOfWork,
    IHttpClientFactory clients,
    ISecretProtector secrets,
    OutboundWebhookOptions options,
    IEnumerable<IInboxDelivery> deliveries,
    IUserLocales locales,
    IMessageLocalizer localizer,
    TimeProvider clock,
    ILogger<WebhookSender> logger)
{
    /// <summary>
    /// 具名 HttpClient
    /// </summary>
    /// <remarks>
    /// 连接过出站地址策略、不跟重定向，挂出站调用日志
    /// </remarks>
    public const string HttpClientName = "openplatform.webhooks";

    /// <summary>
    /// 自动停用通知的业务类型
    /// </summary>
    public const string AutoDisabledBusinessType = "openplatform.webhook-auto-disabled";

    /// <summary>
    /// 自动停用通知点开去的地方
    /// </summary>
    public const string NoticeLink = "/profile?tab=webhooks";

    /// <summary>
    /// 存下的响应体字符上限
    /// </summary>
    public const int MaxResponseChars = 2000;

    /// <summary>
    /// 为判定约定文本读响应体的字节上限
    /// </summary>
    private const int MaxReadBytes = 64 * 1024;

    /// <summary>
    /// 尝试一次
    /// </summary>
    /// <param name="deliveryId">投递 ID</param>
    /// <param name="attempt">第几次尝试</param>
    /// <param name="context">投递这条消息的调用</param>
    /// <returns>结果：写库或排期失败即失败，由代理重试这条消息</returns>
    public async ValueTask<Result> AttemptAsync(Guid deliveryId, int attempt, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var found = await dispatcher.FindManyAsync([deliveryId], cancellationToken).ConfigureAwait(false);
        // 找不到（已清理）、已有结论或尝试次数对不上（重复或过时的消息）的不再发
        if (found.Count == 0 || found[0].Status != WebhookDeliveryStatus.Pending || found[0].Attempts + 1 != attempt)
        {
            return Result.Success();
        }

        var row = found[0];
        var client = unitOfWork.ConnectionFor(typeof(SysWebhookSubscription));
        var subscriptionId = row.SubscriptionId;
        var subscriptions = await client.Queryable<SysWebhookSubscription>().Where(s => s.Id == subscriptionId).Take(1).ToListAsync(cancellationToken).ConfigureAwait(false);
        // 排队期间订阅被删除或停用（含自动停用）：这条投递转 Canceled，不发也不再排期
        if (subscriptions.Count == 0 || subscriptions[0].IsDeleted || subscriptions[0].Status != WebhookSubscriptionStatus.Enabled)
        {
            // 同一次尝试在别处已经记下结果，不再改成取消
            if (!await dispatcher.TryClaimAsync(row, cancellationToken).ConfigureAwait(false))
            {
                LogSuperseded(logger, deliveryId, attempt);
                return Result.Success();
            }

            row.Status = WebhookDeliveryStatus.Canceled;
            row.NextAt = null;
            await dispatcher.UpdateAsync(row, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var subscription = subscriptions[0];
        var now = clock.GetUtcNow();
        // 签名密钥解不开就签不了名，不发请求，直接算这次失败
        var outcome = secrets.TryUnprotect(WebhookSubscriptionService.SecretPurpose, subscription.SigningSecret, out var secret)
            ? await SendAsync(row, secret, subscription.SuccessText, now, cancellationToken).ConfigureAwait(false)
            : new Outcome(WebhookDeliveryFailure.Secret, null, null, null, "The signing secret could not be unprotected.");
        if (outcome.Failure == WebhookDeliveryFailure.Secret)
        {
            LogSecretUnreadable(logger, subscription.Id);
        }

        // 等应答期间同一次尝试在别处已经记下结果：这次的作废。要先抢到再写别的，免得连续失败多计、重复通知或多排一次
        if (!await dispatcher.TryClaimAsync(row, cancellationToken).ConfigureAwait(false))
        {
            LogSuperseded(logger, deliveryId, attempt);
            return Result.Success();
        }

        // 不论成败，这次尝试的结果都记到投递上
        row.Attempts = attempt;
        row.LastAttemptAt = now;
        row.ResponseStatus = outcome.Status;
        row.ElapsedMs = outcome.ElapsedMs;
        row.ResponseBody = outcome.Body;
        row.Failure = outcome.Failure;
        row.ErrorMessage = Texts.Clip(outcome.Error, 1024);
        // 成功：转 Succeeded，到此结束，订阅的连续失败清零
        if (outcome.Failure is null)
        {
            row.Status = WebhookDeliveryStatus.Succeeded;
            row.NextAt = null;
            await ResetFailuresAsync(subscription.Id, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            // 失败：订阅的连续失败加一，到了阈值就自动停用并通知所属账号
            var disabled = await CountFailureAsync(subscription, now, cancellationToken).ConfigureAwait(false);
            if (disabled)
            {
                await NotifyAutoDisabledAsync(subscription, context).ConfigureAwait(false);
            }

            // 还有重试次数：保持 Pending，按退避间隔排下一次；订阅刚停用或次数用完：转 Failed，不再试
            if (!disabled && attempt <= options.RetryDelays.Count)
            {
                row.Status = WebhookDeliveryStatus.Pending;
                row.NextAt = now + options.RetryDelays[attempt - 1];
                var scheduled = await dispatcher.ScheduleAsync(row.Id, attempt + 1, row.NextAt.Value, cancellationToken).ConfigureAwait(false);
                if (scheduled.IsFailure)
                {
                    return scheduled;
                }
            }
            else
            {
                row.Status = WebhookDeliveryStatus.Failed;
                row.NextAt = null;
            }
        }

        await dispatcher.UpdateAsync(row, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 签名并发出，判定结果
    /// </summary>
    /// <remarks>
    /// 超时管到读完响应体：对方迟迟不发完响应体也按超时算，不拖住这次投递
    /// </remarks>
    /// <param name="row">投递，请求体与地址取自它</param>
    /// <param name="secret">签名密钥明文</param>
    /// <param name="successText">成功判定的约定文本；为空即只看状态码</param>
    /// <param name="now">发出的时刻，签名带的时间戳取它</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>这次尝试的结果</returns>
    private async Task<Outcome> SendAsync(SysWebhookDelivery row, string secret, string? successText, DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Timeout);
        var body = Encoding.UTF8.GetBytes(row.Payload);
        var timestamp = now.ToUnixTimeSeconds();
        using var request = new HttpRequestMessage(HttpMethod.Post, row.TargetUrl) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        request.Headers.Add(WebhookProtocol.TimestampHeader, timestamp.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(WebhookProtocol.SignatureHeader, WebhookProtocol.Sign(secret, timestamp, body));
        request.Headers.Add(WebhookProtocol.EventIdHeader, row.EventId);
        request.Headers.Add(WebhookProtocol.EventTypeHeader, row.EventType);
        request.Headers.Add(WebhookProtocol.DeliveryIdHeader, row.Id.ToString("D"));

        // 出站调用日志按业务键归到这条投递
        using var activity = new Activity("openplatform.webhook-delivery").Start();
        activity.SetBaggage(OutboundCalls.BusinessKeyBaggage, row.BusinessKey ?? row.EventId);
        var watch = Stopwatch.StartNew();
        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            var text = await ReadAsync(response.Content, timeout.Token).ConfigureAwait(false);
            var elapsed = (int)watch.ElapsedMilliseconds;
            var status = (int)response.StatusCode;
            var clipped = Texts.Clip(text, MaxResponseChars);
            // 先看状态码是不是 2xx，再看响应里有没有约定文本
            WebhookDeliveryFailure? failure = status is < 200 or > 299 ? WebhookDeliveryFailure.Status
                : successText is not null && !text.Contains(successText, StringComparison.Ordinal) ? WebhookDeliveryFailure.Text
                : null;
            return new Outcome(failure, status, elapsed, clipped, null);
        }
        catch (HttpRequestException exception) when (Denied(exception))
        {
            // 没拿到响应的分三种记下：被出站策略拦下、连不上、超时；本次调用自己被取消的照常往外抛
            return new Outcome(WebhookDeliveryFailure.Blocked, null, (int)watch.ElapsedMilliseconds, null, exception.Message);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            // 响应头到了之后、响应体读到一半断开的，抛的是 IOException
            return new Outcome(WebhookDeliveryFailure.Network, null, (int)watch.ElapsedMilliseconds, null, exception.Message);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new Outcome(WebhookDeliveryFailure.Timeout, null, (int)watch.ElapsedMilliseconds, null, exception.Message);
        }
    }

    /// <summary>
    /// 成功：连续失败清零
    /// </summary>
    /// <remarks>
    /// 只在不为零时写，平常的成功不碰订阅行
    /// </remarks>
    /// <param name="subscriptionId">订阅 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task ResetFailuresAsync(Guid subscriptionId, CancellationToken cancellationToken)
    {
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var stamp = Guid.NewGuid().ToString("N");
        await unitOfWork.ConnectionFor(typeof(SysWebhookSubscription)).Updateable<SysWebhookSubscription>()
            .SetColumns(s => s.ConsecutiveFailures == 0)
            .SetColumns(s => s.ConcurrencyStamp == stamp)
            .Where(s => s.Id == subscriptionId && s.ConsecutiveFailures > 0)
            .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 失败：连续失败加一，达到阈值即自动停用
    /// </summary>
    /// <param name="subscription">订阅，阈值取自它</param>
    /// <param name="now">此刻，自动停用时记为停用时间</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>这一次让订阅自动停用了即真</returns>
    private async Task<bool> CountFailureAsync(SysWebhookSubscription subscription, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var client = unitOfWork.ConnectionFor(typeof(SysWebhookSubscription));
        var id = subscription.Id;
        var stamp = Guid.NewGuid().ToString("N");
        // 在库里直接加一，几条投递同时失败也不会互相盖掉；加完读回最新值再与阈值比
        await client.Updateable<SysWebhookSubscription>()
            .SetColumns(s => s.ConsecutiveFailures == s.ConsecutiveFailures + 1)
            .SetColumns(s => s.ConcurrencyStamp == stamp)
            .Where(s => s.Id == id)
            .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        var counts = await client.Queryable<SysWebhookSubscription>().Where(s => s.Id == id).Select(s => s.ConsecutiveFailures).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (counts.Count == 0 || counts[0] < subscription.FailureThreshold)
        {
            return false;
        }

        // 只有把 Enabled 改成 AutoDisabled 的那一次算数，同时越过阈值的几条投递只有一条发通知
        var disabled = await client.Updateable<SysWebhookSubscription>()
            .SetColumns(s => s.Status == WebhookSubscriptionStatus.AutoDisabled)
            .SetColumns(s => s.AutoDisabledAt == now)
            .Where(s => s.Id == id && s.Status == WebhookSubscriptionStatus.Enabled)
            .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        if (disabled > 0)
        {
            LogAutoDisabled(logger, id, counts[0]);
        }

        return disabled > 0;
    }

    /// <summary>
    /// 给所属账号发一条站内通知
    /// </summary>
    /// <remarks>
    /// 投在这次调用所在的一侧（尝试消息排期时带着订阅那一侧的租户），文案按收件人的界面语言
    /// </remarks>
    /// <param name="subscription">刚被自动停用的订阅</param>
    /// <param name="context">投递这条消息的调用</param>
    private async Task NotifyAutoDisabledAsync(SysWebhookSubscription subscription, InvocationContext context)
    {
        // 没装站内通知，不发
        if (!deliveries.Any())
        {
            return;
        }

        // 收件人存过界面语言就用它，没存过取这次调用的区域
        var preferred = await locales.PreferredAsync([subscription.UserId], context.CancellationToken).ConfigureAwait(false);
        var locale = preferred.TryGetValue(subscription.UserId, out var stored) ? localizer.Options.Negotiate([stored]) : localizer.Options.Resolve(context);
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["name"] = subscription.Name,
            ["url"] = subscription.Url,
            ["count"] = subscription.FailureThreshold,
        };
        var message = new InboxMessage(
            [subscription.UserId],
            Render(locale, OpenPlatformMessages.WebhookAutoDisabledTitle, arguments),
            Render(locale, OpenPlatformMessages.WebhookAutoDisabledContent, arguments),
            NoticeLink,
            AutoDisabledBusinessType,
            subscription.Id.ToString("D"));
        foreach (var delivery in deliveries)
        {
            var delivered = await delivery.DeliverAsync(context, message).ConfigureAwait(false);
            // 通知没发出去不影响停用，只记日志
            if (delivered.IsFailure)
            {
                LogNotDelivered(logger, subscription.Id, delivered.Error!.Code);
            }
        }
    }

    /// <summary>
    /// 按区域取通知的文案
    /// </summary>
    /// <remarks>
    /// 键都在 10 种区域里，取不到是缺陷，直接抛出
    /// </remarks>
    /// <param name="locale">区域</param>
    /// <param name="key">消息键</param>
    /// <param name="arguments">消息参数</param>
    /// <returns>文案</returns>
    private string Render(string locale, string key, IReadOnlyDictionary<string, object?> arguments)
        => localizer.Resolve(key, locale, arguments).TryGetValue(out var text)
            ? text.Text
            : throw new InvalidOperationException($"OpenPlatform text '{key}' is missing for locale '{locale}'.");

    /// <summary>
    /// 读响应体（至多 <see cref="MaxReadBytes"/> 字节，按 UTF-8）
    /// </summary>
    /// <param name="content">响应内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应体文本；超出上限的部分没有读</returns>
    private static async Task<string> ReadAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new byte[MaxReadBytes];
        var read = 0;
        // 一次读取不一定读满，读到上限或对方发完为止
        while (read < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken).ConfigureAwait(false);
            if (count == 0)
            {
                break;
            }

            read += count;
        }

        return Encoding.UTF8.GetString(buffer, 0, read);
    }

    /// <summary>
    /// 是否被出站地址策略拦下
    /// </summary>
    /// <param name="exception">发送时的异常</param>
    /// <returns>被策略拦下为真</returns>
    private static bool Denied(Exception exception)
    {
        // 拒绝是在连接回调里抛的，外面包着 HttpClient 的异常，逐层往里找
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is OutboundAddressDeniedException)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 记错误：签名密钥解不开，重置之前都投不出去
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="subscriptionId">订阅 ID</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "The signing secret of webhook subscription {SubscriptionId} could not be unprotected; its deliveries fail until the secret is reset.")]
    private static partial void LogSecretUnreadable(ILogger logger, Guid subscriptionId);

    /// <summary>
    /// 记警告：订阅因连续失败自动停用
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="subscriptionId">订阅 ID</param>
    /// <param name="failures">连续失败的次数</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Webhook subscription {SubscriptionId} was disabled after {Failures} consecutive failures.")]
    private static partial void LogAutoDisabled(ILogger logger, Guid subscriptionId, int failures);

    /// <summary>
    /// 记警告：自动停用的通知没发出去
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="subscriptionId">订阅 ID</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "The auto-disable notice of webhook subscription {SubscriptionId} was not delivered ({Code}).")]
    private static partial void LogNotDelivered(ILogger logger, Guid subscriptionId, string code);

    /// <summary>
    /// 记信息：同一次尝试已在别处记下结果
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="deliveryId">投递 ID</param>
    /// <param name="attempt">第几次尝试</param>
    [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Attempt {Attempt} of webhook delivery {DeliveryId} was already recorded elsewhere; this result is discarded.")]
    private static partial void LogSuperseded(ILogger logger, Guid deliveryId, int attempt);

    /// <summary>
    /// 一次尝试的结果
    /// </summary>
    /// <param name="Failure">失败原因；成功为空</param>
    /// <param name="Status">响应状态码</param>
    /// <param name="ElapsedMs">耗时（毫秒）</param>
    /// <param name="Body">响应体（截断）</param>
    /// <param name="Error">异常信息</param>
    private sealed record Outcome(WebhookDeliveryFailure? Failure, int? Status, int? ElapsedMs, string? Body, string? Error);
}
