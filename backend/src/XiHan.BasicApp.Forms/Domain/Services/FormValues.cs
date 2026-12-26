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
/// 子表单与子表整体按顶层字段的权限，行里的字段随它；行里静态锁住的字段只能是初始值，或原来某一行的值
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
        // 以当前数据为底，只并进提交里真正改了的字段，没提交的保持原值
        var merged = (JsonObject)current.DeepClone();
        var changed = new JsonObject();
        foreach (var (key, value) in submitted)
        {
            // 模板里没有的键直接拒绝，不悄悄丢掉
            if (schema.Find(key) is not { } field)
            {
                return Error.Validation(FormsErrors.FieldUnknown, FormsMessages.FieldUnknown, MessageArguments.Of(("field", key)));
            }

            var before = current[key];
            // 与当前值相同的不算改动：整份数据一起交上来时，只读字段带着原值也放行
            if (Same(value, before))
            {
                continue;
            }

            if (!Writable(field, access))
            {
                return NotWritable(field.Label);
            }

            var accepted = value?.DeepClone();
            // 子表单与子表能改，行里锁住的字段仍不能改：没交的补成初始值，交了的与原来的行对
            if (field.Rows is { } rowFields)
            {
                FillLocked(rowFields, accepted);
                if (ChangedLock(rowFields, accepted, before, field.Label, locked: false) is { } label)
                {
                    return NotWritable(label);
                }
            }

            merged[key] = accepted;
            changed[key] = accepted?.DeepClone();
        }

        // 可写字段不论这次改没改都按规则核对，必填没填才拦得住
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
        // 缺的键与 null 都归成 Null，算相同；真与假是两种类型，不同即改了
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
                // 1 与 1.0 算相同；超出 decimal 范围换不成数值的，退回比原文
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
                // 两边互查：左边每个键的值右边都一样，右边多出来的键只能是 null
                return x.All(p => Same(p.Value, y[p.Key])) && y.All(p => x.ContainsKey(p.Key) || p.Value is null);
            }

            default:
                return false;
        }
    }

    /// <summary>
    /// 填表的人能不能改这个字段
    /// </summary>
    /// <remarks>
    /// 模板里静态锁住的，节点权限给了可写也改不了
    /// </remarks>
    /// <param name="field">字段</param>
    /// <param name="access">节点上的字段权限</param>
    /// <returns>没被锁住且权限是可写为真</returns>
    internal static bool Writable(FormSchemaField field, FormAccess access) => !field.Locked && access.Of(field.Key) == FormFieldAccess.Write;

    /// <summary>
    /// 把各行里没交的锁住的字段补成初始值
    /// </summary>
    /// <remarks>
    /// 与顶层一致：锁住的字段不交就保持初始值，不因为没交而变空
    /// </remarks>
    /// <param name="rowFields">行里的字段</param>
    /// <param name="value">提交的行，就地补；不是列表的不动</param>
    private static void FillLocked(IReadOnlyList<FormSchemaField> rowFields, JsonNode? value)
    {
        foreach (var row in (value as JsonArray ?? []).OfType<JsonObject>())
        {
            foreach (var field in rowFields)
            {
                if (field.Locked && field.Initial is { } initial && !row.ContainsKey(field.Key))
                {
                    row[field.Key] = initial.DeepClone();
                }
                // 行里还套着子表的，往下一层补
                else if (field.Rows is { } nested)
                {
                    FillLocked(nested, row[field.Key]);
                }
            }
        }
    }

    /// <summary>
    /// 找出行里被改了的锁住的字段
    /// </summary>
    /// <remarks>
    /// 行可以增、删、挪，又没有行标识：一行里锁住的字段全是初始值，或与原来的某一行全一样（原来的一行只抵一次），就算没改
    /// </remarks>
    /// <param name="rowFields">行里的字段</param>
    /// <param name="value">提交的行，形状不对的留给规则核对去报</param>
    /// <param name="before">原来的行，没有时为空</param>
    /// <param name="label">报错时显示的名称</param>
    /// <param name="locked">列表自己锁住了，里面的字段不论有没有锁都按锁住算</param>
    /// <returns>第一处被改了的字段的显示名称，没有时为空</returns>
    private static string? ChangedLock(IReadOnlyList<FormSchemaField> rowFields, JsonNode? value, JsonNode? before, string label, bool locked)
    {
        var rows = value as JsonArray ?? [];
        var originals = (before as JsonArray ?? []).Select(static row => row as JsonObject).ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i] is not JsonObject row)
            {
                continue;
            }

            // 先当它是新加的行
            var rowLabel = RowLabel(label, i);
            if (ChangedLockInRow(rowFields, row, original: null, rowLabel, locked) is not { } asNew)
            {
                continue;
            }

            // 不是新行的样子，就得对得上原来的一行：先看同一位置的，再看别的（前面删过行或挪过）
            var inPlace = i < originals.Count && originals[i] is { } same ? ChangedLockInRow(rowFields, row, same, rowLabel, locked) : asNew;
            var match = inPlace is null ? i : originals.FindIndex(original => original is not null && ChangedLockInRow(rowFields, row, original, rowLabel, locked) is null);
            if (match < 0)
            {
                return inPlace;
            }

            originals[match] = null;
        }

        return null;
    }

    /// <summary>
    /// 找出一行里被改了的锁住的字段
    /// </summary>
    /// <param name="rowFields">行里的字段</param>
    /// <param name="row">提交的行</param>
    /// <param name="original">与它对的原来的行，按新加的行看时为空</param>
    /// <param name="rowLabel">这一行的显示名称</param>
    /// <param name="locked">里面的字段不论有没有锁都按锁住算</param>
    /// <returns>第一处被改了的字段的显示名称，没有时为空</returns>
    private static string? ChangedLockInRow(IReadOnlyList<FormSchemaField> rowFields, JsonObject row, JsonObject? original, string rowLabel, bool locked)
    {
        foreach (var field in rowFields)
        {
            var value = row[field.Key];
            var label = $"{rowLabel} · {field.Label}";
            // 行里还套着子表的，逐行往下看
            if (field.Rows is { } nested)
            {
                if (ChangedLock(nested, value, original?[field.Key], label, locked || field.Locked) is { } changed)
                {
                    return changed;
                }
            }
            // 锁住的字段：有原来的行就与它比，新加的行只能是初始值，没写初始值的只能空着
            else if ((locked || field.Locked) && !(original is null ? IsInitial(field, value) : Same(value, original[field.Key])))
            {
                return label;
            }
        }

        return null;
    }

    /// <summary>
    /// 值是不是新加一行时的样子
    /// </summary>
    /// <param name="field">行里的字段</param>
    /// <param name="value">提交的值</param>
    /// <returns>等于初始值，或没写初始值而值空着、开关关着为真</returns>
    private static bool IsInitial(FormSchemaField field, JsonNode? value)
        => field.Initial is { } initial ? Same(value, initial) : IsEmpty(value) || value!.GetValueKind() == JsonValueKind.False;

    /// <summary>
    /// 一行的显示名称
    /// </summary>
    /// <param name="label">列表的显示名称</param>
    /// <param name="index">第几行，从 0 起</param>
    /// <returns>带行号的名称，行号从 1 起</returns>
    internal static string RowLabel(string label, int index) => string.Create(CultureInfo.InvariantCulture, $"{label} #{index + 1}");

    /// <summary>
    /// 改了不可写的字段
    /// </summary>
    /// <param name="label">报错时显示的名称</param>
    /// <returns>错误</returns>
    private static Error NotWritable(string label) => Error.Denied(FormsErrors.FieldNotWritable, FormsMessages.FieldNotWritable, MessageArguments.Of(("field", label)));

    /// <summary>
    /// 按字段的规则核对一个值
    /// </summary>
    /// <param name="field">字段</param>
    /// <param name="value">合并后的值，没填时为空</param>
    /// <param name="label">报错时显示的名称，行里的字段带上行号</param>
    /// <returns>第一处不符合规则的错误，全部符合即成功</returns>
    private static Result Check(FormSchemaField field, JsonNode? value, string label)
    {
        // 子表单与子表：逐行核对里面的字段
        if (field.Rows is { } rowFields)
        {
            return CheckRows(field, rowFields, value, label);
        }

        // 没填：只看必填与必须勾选，其余规则对空值没有意义
        // 有联动的字段可能正被前端隐藏，服务端判断不了，这两条也不核对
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

        // 填了值：先核对形状与固定选项，再逐条核对规则
        if (!ShapeMatches(field.Shape, value!))
        {
            return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldType, MessageArguments.Of(("field", label)));
        }

        if (field.Options is { } options && !Strings(value!).All(options.Contains))
        {
            return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldOption, MessageArguments.Of(("field", label)));
        }

        // 文件字段的个数上限写在字段设置里，不是一条规则
        if (field.Files is { } files && value!.AsArray().Count > files.MaxFiles)
        {
            return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldFiles, MessageArguments.Of(("field", label), ("max", files.MaxFiles)));
        }

        foreach (var rule in field.Rules)
        {
            // 规则只管它适用的值类型，别的类型算通过；表达式规则只在前端生效，落到最后一条放行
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

    /// <summary>
    /// 核对子表单或子表的行
    /// </summary>
    /// <param name="field">子表单或子表字段</param>
    /// <param name="rowFields">行里的字段</param>
    /// <param name="value">合并后的值，没填时为空</param>
    /// <param name="label">报错时显示的名称</param>
    /// <returns>第一处不符合规则的错误，全部符合即成功</returns>
    private static Result CheckRows(FormSchemaField field, IReadOnlyList<FormSchemaField> rowFields, JsonNode? value, string label)
    {
        if (value is not null && value.GetValueKind() != JsonValueKind.Array)
        {
            return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldType, MessageArguments.Of(("field", label)));
        }

        // 没填当作零行；先核对行数的必填与上下限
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

        // 再逐行核对，名称带上行号，报错能指到是哪一行
        for (var i = 0; i < rows.Count; i++)
        {
            var rowLabel = RowLabel(label, i);
            if (rows[i] is not JsonObject row)
            {
                return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldType, MessageArguments.Of(("field", rowLabel)));
            }

            // 行里有模板没有的键，与顶层一样拒绝
            foreach (var (key, _) in row)
            {
                if (!rowFields.Any(f => string.Equals(f.Key, key, StringComparison.Ordinal)))
                {
                    return Error.Validation(FormsErrors.FieldUnknown, FormsMessages.FieldUnknown, MessageArguments.Of(("field", $"{rowLabel} · {key}")));
                }
            }

            // 行里的字段没有单独的节点权限，静态锁住的不核对规则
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
    /// <param name="value">值</param>
    /// <returns>算没填为真</returns>
    private static bool IsEmpty(JsonNode? value) => value?.GetValueKind() switch
    {
        null or JsonValueKind.Null => true,
        JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetValue<string>()),
        JsonValueKind.Array => value.AsArray().All(IsEmpty),
        _ => false,
    };

    /// <summary>
    /// 值的形状是否与字段一致
    /// </summary>
    /// <param name="shape">字段要求的形状</param>
    /// <param name="value">非空的值</param>
    /// <returns>一致，或这个种类不核对形状时为真</returns>
    private static bool ShapeMatches(FieldShape shape, JsonNode value) => shape switch
    {
        FieldShape.Text => value.GetValueKind() == JsonValueKind.String,
        FieldShape.Number => value.GetValueKind() == JsonValueKind.Number,
        FieldShape.Flag => value.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
        // 列表里允许夹着空元素，非空的元素类型要对
        FieldShape.TextList => value is JsonArray strings && strings.All(static v => v is null || v.GetValueKind() == JsonValueKind.String),
        FieldShape.NumberList => value is JsonArray numbers && numbers.All(static v => v is null || v.GetValueKind() == JsonValueKind.Number),
        FieldShape.List => value is JsonArray,
        FieldShape.Map => value is JsonObject,
        _ => true,
    };

    /// <summary>
    /// 取出要与选项核对的文本
    /// </summary>
    /// <param name="value">单选的字符串或多选的列表，没填时为空</param>
    /// <returns>其中的字符串，别的类型没有可核对的，为空序列</returns>
    internal static IEnumerable<string> Strings(JsonNode? value) => value switch
    {
        JsonArray list => list.Where(static v => v is not null && v.GetValueKind() == JsonValueKind.String).Select(static v => v!.GetValue<string>()),
        JsonValue single when single.GetValueKind() == JsonValueKind.String => [single.GetValue<string>()],
        _ => [],
    };

    /// <summary>
    /// 字符串按字素计（与文本框的字数一致），列表按元素个数
    /// </summary>
    /// <param name="value">值</param>
    /// <returns>长度，既不是字符串也不是列表时为空</returns>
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
    /// <param name="value">值</param>
    /// <returns>数值，不是数值类型或超出范围时为空</returns>
    private static decimal? NumberOf(JsonNode value)
        => value.GetValueKind() == JsonValueKind.Number && decimal.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>
    /// 数值是否在规则的上下限内
    /// </summary>
    /// <param name="value">数值或长度</param>
    /// <param name="rule">规则，没写的一端不限</param>
    /// <returns>在范围内（含两端）为真</returns>
    private static bool Within(decimal value, FormSchemaRule rule) => (rule.Min is not { } min || value >= min) && (rule.Max is not { } max || value <= max);

    /// <summary>
    /// 文本是否符合规则里的正则
    /// </summary>
    /// <param name="rule">规则，没写正则即不限制</param>
    /// <param name="value">填的文本</param>
    /// <returns>符合，或正则本身写错时为真；匹配超时为假</returns>
    private static bool Matches(FormSchemaRule rule, string value)
    {
        if (string.IsNullOrEmpty(rule.Pattern))
        {
            return true;
        }

        // 把前端的正则标志换成 .NET 的：i、m、s 有对应，其余忽略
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

        // 要整串匹配，不是包含就行；带超时，防住回溯失控的正则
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
            // 超时当作不符合，不让一条坏正则拖住请求
            return false;
        }
    }

    /// <summary>
    /// 不符合规则时的错误
    /// </summary>
    /// <param name="rule">没通过的规则</param>
    /// <param name="message">缺省文案的消息键</param>
    /// <param name="label">报错时显示的名称</param>
    /// <returns>模板作者写了提示就用作者的，没写用缺省文案</returns>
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
