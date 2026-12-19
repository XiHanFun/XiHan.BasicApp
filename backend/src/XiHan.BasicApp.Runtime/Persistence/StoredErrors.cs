// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text;
using System.Text.Json;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.Persistence;

/// <summary>
/// 写进表行的失败原因
/// </summary>
/// <remarks>
/// 后台作业写入时没有查看人的区域：存消息键与参数，读取时按查看人的区域翻译；没有消息键的错误只有字面文案
/// </remarks>
public static class StoredErrors
{
    /// <summary>
    /// 失败的参数写成 JSON
    /// </summary>
    /// <remarks>
    /// 值一律按固定区域转成文本；没有参数为空
    /// </remarks>
    /// <param name="error">失败</param>
    /// <returns>参数 JSON；没有参数为 <see langword="null"/></returns>
    public static string? ArgumentsOf(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error.Details is not { Count: > 0 } details)
        {
            return null;
        }

        // 写成一层的 JSON 对象，读取时由 Read 还原成消息参数
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var (name, value) in details)
            {
                writer.WriteString(name, Convert.ToString(value, CultureInfo.InvariantCulture));
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>
    /// 按查看人的区域写出失败原因
    /// </summary>
    /// <remarks>
    /// 有消息键的按键与参数翻译，否则原样返回写入时的字面文案
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="messageKey">消息键</param>
    /// <param name="arguments">参数 JSON</param>
    /// <param name="message">写入时的字面文案</param>
    public static string? Text(InvocationContext context, string? messageKey, string? arguments, string? message)
    {
        ArgumentNullException.ThrowIfNull(context);
        return messageKey is null ? message : context.Localize(messageKey, Read(arguments));
    }

    /// <summary>
    /// 把参数 JSON 读回消息参数
    /// </summary>
    /// <param name="json">参数 JSON</param>
    /// <returns>消息参数；没有为 <see langword="null"/></returns>
    private static Dictionary<string, object?>? Read(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            // 写入时都是文本，别的类型按原文取
            arguments[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : property.Value.GetRawText();
        }

        return arguments;
    }
}
