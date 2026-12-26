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

    private const string FileKind = "file";

    /// <summary>
    /// 级联选择：一个值是一条从上级到下级的路径
    /// </summary>
    internal const string CascaderKind = "cascader";

    /// <summary>
    /// 可提及文本：选项只是输入时的候选，存的是整段正文
    /// </summary>
    internal const string MentionKind = "mention";

    /// <summary>
    /// 由解析好的字段建文档，只经 <see cref="Parse"/> 得到
    /// </summary>
    /// <param name="fields">顶层的数据字段</param>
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
            // 一层容器在 JSON 里占四层（节点、区域列表、区域、子节点列表），缺省的 64 层不够用
            root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = 256 });
        }
        catch (JsonException)
        {
            return Invalid(FormsMessages.SchemaSyntax);
        }

        // 逐项核对骨架：根是对象、结构版本认得、有子节点列表，各有各的提示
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

        // 骨架没问题，再走一遍节点树，把数据字段收出来
        var fields = new List<FormSchemaField>();
        // 整张表单设成禁用或只读，等于最外层就锁住了
        var settings = document["settings"] as JsonObject;
        var walked = Walk(children, fields, conditional: false, locked: Flag(settings, "disabled") || Flag(settings, "readOnly"), depth: 0);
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
            // 复制一份：JSON 节点只能挂在一个上级下面，调用方改动也不会碰到模板
            initial[field.Key] = field.Initial!.DeepClone();
        }

        return initial;
    }

    /// <summary>
    /// 走一遍节点，把数据字段收进当前作用域
    /// </summary>
    /// <remarks>
    /// 一个作用域是一层数据对象：顶层是一个，子表单与子表的行各是下一层，数据键只要求在同一作用域里不重复
    /// </remarks>
    /// <param name="nodes">同一层的节点</param>
    /// <param name="scope">当前作用域的字段，往里追加</param>
    /// <param name="conditional">外层容器有没有联动</param>
    /// <param name="locked">外层有没有锁住</param>
    /// <param name="depth">容器嵌套的层数，顶层为 0</param>
    /// <returns>结构上用不了时返回 <see cref="FormsErrors.SchemaInvalid"/>，说明是哪个节点</returns>
    private static Result Walk(JsonArray nodes, List<FormSchemaField> scope, bool conditional, bool locked, int depth)
    {
        // 套得太深就不再往下走，免得递归失控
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
            // 自己或任一外层容器有联动，字段就是有条件的：联动只在前端生效，服务端不知道它当时显不显示
            var hasLinkage = node["linkage"] is JsonArray { Count: > 0 };
            var nodeConditional = conditional || hasLinkage;
            // 锁住由外向里传：容器锁住了，里面的字段都改不了
            var nodeLocked = IsLocked(node, basic, locked);
            switch (type)
            {
                // 静态内容不带数据
                case "static":
                    continue;
                // 数据字段：数据键要合文法、在作用域里不重复
                case "field":
                {
                    var key = Text(node["key"]);
                    if (key is null || !KeyPattern().IsMatch(key))
                    {
                        return Invalid(FormsMessages.SchemaKeyInvalid, ("id", id), ("key", key ?? string.Empty));
                    }

                    var field = FieldOf(node, key, kind, basic, nodeConditional, nodeLocked, rows: null);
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

                    // 有数据键的是子表单或子表：里面的字段收进 rows，走完后它自己作为一个字段进当前作用域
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

                    // 布局容器对数据透明，列表容器的字段在行作用域里；条件性与锁住都由容器向下传
                    foreach (var region in regions)
                    {
                        if (region is not JsonObject { } cell || cell["children"] is not JsonArray children)
                        {
                            return Invalid(FormsMessages.SchemaRegions, ("id", id));
                        }

                        var walked = Walk(children, target, nodeConditional, nodeLocked, depth + 1);
                        if (walked.IsFailure)
                        {
                            return walked;
                        }
                    }

                    if (key is not null && !Add(scope, FieldOf(node, key, kind, basic, nodeConditional, nodeLocked, rows)))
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

    /// <summary>
    /// 节点是不是静态锁住的
    /// </summary>
    /// <param name="node">节点</param>
    /// <param name="basic">节点的基本设置，没写为空</param>
    /// <param name="outer">外层有没有锁住</param>
    /// <returns>填表的人怎么都改不了它为真</returns>
    private static bool IsLocked(JsonObject node, JsonObject? basic, bool outer)
    {
        var linkage = node["linkage"] as JsonArray ?? [];
        // 外层锁住了，自己的联动解不开；只有会赋值的例外：值由联动算出来，交上来就是变了的
        if (outer)
        {
            return !linkage.OfType<JsonObject>().Any(static rule => Text(rule["action"]) == "assign");
        }

        // 隐藏、禁用、只读有一样就算锁住；自己有联动的可能被它显示、启用或赋值，不算
        return linkage.Count == 0 && (Flag(basic, "hidden") || Flag(basic, "disabled") || Flag(basic, "readOnly"));
    }

    /// <summary>
    /// 把字段加进作用域
    /// </summary>
    /// <param name="scope">作用域的字段，往里追加</param>
    /// <param name="field">字段</param>
    /// <returns>加进去为真；数据键重复时不加，为假</returns>
    private static bool Add(List<FormSchemaField> scope, FormSchemaField field)
    {
        if (scope.Exists(f => string.Equals(f.Key, field.Key, StringComparison.Ordinal)))
        {
            return false;
        }

        scope.Add(field);
        return true;
    }

    /// <summary>
    /// 由节点拼出一个数据字段
    /// </summary>
    /// <param name="node">节点</param>
    /// <param name="key">数据键</param>
    /// <param name="kind">种类</param>
    /// <param name="basic">节点的基本设置，没写为空</param>
    /// <param name="conditional">自己或所在容器有没有联动</param>
    /// <param name="locked">自己或所在容器有没有静态锁住</param>
    /// <param name="rows">子表单与子表的行字段；普通字段为空</param>
    /// <returns>字段</returns>
    private static FormSchemaField FieldOf(JsonObject node, string key, string kind, JsonObject? basic, bool conditional, bool locked, List<FormSchemaField>? rows)
    {
        var data = node["data"] as JsonObject;
        // 普通字段的显示名写在 label，列表容器的写在 title
        var label = rows is null ? Text(basic?["label"]) : Text(basic?["title"]);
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
            locked,
            conditional,
            rules,
            InitialOf(kind, basic, rows),
            rows is null ? OptionsOf(kind, data) : null,
            rows is null ? OptionSourceOf(kind, data) : null,
            rows is null ? FilesOf(kind, data) : null,
            rows);
    }

    /// <summary>
    /// 模板里写的初始值，去掉附件
    /// </summary>
    /// <remarks>
    /// 单据里的附件都要由填表的人上传：写在模板里的附件没有核对过是谁的文件，留着能借表单打开别处的文件
    /// </remarks>
    /// <param name="kind">种类</param>
    /// <param name="basic">节点的基本设置，没写为空</param>
    /// <param name="rows">子表单与子表的行字段；普通字段为空</param>
    /// <returns>初始值（新节点），没写或是文件字段时为空</returns>
    private static JsonNode? InitialOf(string kind, JsonObject? basic, List<FormSchemaField>? rows)
    {
        if (rows is null)
        {
            return kind == FileKind ? null : basic?["initialValue"]?.DeepClone();
        }

        var initial = basic?["initialValue"]?.DeepClone();
        DropFiles(rows, initial);
        return initial;
    }

    /// <summary>
    /// 去掉各行里文件字段的值
    /// </summary>
    /// <param name="rowFields">行里的字段</param>
    /// <param name="value">各行，就地改；不是列表的不动</param>
    private static void DropFiles(IReadOnlyList<FormSchemaField> rowFields, JsonNode? value)
    {
        foreach (var row in (value as JsonArray ?? []).OfType<JsonObject>())
        {
            foreach (var field in rowFields)
            {
                if (field.Files is not null)
                {
                    row.Remove(field.Key);
                }
                // 行里还套着子表的，往下一层去
                else if (field.Rows is { } nested)
                {
                    DropFiles(nested, row[field.Key]);
                }
            }
        }
    }

    /// <summary>
    /// 文件字段收几个、收哪些类型
    /// </summary>
    /// <param name="kind">种类</param>
    /// <param name="data">节点的数据设置，没写为空</param>
    /// <returns>限制；不是文件字段为空</returns>
    private static FormFileLimits? FilesOf(string kind, JsonObject? data)
    {
        if (kind != FileKind)
        {
            return null;
        }

        // 个数没写或写得不对按一个，与填表时上传控件的缺省一致
        var max = Number(data?["maxFiles"]) is { } given && given >= 1 ? (int)Math.Min(Math.Floor(given), int.MaxValue) : 1;
        return new FormFileLimits(max, (Text(data?["accept"]) ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    /// <summary>
    /// 这个种类的控件提交的值是什么形状
    /// </summary>
    /// <param name="kind">种类</param>
    /// <param name="data">节点的数据设置，没写为空</param>
    /// <returns>值的形状；扩展的种类不核对</returns>
    private static FieldShape ShapeOf(string kind, JsonObject? data)
    {
        // 同一种控件单选与多选的形状不同；级联选择的一个值本身就是一条路径（字符串列表）
        var multiple = Flag(data, "multiple");
        return kind switch
        {
            "text" or "textarea" or MentionKind or "password" or "pin" or "radio-group" or "date" or "time" or "color" => FieldShape.Text,
            "number" or "rating" => FieldShape.Number,
            "checkbox" or "switch" => FieldShape.Flag,
            "select" or "combobox" or "tree-select" or "toggle-group" or "listbox" or "tag-group" => multiple ? FieldShape.TextList : FieldShape.Text,
            "checkbox-group" or "transfer" or "date-range" or "time-range" or "tags" => FieldShape.TextList,
            CascaderKind => multiple ? FieldShape.List : FieldShape.TextList,
            "slider" => Flag(data, "range") ? FieldShape.NumberList : FieldShape.Number,
            FileKind => FieldShape.List,
            "signature" => FieldShape.Map,
            _ => FieldShape.Any,
        };
    }

    /// <summary>
    /// 固定选项的取值：只有选项写死在模板里、又不能自由输入的种类才核对
    /// </summary>
    /// <param name="kind">种类</param>
    /// <param name="data">节点的数据设置，没写为空</param>
    /// <returns>可选的值；不用核对时为空</returns>
    private static HashSet<string>? OptionsOf(string kind, JsonObject? data)
    {
        if (kind is not ("select" or "radio-group" or "checkbox-group" or "toggle-group" or "listbox" or "tag-group" or "transfer"))
        {
            return null;
        }

        // 写了选项来源就按来源核对，不看写死的；一个都没写时没有可核对的
        if (OptionSourceOf(kind, data) is not null || data?["options"] is not JsonArray { Count: > 0 } options)
        {
            return null;
        }

        return options.OfType<JsonObject>().Select(static o => Text(o["value"])).OfType<string>().ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// 字段的选项从哪个来源取
    /// </summary>
    /// <param name="kind">种类</param>
    /// <param name="data">节点的数据设置，没写为空</param>
    /// <returns>来源名；没写，或这个种类没有选项时为空</returns>
    private static string? OptionSourceOf(string kind, JsonObject? data)
        => kind is "select" or "combobox" or "tree-select" or CascaderKind or "radio-group" or "checkbox-group" or "toggle-group" or "listbox" or "tag-group" or "transfer" or MentionKind
            && Text(data?["optionSource"])?.Trim() is { Length: > 0 } source ? source : null;

    /// <summary>
    /// 读一个开关，没写或不是布尔都算关
    /// </summary>
    /// <param name="bag">设置，没写为空</param>
    /// <param name="name">设置名</param>
    /// <returns>明确写了 <c>true</c> 为真</returns>
    private static bool Flag(JsonObject? bag, string name)
        => bag?[name] is JsonValue value && value.GetValueKind() == JsonValueKind.True;

    /// <summary>
    /// 读一个字符串
    /// </summary>
    /// <param name="node">值</param>
    /// <returns>字符串；没写或不是字符串为空</returns>
    private static string? Text(JsonNode? node)
        => node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    /// <summary>
    /// 读一个数值
    /// </summary>
    /// <param name="node">值</param>
    /// <returns>数值；没写、不是数值或超出范围为空</returns>
    private static decimal? Number(JsonNode? node)
        => node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue<decimal>(out var number) ? number : null;

    /// <summary>
    /// 文档不合格式的错误
    /// </summary>
    /// <param name="message">消息键</param>
    /// <param name="arguments">消息参数</param>
    /// <returns><see cref="FormsErrors.SchemaInvalid"/></returns>
    private static Error Invalid(string message, params (string Name, object? Value)[] arguments)
        => Error.Validation(FormsErrors.SchemaInvalid, message, MessageArguments.Of(arguments));

    /// <summary>
    /// 数据键的文法
    /// </summary>
    /// <remarks>
    /// 字母或下划线开头，只含字母、数字与下划线，不超过 64 个字符
    /// </remarks>
    /// <returns>正则</returns>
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
/// <param name="Locked">自己、所在容器或整张表单在模板里静态隐藏、禁用或只读，且没有联动能改变它</param>
/// <param name="Conditional">自己或所在容器有联动（必填与必须勾选在服务端不核对）</param>
/// <param name="Rules">校验规则</param>
/// <param name="Initial">初始值</param>
/// <param name="Options">固定选项的取值，不核对时为空</param>
/// <param name="OptionSource">选项来源，选项写在模板里或没有选项时为空</param>
/// <param name="Files">文件字段的限制，不是文件字段时为空</param>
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
    string? OptionSource,
    FormFileLimits? Files,
    IReadOnlyList<FormSchemaField>? Rows);

/// <summary>
/// 文件字段的限制
/// </summary>
/// <param name="MaxFiles">最多几个文件</param>
/// <param name="Accept">允许的类型，写法同网页的文件选择框；空即不限</param>
public sealed record FormFileLimits(int MaxFiles, IReadOnlyList<string> Accept)
{
    /// <summary>
    /// 收不收这个文件
    /// </summary>
    /// <remarks>
    /// 与填表时上传控件的判断一致：扩展名（<c>.pdf</c>）、一类（<c>image/*</c>）与确切的内容类型，命中一个即可
    /// </remarks>
    /// <param name="name">文件名</param>
    /// <param name="contentType">上传方给的内容类型，没有为空</param>
    /// <returns>收为真</returns>
    public bool Accepts(string name, string? contentType)
    {
        ArgumentNullException.ThrowIfNull(name);
        // 内容类型可能带参数（; charset=…），只比前面的部分
        var type = (contentType ?? string.Empty).Split(';')[0].Trim();
        return Accept.Count == 0 || Accept.Any(token => token switch
        {
            "*" or "*/*" => true,
            ['.', ..] => name.EndsWith(token, StringComparison.OrdinalIgnoreCase),
            [.., '/', '*'] => type.StartsWith(token[..^1], StringComparison.OrdinalIgnoreCase),
            _ => string.Equals(type, token, StringComparison.OrdinalIgnoreCase),
        });
    }
}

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
