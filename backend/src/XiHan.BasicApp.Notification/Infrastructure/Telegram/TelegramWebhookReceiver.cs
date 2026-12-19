// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Webhooks;
using XiHan.Framework.Protocols.Webhooks.Receivers;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// Telegram 的入站 Webhook 接收方
/// </summary>
/// <remarks>
/// 类型 <see cref="Kind"/>，地址 <c>/webhooks/telegram/{机器人名称}</c>，由宿主映射的入站 Webhook 端点收下（不经内核管道），报文先进入站报文存储再核对
/// 验签：平台设置的密钥与请求头 <see cref="SecretHeader"/> 定长比较、区分大小写，没配密钥、缺失或不等即不通过、应答 401
/// 验过的在请求内派发、不调用操作：Update 交给 <see cref="TelegramBotManager"/> 在后台处理，立即应答 200；JSON 坏、机器人没在运行记成处理失败（可在入站报文里重放），照样 200，免得 Telegram 反复重推
/// 业务键是「机器人名称:update_id」；Telegram 按 update_id 去重，重放同一条 Update 在去重时长内不会再处理一次
/// </remarks>
/// <param name="runtime">当前设置与机器人</param>
/// <param name="manager">机器人托管</param>
public sealed class TelegramWebhookReceiver(TelegramRuntime runtime, TelegramBotManager manager) : IWebhookReceiver
{
    /// <summary>
    /// 接收方类型
    /// </summary>
    public const string Kind = "telegram";

    /// <summary>
    /// 密钥请求头
    /// </summary>
    public const string SecretHeader = "X-Telegram-Bot-Api-Secret-Token";

    /// <inheritdoc />
    /// <remarks>
    /// 1 MiB：Update 是不带文件内容的 JSON，远小于此
    /// </remarks>
    public long MaxBodyBytes => 1024 * 1024;

    /// <inheritdoc />
    public WebhookProcessing Processing => WebhookProcessing.Dispatch;

    /// <inheritdoc />
    public ValueTask<Result> VerifyAsync(InboundWebhook webhook, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(webhook);
        var secret = runtime.Settings.SecretToken;
        // fail-closed：没配密钥、没带请求头或对不上，都不通过
        var verified = !string.IsNullOrEmpty(secret) && webhook.Header(SecretHeader).TryGetValue(out var provided) && Matches(provided, secret);
        return ValueTask.FromResult(verified
            ? Result.Success()
            : Result.Failure(Error.Denied(WebhooksErrors.SignatureInvalid, WebhooksMessages.SignatureInvalid, MessageArguments.Of(("kind", webhook.Kind)))));
    }

    /// <inheritdoc />
    public ValueTask<Result<WebhookDispatch>> DispatchAsync(InboundWebhook webhook, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(webhook);
        TelegramUpdate? update;
        try
        {
            using var json = JsonDocument.Parse(webhook.Body);
            update = TelegramUpdate.Parse(json.RootElement);
        }
        catch (JsonException)
        {
            // JSON 坏了与内容不是 Update 一样处理：记成处理失败
            update = null;
        }

        if (update is null)
        {
            return ValueTask.FromResult<Result<WebhookDispatch>>(Error.Validation(NotificationErrors.TelegramUpdateInvalid, NotificationMessages.TelegramUpdateInvalid));
        }

        var name = Uri.UnescapeDataString(webhook.Subpath);
        // 总开关关着或这个机器人没在运行：也记成处理失败，恢复后可以重放
        if (!runtime.IsRunning || runtime.Find(name) is not { } bot)
        {
            return ValueTask.FromResult<Result<WebhookDispatch>>(Error.Unavailable(NotificationErrors.TelegramBotNotRunning, NotificationMessages.TelegramBotNotRunning, MessageArguments.Of(("bot", name))));
        }

        // 放到后台处理、马上应答，不调用任何操作；业务键用来在入站报文里找到这条 Update
        manager.QueueDispatch(bot, update);
        return ValueTask.FromResult(Result.Success(WebhookDispatch.Ignore with { BusinessKey = $"{bot.Name}:{update.UpdateId}" }));
    }

    /// <inheritdoc />
    /// <remarks>
    /// 验签不通过 401，其余一律 200 无体
    /// </remarks>
    public ValueTask WriteAckAsync(HttpResponse response, WebhookAck ack, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(ack);
        response.StatusCode = ack.Verified ? StatusCodes.Status200OK : StatusCodes.Status401Unauthorized;
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 定长比较两个密钥
    /// </summary>
    /// <remarks>
    /// 长度相同时，耗时与内容无关，不能靠计时逐位猜出密钥
    /// </remarks>
    /// <param name="provided">请求头里带的</param>
    /// <param name="expected">设置里配的</param>
    /// <returns>完全一致为真</returns>
    private static bool Matches(string provided, string expected)
    {
        var left = Encoding.UTF8.GetBytes(provided);
        var right = Encoding.UTF8.GetBytes(expected);
        return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
    }
}
