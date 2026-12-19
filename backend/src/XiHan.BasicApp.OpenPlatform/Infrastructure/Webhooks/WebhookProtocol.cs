// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;

/// <summary>
/// 出站 Webhook 的报文与签名
/// </summary>
/// <remarks>
/// 请求体是事件信封 <c>{"id","type","time","data"}</c>（UTF-8 JSON），<c>POST</c> 到订阅的地址
/// 签名与开放接口同一套写法：<c>X-Timestamp</c> 是发出时的 Unix 秒，<c>X-Signature</c> 是用订阅密钥（UTF-8）对「时间戳 \n 请求体」做 HMAC-SHA256 的小写十六进制；接收方核对时间戳在时间窗内、签名恒定时间比较，按 <c>X-Event-Id</c> 去重
/// </remarks>
public static class WebhookProtocol
{
    /// <summary>
    /// Unix 秒
    /// </summary>
    public const string TimestampHeader = "X-Timestamp";

    /// <summary>
    /// 签名
    /// </summary>
    public const string SignatureHeader = "X-Signature";

    /// <summary>
    /// 事件 ID
    /// </summary>
    public const string EventIdHeader = "X-Event-Id";

    /// <summary>
    /// 事件类型
    /// </summary>
    public const string EventTypeHeader = "X-Event-Type";

    /// <summary>
    /// 投递 ID
    /// </summary>
    public const string DeliveryIdHeader = "X-Delivery-Id";

    /// <summary>
    /// 签名：「时间戳 \n 请求体」的 HMAC-SHA256（小写十六进制）
    /// </summary>
    /// <param name="secret">订阅密钥</param>
    /// <param name="timestamp">Unix 秒</param>
    /// <param name="body">请求体（UTF-8）</param>
    /// <returns>签名</returns>
    public static string Sign(string secret, long timestamp, ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(secret);
        var prefix = Encoding.UTF8.GetBytes(timestamp.ToString(CultureInfo.InvariantCulture) + "\n");
        var data = new byte[prefix.Length + body.Length];
        prefix.CopyTo(data, 0);
        body.CopyTo(data.AsSpan(prefix.Length));
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), data));
    }

    /// <summary>
    /// 新的签名密钥：256 位随机数的十六进制
    /// </summary>
    /// <returns>密钥明文</returns>
    public static string NewSecret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// 事件信封
    /// </summary>
    /// <param name="eventId">事件 ID</param>
    /// <param name="eventType">事件类型</param>
    /// <param name="occurredAt">发生时间</param>
    /// <param name="data">事件数据（JSON）</param>
    /// <returns>请求体（UTF-8 JSON 文本）</returns>
    public static string Envelope(string eventId, string eventType, DateTimeOffset occurredAt, ReadOnlySpan<byte> data)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("id", eventId);
            writer.WriteString("type", eventType);
            writer.WriteString("time", occurredAt.ToUniversalTime());
            writer.WritePropertyName("data");
            // 事件没带数据写 null，带了就把那段 JSON 原样嵌进去
            if (data.IsEmpty)
            {
                writer.WriteNullValue();
            }
            else
            {
                writer.WriteRawValue(data);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// 带指定时刻的 UUID v7
    /// </summary>
    /// <remarks>
    /// 前 48 位是毫秒时间戳，其余取 <paramref name="seed"/> 的 SHA-256（同一种子得同一个主键），没有种子即随机
    /// </remarks>
    /// <param name="at">时刻</param>
    /// <param name="seed">派生用的种子；为空即随机</param>
    /// <returns>主键</returns>
    public static Guid IdAt(DateTimeOffset at, string? seed = null)
    {
        var random = seed is null ? RandomNumberGenerator.GetBytes(10) : SHA256.HashData(Encoding.UTF8.GetBytes(seed))[..10];
        // 按 UUID v7 的布局拼：毫秒时间戳、版本号 7、变体位，其余是随机的或由种子派生的
        var text = new StringBuilder(32)
            .Append((at.ToUnixTimeMilliseconds() & 0xFFFF_FFFF_FFFF).ToString("x12", CultureInfo.InvariantCulture))
            .Append('7')
            .Append(Convert.ToHexStringLower(random, 0, 2)[1..])
            .Append(((random[2] & 0x3F) | 0x80).ToString("x2", CultureInfo.InvariantCulture))
            .Append(Convert.ToHexStringLower(random, 3, 7))
            .ToString();
        return Guid.ParseExact(text, "N");
    }

    /// <summary>
    /// 从主键里读出时刻（UUID v7 的毫秒时间戳）
    /// </summary>
    /// <remarks>
    /// 不是 v7 的主键无值
    /// </remarks>
    /// <param name="id">主键</param>
    /// <returns>时刻（UTC）；不是 v7 的主键为空</returns>
    public static DateTime? TimeOf(Guid id)
    {
        var text = id.ToString("N");
        return text[12] == '7' && long.TryParse(text.AsSpan(0, 12), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var milliseconds)
            ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime
            : null;
    }

    /// <summary>
    /// 截到指定长度
    /// </summary>
    /// <param name="value">原值</param>
    /// <param name="length">最多保留的字符数</param>
    /// <returns>截断后的值；原值为空照样为空</returns>
    public static string? Clip(string? value, int length) => value is null || value.Length <= length ? value : value[..length];
}
