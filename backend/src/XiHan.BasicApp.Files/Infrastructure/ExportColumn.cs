// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;

namespace XiHan.BasicApp.Files.Infrastructure;

/// <summary>
/// 导出的一列：字段、表头与原值到文字的映射
/// </summary>
/// <remarks>
/// 来自页面字段：取行里的哪个字段、表头文字，以及把原值换成文字的映射（枚举、开关的显示名）
/// </remarks>
/// <param name="Key">字段在一行里的路径：属性名，深一层用点号接，数组用下标</param>
/// <param name="Title">表头</param>
/// <param name="ValueMap">原值到显示文字的映射；没有为空</param>
public sealed record ExportColumn(string Key, string Title, IReadOnlyDictionary<string, string>? ValueMap)
{
    /// <summary>
    /// 解析列快照
    /// </summary>
    /// <remarks>
    /// 列快照形如 <c>[{ key, title, valueMap? }]</c>；格式不对的项跳过
    /// </remarks>
    /// <param name="json">列快照</param>
    /// <returns>列</returns>
    public static IReadOnlyList<ExportColumn> Parse(string json)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "[]" : json);
        var columns = new List<ExportColumn>();
        // 不是数组就没有列可导，交给提交时的校验报「没有列」
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return columns;
        }

        foreach (var item in document.RootElement.EnumerateArray())
        {
            // 没有 key 的项取不到值，跳过
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("key", out var key) || key.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            // 没写表头就用字段名；映射的值不是字符串时留原文
            var title = item.TryGetProperty("title", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString()! : key.GetString()!;
            Dictionary<string, string>? map = null;
            if (item.TryGetProperty("valueMap", out var values) && values.ValueKind == JsonValueKind.Object)
            {
                map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var pair in values.EnumerateObject())
                {
                    map[pair.Name] = pair.Value.ValueKind == JsonValueKind.String ? pair.Value.GetString()! : pair.Value.GetRawText();
                }
            }

            columns.Add(new ExportColumn(key.GetString()!, title, map));
        }

        return columns;
    }

    /// <summary>
    /// 取这一列在一行里的文字
    /// </summary>
    /// <remarks>
    /// 字符串原样，数字与布尔取原文（有映射先映射），数组逐项拼接，路径走不到或值为空为空串
    /// 路径可以用 <c>|</c> 给几条备选，取第一条有文字的
    /// </remarks>
    /// <param name="row">一行（JSON 对象）</param>
    /// <returns>文字</returns>
    public string TextOf(JsonElement row)
    {
        // 按备选路径的先后试，走得到且有文字的第一条就是结果；数组先逐项映射再拼接
        foreach (var path in Key.Split('|'))
        {
            if (TryResolve(row, path, out var value) && (value.ValueKind == JsonValueKind.Array ? string.Join(", ", value.EnumerateArray().Select(Map)) : Map(value)) is { Length: > 0 } text)
            {
                return text;
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// 按路径在一行里逐段往下取值
    /// </summary>
    /// <param name="row">一行（JSON 对象）</param>
    /// <param name="path">一条路径，点号分段</param>
    /// <param name="value">取到的值；走不通时停在断开的那一层，不要用</param>
    /// <returns>整条路径走得通为 <see langword="true"/></returns>
    private static bool TryResolve(JsonElement row, string path, out JsonElement value)
    {
        value = row;
        foreach (var segment in path.Split('.'))
        {
            // 对象按属性名取，数组按下标取，两样都对不上就是走不通
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty(segment, out var property))
            {
                value = property;
            }
            else if (value.ValueKind == JsonValueKind.Array && int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < value.GetArrayLength())
            {
                value = value[index];
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 一个值换成文字，有映射的换成显示名
    /// </summary>
    /// <param name="value">原值</param>
    /// <returns>文字；空值为空串，映射里没有的保持原文</returns>
    private string Map(JsonElement value)
    {
        var raw = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
            _ => value.GetRawText(),
        };
        return ValueMap is not null && raw.Length > 0 && ValueMap.TryGetValue(raw, out var mapped) ? mapped : raw;
    }
}
