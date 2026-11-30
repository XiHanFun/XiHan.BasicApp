// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.Runtime.Http;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Webhooks.Receivers;
using XiHan.Framework.Protocols.Webhooks.Storage;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;

/// <summary>
/// 入站报文与表行之间的换算
/// </summary>
/// <remarks>
/// 展示用的列按 <see cref="SensitiveData"/> 打码：请求头与查询串逐项，请求体按内容类型（JSON、表单）；原值经 <see cref="ISecretProtector"/> 加密存进一列，
/// 含路径、子路径、查询串、请求头与接收时刻，请求体打过码时另带请求体原文（Base64）。JSON 一律手写，不经反射序列化
/// </remarks>
public static class InboundWebhookCodec
{
    /// <summary>
    /// 加密原值的用途
    /// </summary>
    public const string Purpose = "XiHan.BasicApp.OpenPlatform.InboundWebhooks";

    /// <summary>
    /// 校验型的 UTF-8：不合法的字节直接抛出，用来判断请求体是不是文本
    /// </summary>
    private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// 把收到的报文换成表行
    /// </summary>
    /// <param name="webhook">原始报文</param>
    /// <param name="secrets">加密原值</param>
    /// <param name="traceId">请求的 trace-id</param>
    public static SysInboundWebhook ToEntity(InboundWebhook webhook, ISecretProtector secrets, string? traceId)
    {
        ArgumentNullException.ThrowIfNull(webhook);
        ArgumentNullException.ThrowIfNull(secrets);
        string? body = null;
        var base64 = false;
        var bodyMasked = false;
        if (!webhook.Body.IsEmpty)
        {
            if (TryDecode(webhook.Body.Span) is { } text)
            {
                body = SensitiveData.MaskBody(text, MediaTypeOf(webhook.ContentType));
                bodyMasked = !string.Equals(body, text, StringComparison.Ordinal);
            }
            else
            {
                body = Convert.ToBase64String(webhook.Body.Span);
                base64 = true;
            }
        }

        var headers = webhook.Headers.Select(static h => new KeyValuePair<string, string>(h.Key, SensitiveData.IsSensitiveHeader(h.Key) ? SensitiveData.Masked : h.Value)).ToList();
        return new SysInboundWebhook
        {
            Id = IdOf(webhook.Id),
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            Kind = webhook.Kind,
            Method = Clip(webhook.Method, 16)!,
            Path = Clip(webhook.Path, 2048)!,
            Subpath = Clip(webhook.Subpath, 1024)!,
            QueryString = Clip(MaskQuery(webhook.QueryString), 2048)!,
            Headers = WriteHeaders(headers),
            Original = secrets.Protect(Purpose, WriteOriginal(webhook, bodyMasked)),
            Body = body,
            BodyBase64 = base64,
            BodySize = webhook.Body.Length,
            ContentType = Clip(webhook.ContentType, 256),
            RemoteAddress = Clip(webhook.RemoteAddress, 64),
            ReceivedAt = webhook.ReceivedAt.UtcDateTime,
            TraceId = Clip(traceId, 64),
            Status = InboundWebhookStatus.Received,
        };
    }

    /// <summary>
    /// 把表行还原成存储里的一条报文
    /// </summary>
    /// <remarks>
    /// 原值解不开（数据保护的密钥丢了）时无值
    /// </remarks>
    /// <param name="row">表行</param>
    /// <param name="secrets">解开原值</param>
    public static Maybe<InboundWebhookRecord> ToRecord(SysInboundWebhook row, ISecretProtector secrets)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(secrets);
        if (!secrets.TryUnprotect(Purpose, row.Original, out var json))
        {
            return Maybe.None<InboundWebhookRecord>();
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var headers = new List<KeyValuePair<string, string>>();
        foreach (var pair in root.GetProperty("headers").EnumerateArray())
        {
            headers.Add(new KeyValuePair<string, string>(pair[0].GetString()!, pair[1].GetString()!));
        }

        byte[] body = root.TryGetProperty("body", out var raw) ? raw.GetBytesFromBase64()
            : row.Body is null ? []
            : row.BodyBase64 ? Convert.FromBase64String(row.Body) : Encoding.UTF8.GetBytes(row.Body);
        var webhook = new InboundWebhook
        {
            Id = row.Id.ToString("N"),
            Kind = row.Kind,
            Method = row.Method,
            Path = root.GetProperty("path").GetString()!,
            Subpath = root.GetProperty("subpath").GetString()!,
            QueryString = root.GetProperty("query").GetString()!,
            Headers = headers,
            Body = body,
            RemoteAddress = row.RemoteAddress,
            ReceivedAt = root.GetProperty("receivedAt").GetDateTimeOffset(),
        };
        var error = ErrorOf(row);
        return Maybe.Some(new InboundWebhookRecord
        {
            Webhook = webhook,
            Verification = row.VerifiedAt is { } verifiedAt
                ? new WebhookVerificationResult { Outcome = row.Status == InboundWebhookStatus.Rejected && error is not null ? Result.Failure(error) : Result.Success(), VerifiedAt = verifiedAt }
                : null,
            Processing = row.Attempts > 0 && row.ProcessedAt is { } processedAt
                ? new WebhookProcessingResult { Outcome = row.Status == InboundWebhookStatus.Failed && error is not null ? Result.Failure(error) : Result.Success(), Attempt = row.Attempts, OperationId = row.OperationId, BusinessKey = row.BusinessKey, ProcessedAt = processedAt }
                : null,
        });
    }

    /// <summary>
    /// 报文标识换成主键
    /// </summary>
    /// <remarks>
    /// 标识是 UUID 的 <c>N</c> 格式
    /// </remarks>
    public static Guid IdOf(string id) => Guid.ParseExact(id, "N");

    /// <summary>
    /// 从主键里读出接收时刻（UUID v7 的毫秒时间戳）
    /// </summary>
    /// <remarks>
    /// 不是 v7 的主键无值
    /// </remarks>
    public static DateTime? ReceivedAtOf(Guid id)
    {
        var text = id.ToString("N");
        return text[12] == '7' && long.TryParse(text.AsSpan(0, 12), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var milliseconds)
            ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime
            : null;
    }

    /// <summary>
    /// 把失败写进表行的错误列（成功即清空）
    /// </summary>
    public static void WriteError(SysInboundWebhook row, Error? error)
    {
        ArgumentNullException.ThrowIfNull(row);
        row.ErrorCode = error?.Code;
        row.ErrorMessageKey = error?.MessageKey;
        row.ErrorMessage = Clip(error?.Text, 1024);
        row.ErrorDetails = error?.Details is { Count: > 0 } details ? WriteDetails(details) : null;
    }

    /// <summary>
    /// 从表行的错误列还原错误
    /// </summary>
    /// <remarks>
    /// 有消息键的按键还原，读取方再按自己的区域翻译；没有键的是写入时的字面文案
    /// </remarks>
    public static Error? ErrorOf(SysInboundWebhook row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.ErrorCode is null)
        {
            return null;
        }

        var details = row.ErrorDetails is { } json ? ReadDetails(json) : null;
        return row.ErrorMessageKey is { } key ? new Error(row.ErrorCode, key, details) : Error.Literal(row.ErrorCode, row.ErrorMessage ?? row.ErrorCode, details);
    }

    /// <summary>
    /// 读出展示用的请求头
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> ReadHeaders(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().Select(static h => new KeyValuePair<string, string>(h.GetProperty("name").GetString()!, h.GetProperty("value").GetString()!)).ToList();
    }

    /// <summary>
    /// 媒体类型（去掉参数）
    /// </summary>
    public static string? MediaTypeOf(string? contentType)
        => contentType is not null && MediaTypeHeaderValue.TryParse(contentType, out var parsed) ? parsed.MediaType : null;

    /// <summary>
    /// 按列宽截断
    /// </summary>
    public static string? Clip(string? value, int length) => value is null || value.Length <= length ? value : value[..length];

    /// <summary>
    /// 请求体是合法的 UTF-8 即解成文本，否则为空
    /// </summary>
    private static string? TryDecode(ReadOnlySpan<byte> body)
    {
        try
        {
            return _strictUtf8.GetString(body);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// 查询串打码（保留开头的 <c>?</c>）
    /// </summary>
    private static string MaskQuery(string query)
        => query.StartsWith('?') ? "?" + SensitiveData.MaskForm(query[1..]) : SensitiveData.MaskForm(query);

    /// <summary>
    /// 请求头写成 <c>[{"name":…,"value":…}]</c>
    /// </summary>
    private static string WriteHeaders(IEnumerable<KeyValuePair<string, string>> headers)
        => Write(writer =>
        {
            writer.WriteStartArray();
            foreach (var (name, value) in headers)
            {
                writer.WriteStartObject();
                writer.WriteString("name", name);
                writer.WriteString("value", value);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });

    /// <summary>
    /// 原值写成 JSON
    /// </summary>
    /// <remarks>
    /// 路径、子路径、查询串、请求头（<c>[名, 值]</c> 对）、接收时刻，请求体打过码时另带 Base64 的原文
    /// </remarks>
    private static string WriteOriginal(InboundWebhook webhook, bool withBody)
        => Write(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("path", webhook.Path);
            writer.WriteString("subpath", webhook.Subpath);
            writer.WriteString("query", webhook.QueryString);
            writer.WriteString("receivedAt", webhook.ReceivedAt);
            writer.WriteStartArray("headers");
            foreach (var (name, value) in webhook.Headers)
            {
                writer.WriteStartArray();
                writer.WriteStringValue(name);
                writer.WriteStringValue(value);
                writer.WriteEndArray();
            }

            writer.WriteEndArray();
            if (withBody)
            {
                writer.WriteBase64String("body", webhook.Body.Span);
            }

            writer.WriteEndObject();
        });

    /// <summary>
    /// 消息参数写成 JSON 对象（按值的类型分支）
    /// </summary>
    private static string WriteDetails(IReadOnlyDictionary<string, object?> details)
        => Write(writer =>
        {
            writer.WriteStartObject();
            foreach (var (name, value) in details)
            {
                writer.WritePropertyName(name);
                switch (value)
                {
                    case null:
                        writer.WriteNullValue();
                        break;
                    case string text:
                        writer.WriteStringValue(text);
                        break;
                    case bool flag:
                        writer.WriteBooleanValue(flag);
                        break;
                    case int or long or short or byte or sbyte or ushort or uint:
                        writer.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                        break;
                    case float or double or decimal:
                        writer.WriteNumberValue(Convert.ToDouble(value, CultureInfo.InvariantCulture));
                        break;
                    case JsonElement element:
                        element.WriteTo(writer);
                        break;
                    default:
                        writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
                        break;
                }
            }

            writer.WriteEndObject();
        });

    /// <summary>
    /// 读回消息参数：字符串、整数、小数、布尔与空照原类型，别的取 JSON 原文
    /// </summary>
    private static Dictionary<string, object?> ReadDetails(string json)
    {
        using var document = JsonDocument.Parse(json);
        var details = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            details[property.Name] = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number => property.Value.TryGetInt64(out var integer) ? integer : property.Value.GetDouble(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => property.Value.GetRawText(),
            };
        }

        return details;
    }

    /// <summary>
    /// 用 <see cref="Utf8JsonWriter"/> 写出 UTF-8 文本
    /// </summary>
    private static string Write(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
