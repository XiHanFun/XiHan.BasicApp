// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Scriban;
using Scriban.Runtime;
using XiHan.BasicApp.CodeGeneration.Domain.Entities;
using XiHan.BasicApp.CodeGeneration.Domain.Services;
using XiHan.BasicApp.Runtime.Templates;

namespace XiHan.BasicApp.CodeGeneration.Domain.Generation;

/// <summary>
/// 模板的渲染（Scriban）
/// </summary>
/// <remarks>
/// 变量以 PascalCase 原名注入（关掉 Scriban 缺省的 snake_case 改名），模板写 <c>{{ ClassName }}</c>、<c>{{ for col in Columns }}{{ col.CSharpProperty }}{{ end }}</c>；
/// 注册 10 个转义过滤器（<c>cs_string</c>、<c>xml_doc</c>、<c>ts_string</c>、<c>html_attr</c>、<c>html_text</c>、<c>block_comment</c>、<c>html_comment</c>、<c>i18n_message</c>、<c>js_literal</c>、<c>select_options</c>）
/// 限制同 Notification 的消息模板：不给模板加载器（不能 <c>include</c> 别的文件），循环与递归设上限
/// </remarks>
public static class CodeGenRenderer
{
    private const int LoopLimit = 10_000;
    private const int RecursiveLimit = 50;
    private const int MaxStringLength = 65_535;
    private const int DetailPageSize = 100;

    /// <summary>
    /// 检查模板语法
    /// </summary>
    /// <param name="source">模板源文</param>
    /// <returns>错误；没错为空集合</returns>
    public static IReadOnlyList<string> Validate(string? source)
    {
        var template = Template.Parse(source ?? string.Empty);
        // 语法错误全部列出来，让人一次改完
        if (template.HasErrors)
        {
            return [.. template.Messages.Select(static m => m.ToString())];
        }

        // 能解析也要看嵌套深度：太深的在渲染时会撑爆线程栈，整个进程退出
        return TemplateLimits.IsTooDeep(template) ? ["The template is nested too deeply."] : [];
    }

    /// <summary>
    /// 渲染一段模板源文
    /// </summary>
    /// <param name="source">模板源文</param>
    /// <param name="model">变量（<see cref="Model"/> 建出的）</param>
    /// <returns>渲染结果</returns>
    /// <exception cref="InvalidOperationException">语法错误</exception>
    /// <exception cref="Scriban.Syntax.ScriptRuntimeException">运行时错误</exception>
    /// <exception cref="CodeGenRenderException">过滤器发现配置问题</exception>
    public static string Render(string? source, ScriptObject model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var template = Template.Parse(source ?? string.Empty);
        if (template.HasErrors)
        {
            throw new InvalidOperationException(string.Join("; ", template.Messages.Select(static m => m.ToString())));
        }

        if (TemplateLimits.IsTooDeep(template))
        {
            throw new InvalidOperationException("The template is nested too deeply.");
        }

        // 模板里赋的变量落在最上面这一层，不带到下一份模板
        var context = new TemplateContext { MemberRenamer = static member => member.Name, LoopLimit = LoopLimit, RecursiveLimit = RecursiveLimit, StrictVariables = false };
        context.PushGlobal(model);
        context.PushGlobal(new ScriptObject());
        var output = template.Render(context);

        // 过滤器与列判据拼出来的换行是 \n；模板自己是 CRLF 时补齐，一份产物里不混两种换行
        return source is not null && source.Contains("\r\n", StringComparison.Ordinal)
            ? output.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal)
            : output;
    }

    /// <summary>
    /// 由上下文建出模板变量
    /// </summary>
    /// <param name="context">生成上下文</param>
    /// <param name="items">要登记的操作、权限码与错误码</param>
    public static ScriptObject Model(CodeGenContext context, CodeGenItems items)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(items);
        var table = context.Table;
        var columns = context.Columns.Select(c => Column(c, ReferenceEquals(c, context.TreeParentColumn))).ToList();
        var byName = context.Columns.Zip(columns).ToDictionary(static p => p.First, static p => p.Second);
        var model = Object(new Dictionary<string, object?>
        {
            ["TableName"] = table.TableName,
            // 表注释拼进句子：去掉句末标点
            ["TableComment"] = CodeGenItems.PhraseOf(table.TableComment),
            ["DisplayName"] = context.DisplayName,
            ["ClassName"] = table.ClassName,
            ["ClassNameCamel"] = CodeGenNaming.Camelize(table.ClassName),
            ["ClassNameKebab"] = CodeGenNaming.Kebabize(table.ClassName),
            ["ClassNameSnake"] = CodeGenNaming.Snakeize(table.ClassName),
            ["BusinessName"] = table.BusinessName,
            ["FunctionName"] = table.FunctionName,
            ["Author"] = table.Author,
            ["TemplateType"] = table.TemplateType.ToString(),
            ["Target"] = table.Target.ToString(),
            ["IsNewPackage"] = table.Target == CodeGenTarget.NewPackage,
            // 实体 [SugarTable] 的表说明：表注释，没有即显示名
            ["TableDescription"] = CodeGenItems.PhraseOf(table.TableComment) ?? context.DisplayName,
            ["Namespace"] = context.Namespace,
            ["ModuleName"] = context.ModuleName,
            ["ModuleCode"] = context.ModuleCode,
            ["ErrorPrefix"] = context.ModuleName.ToUpperInvariant(),
            ["MessageCatalog"] = "basicapp." + context.ModuleCode,
            ["EntityNamespace"] = context.EntityNamespace,
            ["HasExistingEntity"] = context.ExistingEntity is not null,
            ["Resource"] = context.Resource,
            ["ResourcePascal"] = context.ResourcePascal,
            ["ResourceSnake"] = context.Resource.Replace('-', '_'),
            ["PageCode"] = $"{context.ModuleCode}.{context.Resource}",
            ["PageRoute"] = $"/{context.ModuleCode}/{context.Resource}",
            ["PageTitleKey"] = $"{context.ModuleCode}.{context.Resource.Replace('-', '_')}.title",
            // 前端：契约客户端名、文案键前缀与权限码
            ["ResourceCamel"] = CodeGenNaming.Camelize(context.ResourcePascal),
            ["I18nPrefix"] = $"{context.ModuleCode}.{context.Resource.Replace('-', '_')}",
            ["PermRead"] = PermissionOf(items, "read"),
            ["PermCreate"] = PermissionOf(items, "create"),
            ["PermUpdate"] = PermissionOf(items, "update"),
            ["PermDelete"] = PermissionOf(items, "delete"),
            ["HasKeyword"] = context.Columns.Any(static c => IsQueryable(c) && c.QueryType is CodeGenQueryType.Like or CodeGenQueryType.LikeLeft or CodeGenQueryType.LikeRight && Base(c) == "string"),
            // 确认提示里写明操作对象的列：树表的名称列，否则第一列进列表的短文本
            ["TitleField"] = (context.TreeNameColumn ?? context.Columns.FirstOrDefault(static c => c.IsBusiness && c.IsList && Base(c) == "string" && c.Enum is null && c.Relation is null && c.DictSelectorType is null && c.Length is > 0 and <= 200)) is { } title ? CodeGenNaming.Camelize(title.CSharpProperty) : null,
            // 主表行展开时每张明细表取的条数
            ["DetailPageSize"] = DetailPageSize,
            ["EnabledActions"] = context.Actions.ToList(),
            ["CanCreate"] = context.Can(CodeGenActions.Create),
            ["CanUpdate"] = context.Can(CodeGenActions.Update),
            ["CanDelete"] = context.Can(CodeGenActions.Delete),
            ["CanExport"] = context.Can(CodeGenActions.Export),
            ["CanImport"] = context.Can(CodeGenActions.Import),
            ["CanStatus"] = context.StatusColumn is not null,
            ["CanPrint"] = context.Can(CodeGenActions.Print),
            ["IsTree"] = context.TreeParentColumn is not null,
            ["PrimaryKey"] = context.PrimaryKey is null ? null : byName[context.PrimaryKey],
            ["StatusColumn"] = context.StatusColumn is null ? null : byName[context.StatusColumn],
            // 生成器在实体里出的启停枚举名（整数状态列没选枚举时），没有为空
            ["StatusEnum"] = context.StatusColumn?.Enum is { IsGenerated: true } statusEnum ? statusEnum.ShortName : null,
            ["TreeParentColumn"] = context.TreeParentColumn is null ? null : byName[context.TreeParentColumn],
            ["TreeNameColumn"] = context.TreeNameColumn is null ? null : byName[context.TreeNameColumn],
            ["Columns"] = columns,
            ["BusinessColumns"] = context.Columns.Where(static c => c.IsBusiness).Select(c => byName[c]).ToList(),
            ["UniqueColumns"] = context.Columns.Where(static c => c.IsBusiness && c.IsUnique).Select(c => byName[c]).ToList(),
            ["CreateColumns"] = context.Columns.Where(static c => c.IsBusiness && c.IsInsert).Select(c => byName[c]).ToList(),
            ["UpdateColumns"] = context.Columns.Where(static c => c.IsBusiness && c.IsEdit).Select(c => byName[c]).ToList(),
            ["CreateUniqueColumns"] = context.Can(CodeGenActions.Create) ? context.Columns.Where(static c => c.IsBusiness && c.IsUnique && c.IsInsert).Select(c => byName[c]).ToList() : [],
            ["UpdateUniqueColumns"] = context.Can(CodeGenActions.Update) ? context.Columns.Where(static c => c.IsBusiness && c.IsUnique && c.IsEdit).Select(c => byName[c]).ToList() : [],
            ["QueryableColumns"] = context.Columns.Where(IsQueryable).Select(c => byName[c]).ToList(),
            ["SortableColumns"] = context.Columns.Where(static c => c.IsBusiness && Base(c) != "byte[]").Select(c => byName[c]).ToList(),
            // 明细表按外键筛选（主表页面取明细），外键列本身没开等值查询时另加一条
            ["MasterFilterColumn"] = context.MasterTable is { } master && context.Columns.FirstOrDefault(c => c.ColumnName == master.ForeignKeyColumn) is { } foreignKey && !(IsQueryable(foreignKey) && Operators(foreignKey).Contains("eq")) ? byName[foreignKey] : null,
            ["PrintFields"] = context.Columns.Where(static c => c.IsBusiness && Base(c) != "byte[]").Select(PrintField).ToList(),
            ["PrintSampleJson"] = PrintSample(context),
            ["RelationColumns"] = context.Columns.Where(static c => c.IsBusiness && c.Relation is not null).Select(c => byName[c]).ToList(),
            ["HasRelations"] = context.Columns.Any(static c => c.IsBusiness && c.Relation is not null),
            ["KeywordColumns"] = context.Columns.Where(static c => IsQueryable(c) && c.QueryType is CodeGenQueryType.Like or CodeGenQueryType.LikeLeft or CodeGenQueryType.LikeRight && Base(c) == "string").Select(c => byName[c]).ToList(),
            ["MasterTable"] = context.MasterTable is null ? null : Related(context.MasterTable),
            ["DetailTables"] = context.DetailTables.Select(Related).ToList(),
            ["HasDetailTables"] = context.DetailTables.Count > 0,
            ["ReferencedPackages"] = context.ReferencedPackages.ToList(),
            ["JsonTypes"] = items.JsonTypes.ToList(),
            ["PageIcon"] = CodeGenRegistration.PageIcon,
            ["PageOrder"] = CodeGenRegistration.PageOrder,
            ["Operations"] = items.Operations.Select(o => Object(new Dictionary<string, object?>
            {
                ["Id"] = o.Id,
                ["Verb"] = o.Verb,
                ["ClassName"] = o.ClassName,
                ["DescriptionConst"] = o.DescriptionConst,
                ["PermissionConst"] = o.PermissionConst,
                ["Key"] = o.Key,
                ["Column"] = o.Column is null ? null : byName[o.Column],
            })).ToList(),
            ["Permissions"] = items.Permissions.Select(p => Object(new Dictionary<string, object?>
            {
                ["Action"] = p.Action,
                ["ConstName"] = p.ConstName,
                ["Code"] = p.Code,
                ["Audited"] = p.Audited,
                ["Name"] = CodeGenPhrases.Text($"perm.{p.Action}.name", "en-US", ("name", context.DisplayName)),
                ["Description"] = CodeGenPhrases.Text($"perm.{p.Action}.description", "en-US", ("name", context.DisplayName)),
                // 文档注释用中文说明，句末不加「。」（说明文案本身是带句号的消息）
                ["Summary"] = CodeGenItems.PhraseOf(CodeGenPhrases.Text($"perm.{p.Action}.description", "zh-CN", ("name", context.DisplayName))),
            })).ToList(),
            ["Errors"] = items.Errors.Select(static e => Object(new Dictionary<string, object?>
            {
                ["ConstName"] = e.ConstName,
                ["Kind"] = e.Kind,
                ["Code"] = e.Code,
                ["Messages"] = e.Messages.Select(static m => Object(new Dictionary<string, object?> { ["ConstName"] = m.ConstName, ["Key"] = m.Key })).ToList(),
            })).ToList(),
        });
        RegisterFilters(model);
        return model;
    }

    /// <summary>
    /// 把一组值装成模板对象
    /// </summary>
    /// <remarks>
    /// 成员都是只读，模板改不了传进去的变量
    /// </remarks>
    /// <param name="values">变量名到值</param>
    /// <returns>模板对象</returns>
    private static ScriptObject Object(Dictionary<string, object?> values)
    {
        var result = new ScriptObject();
        foreach (var (key, value) in values)
        {
            result.SetValue(key, value, readOnly: true);
        }

        return result;
    }

    /// <summary>
    /// 登记模板里能用的过滤器
    /// </summary>
    /// <remarks>
    /// 转义过滤器按插值点所在的语法选用，另有命名换算（<c>kebab</c>、<c>snake</c>、<c>camel</c>）与导入名排序
    /// </remarks>
    /// <param name="model">模板变量，过滤器登记在它上面</param>
    private static void RegisterFilters(ScriptObject model)
    {
        model.Import("cs_string", new Func<string?, string>(CodeGenTextEscaper.CSharpString));
        model.Import("xml_doc", new Func<string?, string>(CodeGenTextEscaper.XmlDoc));
        model.Import("ts_string", new Func<string?, string>(CodeGenTextEscaper.TsString));
        model.Import("html_attr", new Func<string?, string>(CodeGenTextEscaper.HtmlAttribute));
        model.Import("html_text", new Func<string?, string>(CodeGenTextEscaper.HtmlText));
        model.Import("block_comment", new Func<string?, string>(CodeGenTextEscaper.BlockComment));
        model.Import("html_comment", new Func<string?, string>(CodeGenTextEscaper.HtmlComment));
        model.Import("i18n_message", new Func<string?, string>(CodeGenTextEscaper.I18nMessage));
        model.Import("js_literal", new Func<string?, string>(CodeGenTextEscaper.JsLiteral));
        model.Import("select_options", new Func<string?, string?, string?, int, string>(CodeGenTextEscaper.SelectOptions));
        model.Import("kebab", new Func<string?, string>(static v => CodeGenNaming.Kebabize(v ?? string.Empty)));
        model.Import("snake", new Func<string?, string>(static v => CodeGenNaming.Snakeize(v ?? string.Empty)));
        model.Import("camel", new Func<string?, string>(static v => CodeGenNaming.Camelize(v ?? string.Empty)));
        // 按名字排序（不分大小写，同前端 lint 的导入排序）
        model.Import("sort_names", new Func<IEnumerable<object>?, List<string>>(static v => [.. (v ?? []).Select(static o => o?.ToString() ?? string.Empty).Order(StringComparer.OrdinalIgnoreCase)]));
    }

    /// <summary>
    /// 去掉可空标记的 C# 类型
    /// </summary>
    /// <param name="column">列</param>
    /// <returns>类型名，不带 <c>?</c></returns>
    private static string Base(CodeGenColumnModel column) => column.CSharpType.TrimEnd('?');

    /// <summary>
    /// 某个操作的权限码
    /// </summary>
    /// <param name="items">要登记的操作、权限码与错误码</param>
    /// <param name="action">操作键</param>
    /// <returns>没生成这个操作为空串</returns>
    private static string PermissionOf(CodeGenItems items, string action) => items.Permissions.FirstOrDefault(p => p.Action == action)?.Code ?? string.Empty;

    /// <summary>
    /// 列能否作为查询条件
    /// </summary>
    /// <param name="column">列</param>
    /// <returns>是业务列、勾了可查询且不是二进制为真</returns>
    private static bool IsQueryable(CodeGenColumnModel column) => column.IsBusiness && column.IsQuery && Base(column) != "byte[]";

    /// <summary>
    /// 是否日期或日期时间列
    /// </summary>
    /// <remarks>
    /// 控件与 C# 类型有一个是就算
    /// </remarks>
    /// <param name="column">列</param>
    /// <returns>是日期或日期时间为真</returns>
    private static bool IsDate(CodeGenColumnModel column)
        => column.HtmlType is CodeGenHtmlType.DatePicker or CodeGenHtmlType.DateTimePicker || Base(column) is "DateTimeOffset" or "DateTime" or "DateOnly";

    /// <summary>
    /// 主从关系里的另一张表 → 模板变量
    /// </summary>
    /// <param name="table">主表或明细表</param>
    /// <returns>模板对象</returns>
    private static ScriptObject Related(CodeGenRelatedTable table) => Object(new Dictionary<string, object?>
    {
        ["I18nPrefix"] = $"{table.ModuleCode}.{table.Resource.Replace('-', '_')}",
        ["Columns"] = table.Columns.Select(c => Column(c)).ToList(),
        ["TableName"] = table.TableName,
        ["DisplayName"] = table.DisplayName,
        ["ClassName"] = table.ClassName,
        ["ClassNameCamel"] = CodeGenNaming.Camelize(table.ClassName),
        ["ClassNameKebab"] = CodeGenNaming.Kebabize(table.ClassName),
        ["Resource"] = table.Resource,
        ["ResourceCamel"] = CodeGenNaming.Camelize(CodeGenNaming.Pascalize(table.Resource)),
        ["ModuleCode"] = table.ModuleCode,
        ["ForeignKeyColumn"] = table.ForeignKeyColumn,
        ["ForeignKeyProperty"] = table.ForeignKeyProperty,
        ["ForeignKeyField"] = CodeGenNaming.Camelize(table.ForeignKeyProperty),
    });

    /// <summary>
    /// 列 → 模板变量
    /// </summary>
    /// <remarks>
    /// 判据收在这里，几份模板共用，不各写一套
    /// </remarks>
    /// <param name="column">列</param>
    /// <param name="isTreeParent">是否树表的上级列，前端按树形选择渲染它</param>
    /// <returns>模板对象</returns>
    private static ScriptObject Column(CodeGenColumnModel column, bool isTreeParent = false)
    {
        var type = Base(column);
        var isString = type == "string";
        var nullable = column.CSharpType.EndsWith('?');
        var enumFacts = column.Enum;
        var qualified = enumFacts is null ? type : $"{enumFacts.Namespace}.{enumFacts.ShortName}";
        var queryable = IsQueryable(column);
        var isDate = IsDate(column);
        // 没有长度或超过上限的字符列按长文本，不出长度限制
        var isLongText = isString && column.Length is not (> 0 and <= MaxStringLength);
        var values = new Dictionary<string, object?>
        {
            ["ColumnName"] = column.ColumnName,
            ["ColumnComment"] = column.ColumnComment,
            ["Label"] = CodeGenItems.LabelOf(column),
            ["DbType"] = column.DbType,
            ["CSharpType"] = column.CSharpType,
            ["CSharpTypeBase"] = type,
            // 枚举不在生成的命名空间里，写全名免得少 using
            ["CSharpTypeQualified"] = nullable ? qualified + "?" : qualified,
            ["CSharpTypeQualifiedBase"] = qualified,
            ["CSharpProperty"] = column.CSharpProperty,
            ["PropertySnake"] = CodeGenNaming.Snakeize(column.CSharpProperty),
            ["Field"] = CodeGenNaming.Camelize(column.CSharpProperty),
            ["TsType"] = column.TsType,
            ["IsString"] = isString,
            ["IsGuid"] = type == nameof(Guid),
            ["IsBool"] = type == "bool",
            ["IsBinary"] = type == "byte[]",
            ["IsDate"] = isDate,
            ["IsEnum"] = enumFacts is not null,
            ["IsNumeric"] = type is "int" or "long" or "short" or "byte" or "decimal" or "double" or "float",
            ["IsValueType"] = !isString && type != "byte[]",
            ["IsNullableType"] = nullable,
            ["IsLongText"] = isLongText,
            ["StringLength"] = isString && !isLongText ? column.Length : null,
            ["IsPrimaryKey"] = column.IsPrimaryKey,
            ["IsIdentity"] = column.IsIdentity,
            ["IsNullable"] = column.IsNullable,
            ["IsRequired"] = column.IsRequired,
            ["IsUnique"] = column.IsBusiness && column.IsUnique,
            ["IsBaseColumn"] = column.IsBaseColumn,
            ["IsBusiness"] = column.IsBusiness,
            ["InList"] = column.IsBusiness && column.IsList,
            ["InCreate"] = column.IsBusiness && column.IsInsert,
            ["InUpdate"] = column.IsBusiness && column.IsEdit,
            ["InForm"] = column.IsBusiness && (column.IsInsert || column.IsEdit),
            ["IsQueryable"] = queryable,
            // 后端筛选白名单的运算符：日期一律按区间，模糊查询是 contains，其余按查询方式
            ["FilterOperators"] = queryable ? Operators(column) : new List<string>(),
            // 筛选值的解析：生成 Parse<属性>(string text, out T value) 的方法体
            ["Parser"] = Parser(column, qualified),
            // 请求参数的校验特性（带尾随空格，没有为空）
            ["RequestAttributes"] = RequestAttributes(column, type, nullable, isLongText),
            // 请求值写进实体时的取值：文本去首尾空白，可空文本空白即空
            ["Assign"] = type == "string" ? (nullable ? $"string.IsNullOrWhiteSpace({column.CSharpProperty}) ? null : {column.CSharpProperty}.Trim()" : $"{column.CSharpProperty}.Trim()") : column.CSharpProperty,
            ["IsSortable"] = column.IsBusiness && type != "byte[]",
            ["Length"] = column.Length,
            ["DecimalDigits"] = column.DecimalDigits,
            ["HtmlType"] = column.HtmlType.ToString(),
            ["QueryType"] = column.QueryType.ToString(),
            ["DictSelectorType"] = column.DictSelectorType?.ToString(),
            ["DictCode"] = column.DictCode,
            ["EnumTypeName"] = column.EnumTypeName,
            ["EnumShortName"] = enumFacts?.ShortName,
            ["EnumNamespace"] = enumFacts?.Namespace,
            ["EnumDefaultMember"] = enumFacts?.DefaultMember,
            ["ConstValues"] = column.ConstValues,
            ["Relation"] = column.Relation is not { } relation || !column.IsBusiness ? null : Object(new Dictionary<string, object?>
            {
                ["ClassName"] = relation.ClassName,
                ["EntityTypeQualified"] = relation.EntityTypeQualified,
                ["TableName"] = relation.TableName,
                ["Label"] = relation.Label,
                ["LabelProperty"] = relation.LabelProperty,
                ["ParentProperty"] = relation.ParentProperty,
                ["IsTree"] = relation.IsTree,
                // 契约客户端上的选项方法（<资源>.<列>-options）
                ["OptionsMethod"] = CodeGenNaming.Camelize(column.CSharpProperty) + "Options",
            }),
        };

        // 前端模板用的判据（控件、表单取值、搜索方式）
        foreach (var (key, value) in CodeGenFrontendFacts.Of(column, queryable ? Operators(column) : [], isTreeParent))
        {
            values[key] = value;
        }

        return Object(values);
    }

    /// <summary>
    /// 列允许的筛选运算符
    /// </summary>
    /// <remarks>
    /// 生成的后端按它列筛选白名单，前端按它定搜索方式
    /// </remarks>
    /// <param name="column">列</param>
    /// <returns>运算符，至少一个</returns>
    private static List<string> Operators(CodeGenColumnModel column)
    {
        var type = Base(column);
        var comparable = type is not ("string" or "bool" or nameof(Guid)) && column.Enum is null;
        // 日期列不管配了什么查询方式都按区间，能比大小的列选了区间也是
        if (IsDate(column) || (column.QueryType == CodeGenQueryType.Between && comparable))
        {
            return ["ge", "le"];
        }

        // 模糊、左模糊与右模糊都按包含查
        if (type == "string" && column.QueryType is CodeGenQueryType.Like or CodeGenQueryType.LikeLeft or CodeGenQueryType.LikeRight)
        {
            return ["contains"];
        }

        // 文本、布尔、Guid 与枚举没有大小比较，退回等值
        var single = column.QueryType switch
        {
            CodeGenQueryType.NotEqual => "ne",
            CodeGenQueryType.GreaterThan when comparable => "gt",
            CodeGenQueryType.GreaterThanOrEqual when comparable => "ge",
            CodeGenQueryType.LessThan when comparable => "lt",
            CodeGenQueryType.LessThanOrEqual when comparable => "le",
            CodeGenQueryType.In or CodeGenQueryType.NotIn when type != "bool" => "in",
            _ => "eq",
        };

        // 选项列另收多选
        return single == "eq" && column.DictSelectorType is not null && type != "bool" ? ["eq", "in"] : [single];
    }

    /// <summary>
    /// 筛选值的解析表达式
    /// </summary>
    /// <remarks>
    /// 生成 <c>Parse&lt;属性&gt;(string text, out T value)</c> 的方法体，按列的类型选
    /// </remarks>
    /// <param name="column">列</param>
    /// <param name="qualified">值的类型，枚举带命名空间</param>
    /// <returns>C# 布尔表达式，解析成功为真</returns>
    private static string Parser(CodeGenColumnModel column, string qualified) => Base(column) switch
    {
        _ when column.Enum is not null => "Enum.TryParse(text, ignoreCase: true, out value) && Enum.IsDefined(value)",
        "string" => "(value = text) is not null",
        nameof(Guid) => "Guid.TryParse(text, out value)",
        "bool" => "bool.TryParse(text, out value)",
        "DateTimeOffset" => "DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out value)",
        "DateTime" => "DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out value)",
        "DateOnly" => "DateOnly.TryParse(text, CultureInfo.InvariantCulture, out value)",
        "TimeSpan" => "TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out value)",
        _ => $"{qualified}.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out value)",
    };

    /// <summary>
    /// 请求参数的校验特性
    /// </summary>
    /// <param name="column">列</param>
    /// <param name="type">去掉可空标记的 C# 类型</param>
    /// <param name="nullable">属性是否可空</param>
    /// <param name="isLongText">是否长文本，是就不限长度</param>
    /// <returns>带尾随空格的特性，没有为空串</returns>
    private static string RequestAttributes(CodeGenColumnModel column, string type, bool nullable, bool isLongText)
    {
        var attributes = new List<string>();

        // 文本只在勾了必填时要求非空（非空列留空发空串）；可空的值类型勾了必填即不能为空
        if (column.IsRequired && (type == "string" || nullable))
        {
            attributes.Add("Required");
        }

        if (type == "string" && !isLongText && column.Length is { } length)
        {
            attributes.Add($"StringLength({length})");
        }

        return attributes.Count == 0 ? string.Empty : $"[{string.Join(", ", attributes)}] ";
    }

    /// <summary>
    /// 打印数据源的一个字段
    /// </summary>
    /// <param name="column">列</param>
    /// <returns>模板对象：键、显示名、是否图片与输入类型</returns>
    private static ScriptObject PrintField(CodeGenColumnModel column)
    {
        var type = Base(column);
        // 输入类型先看控件，控件看不出再看 C# 类型
        var input = column.HtmlType switch
        {
            CodeGenHtmlType.DatePicker => "date",
            CodeGenHtmlType.DateTimePicker => "datetime",
            CodeGenHtmlType.Textarea => "textarea",
            _ when type == "bool" => "boolean",
            _ when IsNumber(type) => "number",
            _ when IsDate(column) => "datetime",
            _ => "text",
        };
        return Object(new Dictionary<string, object?>
        {
            ["Key"] = CodeGenNaming.Camelize(column.CSharpProperty),
            ["Label"] = CodeGenItems.LabelOf(column),
            ["IsImage"] = column.HtmlType == CodeGenHtmlType.ImageUpload,
            ["InputType"] = input,
        });
    }

    /// <summary>
    /// 是否数值类型
    /// </summary>
    /// <param name="type">去掉可空标记的 C# 类型</param>
    /// <returns>整数、小数与浮点为真</returns>
    private static bool IsNumber(string type) => type is "int" or "long" or "short" or "byte" or "decimal" or "double" or "float";

    /// <summary>
    /// 打印数据源的样例数据
    /// </summary>
    /// <remarks>
    /// 用作设计器预览与样例表单的初值；选项、布尔与日期按显示文本给（打印时已换成文本）
    /// </remarks>
    /// <param name="context">生成上下文</param>
    /// <returns>JSON 对象文本</returns>
    private static string PrintSample(CodeGenContext context)
    {
        using var buffer = new MemoryStream();
        using (var writer = new System.Text.Json.Utf8JsonWriter(buffer, new System.Text.Json.JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            foreach (var column in context.Columns.Where(static c => c.IsBusiness && Base(c) != "byte[]"))
            {
                var key = CodeGenNaming.Camelize(column.CSharpProperty);
                var type = Base(column);
                // 纯数值列给数字；绑了选项的数值列打印的是选项文本，往下按文本给
                if (IsNumber(type) && column.DictSelectorType is null)
                {
                    writer.WriteNumber(key, 1);
                    continue;
                }

                writer.WriteString(key, column.HtmlType switch
                {
                    CodeGenHtmlType.ImageUpload => "/favicon.png",
                    CodeGenHtmlType.DatePicker => "2026-01-01",
                    _ when IsDate(column) => "2026-01-01 08:00:00",
                    _ when type == "bool" => "是",
                    _ => "示例" + CodeGenItems.LabelOf(column),
                });
            }

            // 创建时间是基类的列，不在上面的业务列里，单独补
            writer.WriteString("createdAt", "2026-01-01 08:00:00");
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }
}
