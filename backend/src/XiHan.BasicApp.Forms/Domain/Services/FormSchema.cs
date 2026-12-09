// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Domain.Services;

/// <summary>
/// 解析后的表单文档
/// </summary>
/// <remarks>
/// 只取服务端校验用得到的部分：各作用域的数据字段、值的形状、静态的隐藏 / 禁用 / 只读、校验规则、选项与初始值；布局容器对数据透明，子表单与子表的行是下一层作用域
/// 文档的其余部分（外观、联动、扩展数据）原样保存、不解析。设计器的模板自检在前端，这里只拦住结构上用不了的文档
/// </remarks>
public sealed partial class FormSchema
{
    /// <summary>
    /// 支持的文档结构版本
    /// </summary>
    public const int SchemaVersion = 1;

    /// <summary>
    /// 文档的最大长度（字符）
    /// </summary>
    public const int MaxLength = 2_000_000;

    private const int MaxDepth = 32;

    private FormSchema(IReadOnlyList<FormSchemaField> fields) => Fields = fields;

    /// <summary>
    /// 顶层的数据字段（按文档顺序）
    /// </summary>
    public IReadOnlyList<FormSchemaField> Fields { get; }

    /// <summary>
    /// 新建草稿时的空文档
    /// </summary>
    public static string Empty => """{"schemaVersion":1,"settings":{},"children":[]}""";

    /// <summary>
    /// 解析并做最小结构校验
    /// </summary>
    /// <param name="json">表单设计器的文档</param>
    /// <returns>解析结果；不合格式时是 <see cref="FormsErrors.SchemaInvalid"/></returns>
    public static Result<FormSchema> Parse(string json)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = 256 });
        }
        catch (JsonException)
        {
            return Invalid(FormsMessages.SchemaSyntax);
        }

        if (root is not JsonObject document)
        {
            return Invalid(FormsMessages.SchemaRoot);
        }

        if (document["schemaVersion"] is not JsonValue version || version.GetValueKind() != JsonValueKind.Number || !version.TryGetValue<int>(out var number) || number != SchemaVersion)
        {
            return Invalid(FormsMessages.SchemaVersion);
        }

        if (document["children"] is not JsonArray children)
        {
            return Invalid(FormsMessages.SchemaChildren);
        }

        var fields = new List<FormSchemaField>();
        var walked = Walk(children, fields, conditional: false, depth: 0);
        return walked.IsFailure ? walked.Error! : new FormSchema(fields);
    }

    /// <summary>
    /// 顶层字段的摘要
    /// </summary>
    /// <returns>摘要</returns>
    public IReadOnlyList<FormFieldInfo> Summary() => Fields.Select(static f => new FormFieldInfo(f.Key, f.Kind, f.Label, f.Rows is not null)).ToList();

    /// <summary>
    /// 按数据键找顶层字段
    /// </summary>
    /// <param name="key">数据键</param>
    /// <returns>字段，没有时为空</returns>
    public FormSchemaField? Find(string key) => Fields.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.Ordinal));

    /// <summary>
    /// 模板里写了初始值的顶层字段
    /// </summary>
    /// <returns>按数据键的初始值（新对象）</returns>
    public JsonObject Initial()
    {
        var initial = new JsonObject();
        foreach (var field in Fields.Where(static f => f.Initial is not null))
        {
            initial[field.Key] = field.Initial!.DeepClone();
        }

        return initial;
    }

    private static Result Walk(JsonArray nodes, List<FormSchemaField> scope, bool conditional, int depth)
    {
        if (depth > MaxDepth)
        {
            return Invalid(FormsMessages.SchemaTooDeep);
        }

        foreach (var item in nodes)
        {
            if (item is not JsonObject node)
            {
                return Invalid(FormsMessages.SchemaNodeType, ("id", string.Empty));
            }

            var id = Text(node["id"]) ?? string.Empty;
            var type = Text(node["type"]);
            var kind = Text(node["kind"]) ?? string.Empty;
            var basic = node["basic"] as JsonObject;
            var hasLinkage = node["linkage"] is JsonArray { Count: > 0 };
            var nodeConditional = conditional || hasLinkage;
            switch (type)
            {
                case "static":
                    continue;
                case "field":
                {
                    var key = Text(node["key"]);
                    if (key is null || !KeyPattern().IsMatch(key))
                    {
                        return Invalid(FormsMessages.SchemaKeyInvalid, ("id", id), ("key", key ?? string.Empty));
                    }

                    var field = FieldOf(node, key, kind, basic, nodeConditional, rows: null);
                    if (!Add(scope, field))
                    {
                        return Invalid(FormsMessages.SchemaKeyDuplicate, ("key", key));
                    }

                    break;
                }

                case "container":
                {
                    if (node["regions"] is not JsonArray regions)
                    {
                        return Invalid(FormsMessages.SchemaRegions, ("id", id));
                    }

                    var key = Text(node["key"]);
                    var target = scope;
                    List<FormSchemaField>? rows = null;
                    if (key is not null)
                    {
                        if (!KeyPattern().IsMatch(key))
                        {
                            return Invalid(FormsMessages.SchemaKeyInvalid, ("id", id), ("key", key));
                        }

                        rows = [];
                        target = rows;
                    }

                    // 布局容器对数据透明，列表容器的字段在行作用域里；条件性都由容器向下传
                    foreach (var region in regions)
                    {
                        if (region is not JsonObject { } cell || cell["children"] is not JsonArray children)
                        {
                            return Invalid(FormsMessages.SchemaRegions, ("id", id));
                        }

                        var walked = Walk(children, target, nodeConditional, depth + 1);
                        if (walked.IsFailure)
                        {
                            return walked;
                        }
                    }

                    if (key is not null && !Add(scope, FieldOf(node, key, kind, basic, nodeConditional, rows)))
                    {
                        return Invalid(FormsMessages.SchemaKeyDuplicate, ("key", key));
                    }

                    break;
                }

                default:
                    return Invalid(FormsMessages.SchemaNodeType, ("id", id));
            }
        }

        return Result.Success();
    }

    private static bool Add(List<FormSchemaField> scope, FormSchemaField field)
    {
        if (scope.Exists(f => string.Equals(f.Key, field.Key, StringComparison.Ordinal)))
        {
            return false;
        }

        scope.Add(field);
        return true;
    }

    private static FormSchemaField FieldOf(JsonObject node, string key, string kind, JsonObject? basic, bool conditional, List<FormSchemaField>? rows)
    {
        var data = node["data"] as JsonObject;
        var label = rows is null ? Text(basic?["label"]) : Text(basic?["title"]);
        var locked = Flag(basic, "hidden") || Flag(basic, "disabled") || Flag(basic, "readOnly");
        var rules = new List<FormSchemaRule>();
        if (node["validation"] is JsonArray validation)
        {
            foreach (var rule in validation.OfType<JsonObject>())
            {
                if (Text(rule["kind"]) is { } ruleKind)
                {
                    rules.Add(new FormSchemaRule(ruleKind, Number(rule["min"]), Number(rule["max"]), Text(rule["pattern"]), Text(rule["flags"]), Text(rule["message"])));
                }
            }
        }

        return new FormSchemaField(
            key,
            kind,
            string.IsNullOrWhiteSpace(label) ? key : label.Trim(),
            rows is null ? ShapeOf(kind, data) : FieldShape.Rows,
            // 模板里静态隐藏、禁用或只读、又没有联动能改变它的，填表的人改不了
            locked && !conditional,
            conditional,
            rules,
            basic?["initialValue"]?.DeepClone(),
            rows is null ? OptionsOf(kind, data) : null,
            rows);
    }

    private static FieldShape ShapeOf(string kind, JsonObject? data)
    {
        var multiple = Flag(data, "multiple");
        return kind switch
        {
            "text" or "textarea" or "mention" or "password" or "pin" or "radio-group" or "date" or "time" or "color" => FieldShape.Text,
            "number" or "rating" => FieldShape.Number,
            "checkbox" or "switch" => FieldShape.Flag,
            "select" or "combobox" or "tree-select" or "toggle-group" or "listbox" or "tag-group" => multiple ? FieldShape.TextList : FieldShape.Text,
            "checkbox-group" or "transfer" or "date-range" or "time-range" or "tags" => FieldShape.TextList,
            "cascader" => multiple ? FieldShape.List : FieldShape.TextList,
            "slider" => Flag(data, "range") ? FieldShape.NumberList : FieldShape.Number,
            "file" => FieldShape.List,
            "signature" => FieldShape.Map,
            _ => FieldShape.Any,
        };
    }

    /// <summary>
    /// 固定选项的取值：只有选项写死在模板里、又不能自由输入的种类才核对
    /// </summary>
    private static HashSet<string>? OptionsOf(string kind, JsonObject? data)
    {
        if (kind is not ("select" or "radio-group" or "checkbox-group" or "toggle-group" or "listbox" or "tag-group" or "transfer"))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(Text(data?["optionSource"])) || data?["options"] is not JsonArray { Count: > 0 } options)
        {
            return null;
        }

        return options.OfType<JsonObject>().Select(static o => Text(o["value"])).OfType<string>().ToHashSet(StringComparer.Ordinal);
    }

    private static bool Flag(JsonObject? bag, string name)
        => bag?[name] is JsonValue value && value.GetValueKind() == JsonValueKind.True;

    private static string? Text(JsonNode? node)
        => node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    private static decimal? Number(JsonNode? node)
        => node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue<decimal>(out var number) ? number : null;

    private static Error Invalid(string message, params (string Name, object? Value)[] arguments)
        => Error.Validation(FormsErrors.SchemaInvalid, message, MessageArguments.Of(arguments));

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}

/// <summary>
/// 表单的一个数据字段
/// </summary>
/// <param name="Key">数据键</param>
/// <param name="Kind">种类</param>
/// <param name="Label">标签（没写时是数据键）</param>
/// <param name="Shape">值的形状</param>
/// <param name="Locked">模板里静态隐藏、禁用或只读，且没有联动能改变它</param>
/// <param name="Conditional">自己或所在容器有联动（必填与必须勾选在服务端不核对）</param>
/// <param name="Rules">校验规则</param>
/// <param name="Initial">初始值</param>
/// <param name="Options">固定选项的取值，不核对时为空</param>
/// <param name="Rows">子表单与子表的行字段，不是列表时为空</param>
public sealed record FormSchemaField(
    string Key,
    string Kind,
    string Label,
    FieldShape Shape,
    bool Locked,
    bool Conditional,
    IReadOnlyList<FormSchemaRule> Rules,
    JsonNode? Initial,
    IReadOnlySet<string>? Options,
    IReadOnlyList<FormSchemaField>? Rows);

/// <summary>
/// 一条校验规则
/// </summary>
/// <param name="Kind">种类：<c>required</c>、<c>accepted</c>、<c>length</c>、<c>range</c>、<c>pattern</c> 或 <c>expression</c></param>
/// <param name="Min">下限</param>
/// <param name="Max">上限</param>
/// <param name="Pattern">正则的源码</param>
/// <param name="Flags">正则标志</param>
/// <param name="Message">模板作者写的提示</param>
public sealed record FormSchemaRule(string Kind, decimal? Min, decimal? Max, string? Pattern, string? Flags, string? Message);

/// <summary>
/// 字段值的形状
/// </summary>
public enum FieldShape
{
    /// <summary>
    /// 不核对（扩展的种类）
    /// </summary>
    Any = 0,

    /// <summary>
    /// 字符串
    /// </summary>
    Text = 1,

    /// <summary>
    /// 数值
    /// </summary>
    Number = 2,

    /// <summary>
    /// 布尔值
    /// </summary>
    Flag = 3,

    /// <summary>
    /// 字符串列表
    /// </summary>
    TextList = 4,

    /// <summary>
    /// 数值列表
    /// </summary>
    NumberList = 5,

    /// <summary>
    /// 任意元素的列表
    /// </summary>
    List = 6,

    /// <summary>
    /// 对象
    /// </summary>
    Map = 7,

    /// <summary>
    /// 子表单或子表的行
    /// </summary>
    Rows = 8,
}
