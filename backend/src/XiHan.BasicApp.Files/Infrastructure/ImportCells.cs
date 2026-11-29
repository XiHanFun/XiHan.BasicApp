// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Files.Infrastructure;

/// <summary>
/// 导入列的取值形状
/// </summary>
public enum ImportValueType
{
    /// <summary>
    /// 文本
    /// </summary>
    Text = 0,

    /// <summary>
    /// 数字（可带千分位逗号）
    /// </summary>
    Number = 1,

    /// <summary>
    /// 是否（是 / 否、true / false、1 / 0、y / n、yes / no）
    /// </summary>
    Boolean = 2,

    /// <summary>
    /// 日期：换成导入时区那天零点的时刻
    /// </summary>
    Date = 3,

    /// <summary>
    /// 日期时间：没写时差的按导入时区
    /// </summary>
    DateTime = 4,

    /// <summary>
    /// JSON 文本（校验后照原文交出）
    /// </summary>
    Json = 5,

    /// <summary>
    /// 一格多个值：逗号、分号、顿号或空白分开，去重后交出字符串数组
    /// </summary>
    List = 6,
}

/// <summary>
/// 导入列的一个选项
/// </summary>
/// <param name="Label">显示文字</param>
/// <param name="Value">值（按列的取值形状换算）</param>
public sealed record ImportOption(string Label, string Value);

/// <summary>
/// 导入的一列
/// </summary>
/// <param name="Key">批量导入操作一行里的字段名</param>
/// <param name="Title">表头（文件按表头或字段名认列）</param>
/// <param name="Type">取值形状</param>
/// <param name="Required">必填</param>
/// <param name="Options">选项：有选项时单元格按显示文字或值反查</param>
public sealed record ImportColumn(string Key, string Title, ImportValueType Type, bool Required, IReadOnlyList<ImportOption>? Options);

/// <summary>
/// 一条行错误
/// </summary>
/// <param name="Field">出错的字段名；整行的错误为空</param>
/// <param name="MessageKey">消息键</param>
/// <param name="Arguments">消息参数</param>
public sealed record ImportProblem(string? Field, string MessageKey, IReadOnlyDictionary<string, object?>? Arguments = null);

/// <summary>
/// 单元格换成批量导入操作一行里的值
/// </summary>
/// <remarks>
/// 空单元格：必填即错，否则不写这个字段；有选项的按显示文字或值反查，反查到的值再按取值形状换算
/// </remarks>
public static partial class ImportCells
{
    private static readonly HashSet<string> _trueTokens = new(StringComparer.OrdinalIgnoreCase) { "是", "true", "1", "y", "yes" };
    private static readonly HashSet<string> _falseTokens = new(StringComparer.OrdinalIgnoreCase) { "否", "false", "0", "n", "no" };
    private static readonly string[] _dateFormats = ["yyyy-M-d", "yyyy/M/d", "yyyy.M.d", "yyyyMMdd"];
    private static readonly string[] _dateTimeFormats = ["yyyy-M-d H:m", "yyyy-M-d H:m:s", "yyyy/M/d H:m", "yyyy/M/d H:m:s", "yyyy-M-dTH:m", "yyyy-M-dTH:m:s", "yyyy-M-dTH:m:s.FFFFFFF"];

    /// <summary>
    /// 换一格
    /// </summary>
    /// <param name="column">列</param>
    /// <param name="text">单元格原文</param>
    /// <param name="zone">导入时区</param>
    /// <param name="value">换出的值；空单元格且不必填时为空</param>
    /// <returns>错误；换成功为空</returns>
    public static ImportProblem? TryConvert(ImportColumn column, string text, TimeZoneInfo zone, out JsonNode? value)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(zone);
        value = null;
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return column.Required ? new ImportProblem(column.Key, FilesMessages.ImportCellRequired) : null;
        }

        if (column.Options is { Count: > 0 } options)
        {
            var matched = options.FirstOrDefault(o => o.Label == trimmed) ?? options.FirstOrDefault(o => o.Value == trimmed);
            if (matched is null)
            {
                return new ImportProblem(column.Key, FilesMessages.ImportCellInvalidOption, MessageArguments.Of(("value", trimmed), ("options", string.Join(" / ", options.Select(static o => o.Label)))));
            }

            trimmed = matched.Value;
        }

        switch (column.Type)
        {
            case ImportValueType.Number:
                if (!decimal.TryParse(trimmed.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                {
                    return new ImportProblem(column.Key, FilesMessages.ImportCellInvalidNumber, MessageArguments.Of(("value", trimmed)));
                }

                value = JsonValue.Create(number);
                return null;
            case ImportValueType.Boolean:
                if (_trueTokens.Contains(trimmed) || _falseTokens.Contains(trimmed))
                {
                    value = JsonValue.Create(_trueTokens.Contains(trimmed));
                    return null;
                }

                return new ImportProblem(column.Key, FilesMessages.ImportCellInvalidBoolean, MessageArguments.Of(("value", trimmed)));
            case ImportValueType.Date:
                if (!DateTime.TryParseExact(trimmed, _dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                {
                    return new ImportProblem(column.Key, FilesMessages.ImportCellInvalidDate, MessageArguments.Of(("value", trimmed)));
                }

                value = JsonValue.Create(InZone(day.Date, zone));
                return null;
            case ImportValueType.DateTime:
                if (DateTime.TryParseExact(trimmed, _dateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
                    || DateTime.TryParseExact(trimmed, _dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out local))
                {
                    value = JsonValue.Create(InZone(local, zone));
                    return null;
                }

                if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instant) && HasOffset(trimmed))
                {
                    value = JsonValue.Create(instant);
                    return null;
                }

                return new ImportProblem(column.Key, FilesMessages.ImportCellInvalidDate, MessageArguments.Of(("value", trimmed)));
            case ImportValueType.Json:
                try
                {
                    using var _ = JsonDocument.Parse(trimmed);
                }
                catch (JsonException)
                {
                    return new ImportProblem(column.Key, FilesMessages.ImportCellInvalidJson);
                }

                value = JsonValue.Create(trimmed);
                return null;
            case ImportValueType.List:
                var items = new JsonArray();
                foreach (var item in Separators().Split(trimmed).Where(static i => i.Length > 0).Distinct(StringComparer.Ordinal))
                {
                    items.Add(item);
                }

                value = items;
                return null;
            default:
                value = JsonValue.Create(trimmed);
                return null;
        }
    }

    /// <summary>
    /// 导入时区里的墙上时间换成时刻（夏令时跳过的时间按跳之前的时差）
    /// </summary>
    private static DateTimeOffset InZone(DateTime local, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        var offset = zone.IsInvalidTime(unspecified) ? zone.GetUtcOffset(unspecified.AddHours(-1)) : zone.GetUtcOffset(unspecified);
        return new DateTimeOffset(unspecified, offset);
    }

    private static bool HasOffset(string text) => text.EndsWith('Z') || text.EndsWith('z') || OffsetSuffix().IsMatch(text);

    [GeneratedRegex(@"[+-]\d{2}:?\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex OffsetSuffix();

    [GeneratedRegex(@"[\s,;，；、]+", RegexOptions.CultureInvariant)]
    private static partial Regex Separators();
}
