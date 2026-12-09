// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Domain.Services;

/// <summary>
/// 按模板与字段权限合并、校验提交的数据
/// </summary>
/// <remarks>
/// 服务端是安全边界：不可写的字段（节点上只读或隐藏、模板里静态锁住的）提交的值与当前值不同即拒绝，可写的字段按模板的规则校验
/// 核对值的形状、固定选项与必填、必须勾选、长度、范围、正则；表达式规则与联动只在前端生效，所以自己或所在容器有联动的字段不核对必填与必须勾选
/// 子表单与子表整体按顶层字段的权限，行里的字段随它
/// </remarks>
public static class FormValues
{
    private static readonly TimeSpan _patternTimeout = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// 合并并校验
    /// </summary>
    /// <param name="schema">模板</param>
    /// <param name="access">字段权限</param>
    /// <param name="current">当前的整份数据</param>
    /// <param name="submitted">提交的数据</param>
    /// <returns>合并后的整份数据与这次改了的字段</returns>
    public static Result<FormMerge> Merge(FormSchema schema, FormAccess access, JsonObject current, JsonObject submitted)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(submitted);
        var merged = (JsonObject)current.DeepClone();
        var changed = new JsonObject();
        foreach (var (key, value) in submitted)
        {
            if (schema.Find(key) is not { } field)
            {
                return Error.Validation(FormsErrors.FieldUnknown, FormsMessages.FieldUnknown, MessageArguments.Of(("field", key)));
            }

            var before = current[key];
            if (Same(value, before))
            {
                continue;
            }

            if (!Writable(field, access))
            {
                return Error.Denied(FormsErrors.FieldNotWritable, FormsMessages.FieldNotWritable, MessageArguments.Of(("field", field.Label)));
            }

            merged[key] = value?.DeepClone();
            changed[key] = value?.DeepClone();
        }

        foreach (var field in schema.Fields.Where(f => Writable(f, access)))
        {
            var checkedField = Check(field, merged[field.Key], field.Label);
            if (checkedField.IsFailure)
            {
                return checkedField.Error!;
            }
        }

        return new FormMerge(merged, changed);
    }

    /// <summary>
    /// 两个 JSON 值是否相同
    /// </summary>
    /// <remarks>
    /// 缺省与 <c>null</c> 相同；数值按值比，对象不看键的顺序
    /// </remarks>
    /// <param name="left">左</param>
    /// <param name="right">右</param>
    /// <returns>是否相同</returns>
    public static bool Same(JsonNode? left, JsonNode? right)
    {
        var leftKind = left?.GetValueKind() ?? JsonValueKind.Null;
        var rightKind = right?.GetValueKind() ?? JsonValueKind.Null;
        if (leftKind != rightKind)
        {
            return false;
        }

        switch (leftKind)
        {
            case JsonValueKind.Null:
            case JsonValueKind.True:
            case JsonValueKind.False:
                return true;
            case JsonValueKind.Number:
                return NumberOf(left!) is { } a && NumberOf(right!) is { } b
                    ? a == b
                    : string.Equals(left!.ToJsonString(), right!.ToJsonString(), StringComparison.Ordinal);
            case JsonValueKind.String:
                return string.Equals(left!.GetValue<string>(), right!.GetValue<string>(), StringComparison.Ordinal);
            case JsonValueKind.Array:
            {
                var x = left!.AsArray();
                var y = right!.AsArray();
                if (x.Count != y.Count)
                {
                    return false;
                }

                for (var i = 0; i < x.Count; i++)
                {
                    if (!Same(x[i], y[i]))
                    {
                        return false;
                    }
                }

                return true;
            }

            case JsonValueKind.Object:
            {
                var x = left!.AsObject();
                var y = right!.AsObject();
                return x.All(p => Same(p.Value, y[p.Key])) && y.All(p => x.ContainsKey(p.Key) || p.Value is null);
            }

            default:
                return false;
        }
    }

    private static bool Writable(FormSchemaField field, FormAccess access) => !field.Locked && access.Of(field.Key) == FormFieldAccess.Write;

    private static Result Check(FormSchemaField field, JsonNode? value, string label)
    {
        if (field.Rows is { } rowFields)
        {
            return CheckRows(field, rowFields, value, label);
        }

        if (IsEmpty(value))
        {
            if (!field.Conditional)
            {
                foreach (var rule in field.Rules)
                {
                    if (rule.Kind is "required" or "accepted")
                    {
                        return Invalid(rule, rule.Kind == "required" ? FormsMessages.FieldRequired : FormsMessages.FieldAccepted, label);
                    }
                }
            }

            return Result.Success();
        }

        if (!ShapeMatches(field.Shape, value!))
        {
            return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldType, MessageArguments.Of(("field", label)));
        }

        if (field.Options is { } options && !Strings(value!).All(options.Contains))
        {
            return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldOption, MessageArguments.Of(("field", label)));
        }

        foreach (var rule in field.Rules)
        {
            var passed = rule.Kind switch
            {
                "accepted" => field.Conditional || value!.GetValueKind() == JsonValueKind.True,
                "length" => LengthOf(value!) is not { } length || Within(length, rule),
                "range" => value!.GetValueKind() != JsonValueKind.Number || (NumberOf(value) is { } number && Within(number, rule)),
                "pattern" => value!.GetValueKind() != JsonValueKind.String || Matches(rule, value.GetValue<string>()),
                _ => true,
            };
            if (!passed)
            {
                return Invalid(rule, rule.Kind switch
                {
                    "accepted" => FormsMessages.FieldAccepted,
                    "length" => FormsMessages.FieldLength,
                    "range" => FormsMessages.FieldRange,
                    _ => FormsMessages.FieldPattern,
                }, label);
            }
        }

        return Result.Success();
    }

    private static Result CheckRows(FormSchemaField field, IReadOnlyList<FormSchemaField> rowFields, JsonNode? value, string label)
    {
        if (value is not null && value.GetValueKind() != JsonValueKind.Array)
        {
            return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldType, MessageArguments.Of(("field", label)));
        }

        var rows = value as JsonArray ?? [];
        foreach (var rule in field.Rules)
        {
            var passed = rule.Kind switch
            {
                "required" => field.Conditional || rows.Count > 0,
                "length" => Within(rows.Count, rule),
                _ => true,
            };
            if (!passed)
            {
                return Invalid(rule, rule.Kind == "required" ? FormsMessages.FieldRequired : FormsMessages.FieldLength, label);
            }
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var rowLabel = string.Create(CultureInfo.InvariantCulture, $"{label} #{i + 1}");
            if (rows[i] is not JsonObject row)
            {
                return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldType, MessageArguments.Of(("field", rowLabel)));
            }

            foreach (var (key, _) in row)
            {
                if (!rowFields.Any(f => string.Equals(f.Key, key, StringComparison.Ordinal)))
                {
                    return Error.Validation(FormsErrors.FieldUnknown, FormsMessages.FieldUnknown, MessageArguments.Of(("field", $"{rowLabel} · {key}")));
                }
            }

            foreach (var rowField in rowFields.Where(static f => !f.Locked))
            {
                var checkedField = Check(rowField, row[rowField.Key], $"{rowLabel} · {rowField.Label}");
                if (checkedField.IsFailure)
                {
                    return checkedField;
                }
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 值是否为空
    /// </summary>
    /// <remarks>
    /// <c>null</c>、只含空白的字符串、空列表与元素全为空的列表；<c>false</c> 与 <c>0</c> 不算空
    /// </remarks>
    private static bool IsEmpty(JsonNode? value) => value?.GetValueKind() switch
    {
        null or JsonValueKind.Null => true,
        JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetValue<string>()),
        JsonValueKind.Array => value.AsArray().All(IsEmpty),
        _ => false,
    };

    private static bool ShapeMatches(FieldShape shape, JsonNode value) => shape switch
    {
        FieldShape.Text => value.GetValueKind() == JsonValueKind.String,
        FieldShape.Number => value.GetValueKind() == JsonValueKind.Number,
        FieldShape.Flag => value.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
        FieldShape.TextList => value is JsonArray strings && strings.All(static v => v is null || v.GetValueKind() == JsonValueKind.String),
        FieldShape.NumberList => value is JsonArray numbers && numbers.All(static v => v is null || v.GetValueKind() == JsonValueKind.Number),
        FieldShape.List => value is JsonArray,
        FieldShape.Map => value is JsonObject,
        _ => true,
    };

    private static IEnumerable<string> Strings(JsonNode value) => value switch
    {
        JsonArray list => list.Where(static v => v is not null && v.GetValueKind() == JsonValueKind.String).Select(static v => v!.GetValue<string>()),
        JsonValue single when single.GetValueKind() == JsonValueKind.String => [single.GetValue<string>()],
        _ => [],
    };

    /// <summary>
    /// 字符串按字素计（与文本框的字数一致），列表按元素个数
    /// </summary>
    private static decimal? LengthOf(JsonNode value) => value.GetValueKind() switch
    {
        JsonValueKind.String => new StringInfo(value.GetValue<string>()).LengthInTextElements,
        JsonValueKind.Array => value.AsArray().Count,
        _ => null,
    };

    /// <summary>
    /// JSON 数值换成 decimal
    /// </summary>
    /// <remarks>
    /// 按数值的文本换，解析出的与代码里建的值一样处理；超出 decimal 范围的为空
    /// </remarks>
    private static decimal? NumberOf(JsonNode value)
        => value.GetValueKind() == JsonValueKind.Number && decimal.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static bool Within(decimal value, FormSchemaRule rule) => (rule.Min is not { } min || value >= min) && (rule.Max is not { } max || value <= max);

    private static bool Matches(FormSchemaRule rule, string value)
    {
        if (string.IsNullOrEmpty(rule.Pattern))
        {
            return true;
        }

        var options = RegexOptions.CultureInvariant;
        foreach (var flag in rule.Flags ?? string.Empty)
        {
            options |= flag switch
            {
                'i' => RegexOptions.IgnoreCase,
                'm' => RegexOptions.Multiline,
                's' => RegexOptions.Singleline,
                _ => RegexOptions.None,
            };
        }

        try
        {
            return Regex.IsMatch(value, $@"\A(?:{rule.Pattern})\z", options, _patternTimeout);
        }
        catch (ArgumentException)
        {
            // 写错的正则由设计器的模板自检拦住；这里不因作者的笔误拒绝填表的人
            return true;
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static Error Invalid(FormSchemaRule rule, string message, string label)
        => string.IsNullOrWhiteSpace(rule.Message)
            ? Error.Validation(FormsErrors.FieldInvalid, message, MessageArguments.Of(("field", label)))
            : Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldCustom, MessageArguments.Of(("field", label), ("message", rule.Message.Trim())));
}

/// <summary>
/// 合并的结果
/// </summary>
/// <param name="Data">合并后的整份数据</param>
/// <param name="Changed">这次改了的字段与新值</param>
public sealed record FormMerge(JsonObject Data, JsonObject Changed);
