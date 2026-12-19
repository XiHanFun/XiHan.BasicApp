// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace XiHan.BasicApp.Runtime.Http;

/// <summary>
/// 报文里敏感值的打码规则
/// </summary>
/// <remarks>
/// 出站调用日志与入站 Webhook 报文共用：名字里含密码、密钥、令牌、签名、凭据这类片段的，或整个名字是 code、key、sign 这类短名的，值换成 <see cref="Masked"/>
/// 请求头另按连字符与下划线分段看（<c>X-Api-Key</c>、<c>X-Sign</c>），名字含 auth 的（<c>Authorization</c>、<c>X-Auth-Token</c>）也打码
/// 没有可打码的值时原文照旧返回，不重新排版
/// </remarks>
public static class SensitiveData
{
    /// <summary>
    /// 打码后的值
    /// </summary>
    public const string Masked = "***";

    /// <summary>
    /// 名字里含这些片段的参数与字段打码（不分大小写）
    /// </summary>
    private static readonly string[] _fragments = ["password", "passwd", "secret", "token", "apikey", "api_key", "api-key", "accesskey", "access_key", "access-key", "signature", "authorization", "credential", "private"];

    /// <summary>
    /// 整个名字等于这些的参数与字段打码（不分大小写），如 OAuth 换令牌时的授权码
    /// </summary>
    private static readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase) { "code", "key", "sign", "sig", "pwd" };

    /// <summary>
    /// 参数或字段名是否要打码
    /// </summary>
    /// <param name="name">参数或字段名</param>
    public static bool IsSensitiveName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _names.Contains(name) || _fragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 请求头是否要打码
    /// </summary>
    /// <param name="name">请求头名</param>
    public static bool IsSensitiveHeader(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return IsSensitiveName(name)
            || name.Contains("auth", StringComparison.OrdinalIgnoreCase)
            || name.Split('-', '_').Any(segment => _names.Contains(segment));
    }

    /// <summary>
    /// 表单或查询串打码
    /// </summary>
    /// <remarks>
    /// 按 <c>&amp;</c> 分项、第一个 <c>=</c> 分名与值，名字解码后判定；其余各项原样
    /// </remarks>
    /// <param name="form">不带开头 <c>?</c> 的表单文本</param>
    /// <returns>打码后的文本；没有要打码的即原文</returns>
    public static string MaskForm(string form)
    {
        ArgumentNullException.ThrowIfNull(form);
        return string.Join('&', form.Split('&').Select(static pair =>
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            return equals > 0 && IsSensitiveName(Uri.UnescapeDataString(pair[..equals].Replace('+', ' '))) ? $"{pair[..equals]}={Masked}" : pair;
        }));
    }

    /// <summary>
    /// 正文打码：JSON 逐个字段、表单逐个参数，别的文本原样
    /// </summary>
    /// <param name="body">正文</param>
    /// <param name="mediaType">媒体类型（不带参数）</param>
    /// <returns>打码后的正文；没有要打码的即原文</returns>
    public static string MaskBody(string body, string? mediaType)
    {
        ArgumentNullException.ThrowIfNull(body);
        // JSON 有字段打了码才重新写出，否则交回原文、不改排版
        if (mediaType is not null && mediaType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                return JsonNode.Parse(body) is { } node && MaskJson(node) ? node.ToJsonString() : body;
            }
            catch (JsonException)
            {
                // 声明是 JSON 却解析不了，原样记
                return body;
            }
        }

        return string.Equals(mediaType, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) ? MaskForm(body) : body;
    }

    /// <summary>
    /// 逐层打码 JSON 字段
    /// </summary>
    /// <param name="node">JSON 节点，命中的字段就地改值</param>
    /// <returns>是否有字段被打码</returns>
    private static bool MaskJson(JsonNode node)
    {
        var masked = false;
        switch (node)
        {
            case JsonObject obj:
                // 先把字段名取成列表，边遍历边改值才不出错
                foreach (var name in obj.Select(static p => p.Key).ToList())
                {
                    // 名字敏感的单个值换成掩码；是数组的逐项换；是对象的接着往里看，按里面的字段名判
                    if (IsSensitiveName(name) && obj[name] is not JsonObject)
                    {
                        if (obj[name] is JsonArray values)
                        {
                            masked |= MaskItems(values);
                        }
                        else
                        {
                            obj[name] = Masked;
                            masked = true;
                        }
                    }
                    else if (obj[name] is { } child)
                    {
                        masked |= MaskJson(child);
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    if (item is not null)
                    {
                        masked |= MaskJson(item);
                    }
                }

                break;
        }

        return masked;
    }

    /// <summary>
    /// 名字敏感的数组逐项打码
    /// </summary>
    /// <remarks>
    /// 数组里的项没有自己的名字，随数组的名字算敏感；是对象的按里面的字段名判
    /// </remarks>
    /// <param name="values">数组，命中的项就地改值</param>
    /// <returns>是否有项被打码</returns>
    private static bool MaskItems(JsonArray values)
    {
        var masked = false;
        for (var i = 0; i < values.Count; i++)
        {
            switch (values[i])
            {
                case JsonObject item:
                    masked |= MaskJson(item);
                    break;
                // 数组套数组，里面的项同样没有名字
                case JsonArray nested:
                    masked |= MaskItems(nested);
                    break;
                default:
                    values[i] = Masked;
                    masked = true;
                    break;
            }
        }

        return masked;
    }
}
