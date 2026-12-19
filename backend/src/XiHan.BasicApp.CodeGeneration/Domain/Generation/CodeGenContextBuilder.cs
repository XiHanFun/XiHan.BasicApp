// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.CodeDom.Compiler;
using System.Reflection;
using System.Text.RegularExpressions;
using XiHan.BasicApp.CodeGeneration.Domain.Entities;
using XiHan.BasicApp.CodeGeneration.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.Abstractions.Schema;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.CodeGeneration.Domain.Generation;

/// <summary>
/// 由表配置与列配置建出生成的上下文
/// </summary>
/// <remarks>
/// 树表、主从与关联的结构字段在这里解析成列模型，解析不出来即报错、不静默降级（否则模板渲染出引用了不存在属性的代码，要到编译时才暴露）
/// 主键是 Guid，树表的父级列与关联列要 <c>Guid</c>；状态切换要一列启停枚举（有 <c>Active</c> 与 <c>Disabled</c>），新建实体时属性名为 <c>Status</c>、没选枚举的整数列由生成器在实体里出 <c>&lt;类&gt;Status</c>；
/// 包名、资源名、权限码与页面码由包的命名空间与类名推出，页面登记在包的 <c>Pages</c> 里
/// </remarks>
/// <param name="tableService">表配置服务</param>
/// <param name="tables">表配置仓储</param>
/// <param name="entities">框架登记的实体</param>
/// <param name="enums">枚举目录</param>
public sealed partial class CodeGenContextBuilder(CodeGenTableService tableService, IRepository<SysCodeGenTable, Guid> tables, IEntityCatalog entities, CodeGenEnumCatalog enums)
{
    /// <summary>
    /// 生成器给它产出的实体打的工具名：据此区分生成的与手写的
    /// </summary>
    public const string GeneratedCodeTool = "XiHan.CodeGen";

    private const string AppPrefix = "XiHan.BasicApp.";

    /// <summary>
    /// 建出上下文
    /// </summary>
    /// <param name="tableId">表配置 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>上下文；配置有一处不合规即失败，并说明是哪一列</returns>
    public async Task<Result<CodeGenContext>> BuildAsync(Guid tableId, CancellationToken cancellationToken)
    {
        if (!(await tableService.FindAsync(tableId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var table))
        {
            return CodeGenTableService.NotFound(tableId);
        }

        var mappings = await entities.ListAsync(cancellationToken).ConfigureAwait(false);
        var columns = (await tableService.ColumnsOfAsync(table.Id, cancellationToken).ConfigureAwait(false)).Select(Model).ToList();

        // 表由手写实体建出：沿用它，类名要一致
        var existing = HandWrittenEntity(table, mappings);
        if (existing is not null && !string.Equals(existing.Name, table.ClassName, StringComparison.Ordinal))
        {
            return Invalid(CodeGenerationMessages.GenerateClassMismatch, ("table", table.TableName), ("entity", existing.FullName), ("expected", existing.Name));
        }

        if (!NamesOf(table).TryGetValue(out var names))
        {
            return NamesOf(table).Error!;
        }

        // 勾选的操作：没配取缺省集合，只勾导入不勾新建的不合规
        var actions = CodeGenActions.Normalize(table.EnabledActions);
        if (!CodeGenActions.IsValid([.. actions]))
        {
            return Error.Validation(CodeGenerationErrors.ActionsConflict, CodeGenerationMessages.ActionsConflict);
        }

        var context = new CodeGenContext
        {
            Table = table,
            Namespace = names.Namespace,
            ModuleName = names.Module,
            ModuleCode = names.Module.ToLowerInvariant(),
            Resource = ResourceOf(table.ClassName),
            ResourcePascal = CodeGenNaming.Pascalize(ResourceOf(table.ClassName)),
            DisplayName = DisplayNameOf(table),
            EntityNamespace = existing?.Namespace ?? names.Namespace + ".Domain.Entities",
            ExistingEntity = existing,
            Actions = actions,
            Columns = columns,
            PrimaryKey = columns.FirstOrDefault(static c => c.IsPrimaryKey) ?? columns.FirstOrDefault(c => string.Equals(c.ColumnName, table.PrimaryKeyColumn, StringComparison.OrdinalIgnoreCase)),
        };

        // 依次核对选项来源、关联、唯一列，再找出状态列与树的结构列，有一处不对就停
        var checks = ValidateSelectors(columns)
            ?? await ResolveRelationsAsync(table, columns, mappings, cancellationToken).ConfigureAwait(false)
            ?? ValidateUnique(columns)
            ?? (context.Can(CodeGenActions.Status) ? ResolveStatus(table, context) : null)
            ?? (table.TemplateType == CodeGenTemplateType.Tree ? ResolveTree(table, context) : null);
        if (checks is not null)
        {
            return checks;
        }

        // 主从模式的表是明细表，要找得到它的主表
        if (table.TemplateType == CodeGenTemplateType.MasterDetail)
        {
            var master = await ResolveMasterAsync(table, columns, cancellationToken).ConfigureAwait(false);
            if (!master.TryGetValue(out var masterTable))
            {
                return master.Error!;
            }

            context.MasterTable = masterTable;
        }

        // 以本表为主表的明细表：与本表自己的生成模式无关；外键没配好的跳过（主表照常生成）
        context.DetailTables = await DetailTablesAsync(table, cancellationToken).ConfigureAwait(false);
        // 枚举与关联目标在别的业务包里的，生成的工程要引用那些包
        context.ReferencedPackages = columns
            .Where(static c => c.IsBusiness)
            .SelectMany(static c => new[] { c.Enum?.Assembly, c.Relation?.EntityAssembly })
            .Where(a => a is not null && a.StartsWith(AppPrefix, StringComparison.Ordinal) && a != names.Namespace && a is not (AppPrefix + "Contracts" or AppPrefix + "Runtime"))
            .Select(static a => a!)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        return context;
    }

    /// <summary>
    /// 类名的资源名：kebab 写法、末段取复数（如 <c>SalesOrder</c> → <c>sales-orders</c>）
    /// </summary>
    /// <param name="className">类名</param>
    /// <returns>资源名</returns>
    public static string ResourceOf(string className)
    {
        // 只把最后一个词变复数，前面的词原样
        var kebab = CodeGenNaming.Kebabize(className);
        var dash = kebab.LastIndexOf('-');
        var (head, last) = dash < 0 ? (string.Empty, kebab) : (kebab[..(dash + 1)], kebab[(dash + 1)..]);
        return head + Plural(last);
    }

    /// <summary>
    /// 界面上的业务对象名
    /// </summary>
    /// <remarks>
    /// 业务名，没有即表注释，再没有即类名；都去掉句末标点（<see cref="CodeGenItems.PhraseOf"/>，导入时业务名取的就是表注释）
    /// </remarks>
    /// <param name="table">表配置</param>
    /// <returns>业务对象名</returns>
    public static string DisplayNameOf(SysCodeGenTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return CodeGenItems.PhraseOf(table.BusinessName) ?? CodeGenItems.PhraseOf(table.TableComment) ?? table.ClassName;
    }

    /// <summary>
    /// 包的命名空间与短名
    /// </summary>
    /// <remarks>
    /// 命名空间没填按 <c>XiHan.BasicApp.&lt;包名&gt;</c>，包名没填取命名空间末段
    /// </remarks>
    /// <param name="table">表配置</param>
    /// <returns>命名空间与短名；哪个写法不合规就失败</returns>
    public static Result<(string Namespace, string Module)> NamesOf(SysCodeGenTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        // 两个互相推：有一个就能补出另一个，补完再查写法
        var ns = CodeGenDataSourceService.Trimmed(table.Namespace);
        var module = CodeGenDataSourceService.Trimmed(table.ModuleName);
        module ??= ns?[(ns.LastIndexOf('.') + 1)..];
        if (module is null || !ModulePattern().IsMatch(module))
        {
            return Invalid(CodeGenerationMessages.GenerateModuleInvalid, ("module", module ?? string.Empty));
        }

        ns ??= AppPrefix + module;
        return NamespacePattern().IsMatch(ns) ? (ns, module) : Invalid(CodeGenerationMessages.GenerateNamespaceInvalid, ("namespace", ns));
    }

    /// <summary>
    /// 生成配置不合规的错误
    /// </summary>
    /// <param name="message">消息键</param>
    /// <param name="arguments">消息参数</param>
    /// <returns>校验错误</returns>
    private static Error Invalid(string message, params (string Name, object? Value)[] arguments)
        => Error.Validation(CodeGenerationErrors.GenerationInvalid, message, MessageArguments.Of(arguments));

    /// <summary>
    /// 英文单词的复数
    /// </summary>
    /// <remarks>
    /// 按常见规则变，不认不规则名词
    /// </remarks>
    /// <param name="word">小写单词</param>
    /// <returns>复数</returns>
    private static string Plural(string word)
    {
        if (word.Length == 0)
        {
            return word;
        }

        // 辅音加 y 结尾的变 ies
        if (word.EndsWith('y') && word.Length > 1 && !"aeiou".Contains(word[^2], StringComparison.Ordinal))
        {
            return word[..^1] + "ies";
        }

        // s、x、z、ch、sh 结尾的加 es，其余加 s
        return word.EndsWith('s') || word.EndsWith('x') || word.EndsWith('z') || word.EndsWith("ch", StringComparison.Ordinal) || word.EndsWith("sh", StringComparison.Ordinal)
            ? word + "es"
            : word + "s";
    }

    /// <summary>
    /// 表对应的手写实体
    /// </summary>
    /// <remarks>
    /// 主库的表登记过实体、且不是生成器自己产出的才算，带 <c>GeneratedCode</c> 的照常重新生成
    /// </remarks>
    /// <param name="table">表配置</param>
    /// <param name="mappings">框架登记的全部实体</param>
    /// <returns>实体类型，没有为空</returns>
    private static Type? HandWrittenEntity(SysCodeGenTable table, IReadOnlyList<EntityMapping> mappings)
    {
        // 外部数据源的表不可能由本系统的实体建出
        if (table.DataSourceId is not null)
        {
            return null;
        }

        var entity = mappings.FirstOrDefault(m => string.Equals(m.Table, table.TableName, StringComparison.OrdinalIgnoreCase))?.EntityType;
        return entity is null || entity.GetCustomAttributes<GeneratedCodeAttribute>(inherit: false).Any(static a => a.Tool == GeneratedCodeTool) ? null : entity;
    }

    /// <summary>
    /// 把列配置换成生成用的列模型
    /// </summary>
    /// <param name="column">列配置</param>
    /// <returns>列模型；枚举解析得到才带上</returns>
    private CodeGenColumnModel Model(SysCodeGenTableColumn column)
    {
        var model = new CodeGenColumnModel
        {
            ColumnName = column.ColumnName,
            ColumnComment = column.ColumnComment,
            DbType = column.ColumnType,
            CSharpType = CodeGenDataSourceService.Trimmed(column.CSharpType) ?? "string",
            CSharpProperty = CodeGenDataSourceService.Trimmed(column.CSharpProperty) ?? CodeGenNaming.Pascalize(column.ColumnName),
            TsType = CodeGenDataSourceService.Trimmed(column.TsType) ?? "string",
            IsPrimaryKey = column.IsPrimaryKey,
            IsIdentity = column.IsIdentity,
            IsNullable = column.IsNullable,
            IsRequired = column.IsRequired,
            IsUnique = column.IsUnique,
            IsList = column.IsList,
            IsInsert = column.IsInsert,
            IsEdit = column.IsEdit,
            IsQuery = column.IsQuery,
            Length = column.ColumnLength,
            DecimalDigits = column.DecimalDigits,
            HtmlType = column.HtmlType,
            QueryType = column.QueryType,
            DictSelectorType = column.DictSelectorType,
            DictCode = column.DictCode,
            EnumTypeName = column.EnumTypeName,
            ConstValues = column.ConstValues,
            RelationTableId = column.RelationTableId,
            RelationLabelColumn = column.RelationLabelColumn,
            IsBaseColumn = CodeGenInference.IsBaseColumn(column.ColumnName),
        };

        // C# 类型等于解析出的枚举短名才接上（旧配置还是 int 的不被动改，重新同步之后才变）
        if (model.DictSelectorType == CodeGenDictSelectorType.EnumSelector
            && enums.TryResolve(model.EnumTypeName, out var facts)
            && string.Equals(model.CSharpType.TrimEnd('?'), facts.ShortName, StringComparison.Ordinal))
        {
            model.Enum = facts;
        }

        return model;
    }

    /// <summary>
    /// 核对列的选项来源
    /// </summary>
    /// <remarks>
    /// 系统字典按字典项编码存储，列要是文本、要有字典码
    /// 选了枚举的要解析得到、C# 类型就是它，解析不到即在生成前拦下（占位选项要到页面上才看得出）
    /// </remarks>
    /// <param name="columns">全部列</param>
    /// <returns>第一处不合规的错误，都合规为空</returns>
    private static Error? ValidateSelectors(IReadOnlyList<CodeGenColumnModel> columns)
    {
        // 选了枚举却没解析出来的
        var unresolved = columns.FirstOrDefault(static c => c.IsBusiness && c.DictSelectorType == CodeGenDictSelectorType.EnumSelector && c.Enum is null);
        if (unresolved is not null)
        {
            return Invalid(CodeGenerationMessages.GenerateEnumUnresolved, ("column", unresolved.ColumnName), ("enum", unresolved.EnumTypeName ?? string.Empty));
        }

        // 用系统字典的：字典码不能空，列类型要是文本
        foreach (var column in columns.Where(static c => c.IsBusiness && c.DictSelectorType == CodeGenDictSelectorType.DictSelector))
        {
            if (string.IsNullOrWhiteSpace(column.DictCode))
            {
                return Invalid(CodeGenerationMessages.GenerateDictCodeMissing, ("column", column.ColumnName));
            }

            if (column.CSharpType.TrimEnd('?') != "string")
            {
                return Invalid(CodeGenerationMessages.GenerateDictNotString, ("column", column.ColumnName), ("type", column.CSharpType));
            }
        }

        return null;
    }

    /// <summary>
    /// 解析关联列的目标，写到列模型上
    /// </summary>
    /// <param name="table">表配置</param>
    /// <param name="columns">全部列，解析出的关联写在列上</param>
    /// <param name="mappings">框架登记的全部实体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>第一处解析不出来的错误，都解析到为空</returns>
    private async Task<Error?> ResolveRelationsAsync(SysCodeGenTable table, IReadOnlyList<CodeGenColumnModel> columns, IReadOnlyList<EntityMapping> mappings, CancellationToken cancellationToken)
    {
        foreach (var column in columns.Where(static c => c.IsBusiness && c.DictSelectorType is CodeGenDictSelectorType.TableSelector or CodeGenDictSelectorType.TreeSelector))
        {
            // 关联列存的是目标行的主键，主键都是 Guid
            if (column.CSharpType.TrimEnd('?') != nameof(Guid))
            {
                return Invalid(CodeGenerationMessages.GenerateRelationNotGuid, ("column", column.ColumnName), ("type", column.CSharpType));
            }

            if (column.RelationTableId is not { } targetId)
            {
                return Invalid(CodeGenerationMessages.GenerateRelationTargetInvalid, ("column", column.ColumnName));
            }

            // 目标要是配置过的表，可以是本表自己
            var target = targetId == table.Id ? table : (await tables.FindAsync(targetId, cancellationToken).ConfigureAwait(false)).ValueOr(null!);
            if (target is null)
            {
                return Invalid(CodeGenerationMessages.GenerateRelationTargetInvalid, ("column", column.ColumnName));
            }

            var targetColumns = target.Id == table.Id ? columns : [.. (await tableService.ColumnsOfAsync(target.Id, cancellationToken).ConfigureAwait(false)).Select(Model)];
            var isTree = column.DictSelectorType == CodeGenDictSelectorType.TreeSelector;
            string? parentProperty = null;
            // 关联树：目标要是树表，并且父级列是 Guid
            if (isTree)
            {
                var parent = Find(targetColumns, target.TreeParentColumn);
                if (target.TemplateType != CodeGenTemplateType.Tree || parent is null || parent.CSharpType.TrimEnd('?') != nameof(Guid))
                {
                    return Invalid(CodeGenerationMessages.GenerateRelationTreeInvalid, ("column", column.ColumnName), ("target", target.TableName));
                }

                parentProperty = parent.CSharpProperty;
            }

            // 关联树的显示列缺省取目标树表的名称列
            var labelName = CodeGenDataSourceService.Trimmed(column.RelationLabelColumn) ?? (isTree ? target.TreeNameColumn : null);
            var label = Find(targetColumns, labelName);
            if (label is null || label.CSharpType.TrimEnd('?') != "string")
            {
                return Invalid(CodeGenerationMessages.GenerateRelationLabelInvalid, ("column", column.ColumnName), ("label", labelName ?? string.Empty));
            }

            // 目标表已有实体时用它的真实类型，否则按目标表配置推出它生成后的位置
            var targetEntity = HandWrittenEntity(target, mappings);
            var targetNames = NamesOf(target);
            if (targetEntity is null && targetNames.IsFailure)
            {
                return targetNames.Error!;
            }

            column.Relation = new CodeGenRelation
            {
                TableId = target.Id,
                TableName = target.TableName,
                Label = CodeGenItems.PhraseOf(target.TableComment) ?? target.ClassName,
                ClassName = target.ClassName,
                EntityTypeQualified = targetEntity?.FullName ?? $"{targetNames.ValueOrThrow().Namespace}.Domain.Entities.{target.ClassName}",
                EntityAssembly = targetEntity?.Assembly.GetName().Name ?? targetNames.ValueOrThrow().Namespace,
                LabelProperty = label.CSharpProperty,
                ParentProperty = parentProperty,
                IsTree = isTree,
            };
        }

        return null;
    }

    /// <summary>
    /// 核对唯一列的类型
    /// </summary>
    /// <remarks>
    /// 二进制与布尔列做不了唯一校验
    /// </remarks>
    /// <param name="columns">全部列</param>
    /// <returns>第一处不合规的错误，都合规为空</returns>
    private static Error? ValidateUnique(IReadOnlyList<CodeGenColumnModel> columns)
    {
        var column = columns.FirstOrDefault(static c => c.IsBusiness && c.IsUnique && (c.CSharpType.TrimEnd('?') is "bool" or "byte[]"));
        return column is null ? null : Invalid(CodeGenerationMessages.GenerateUniqueUnsupported, ("column", column.ColumnName), ("type", column.CSharpType));
    }

    /// <summary>
    /// 找出状态列，写到上下文上
    /// </summary>
    /// <remarks>
    /// 状态列是启停枚举的业务列：有属性名 <c>Status</c> 的取它，否则要恰好一列。行内启停按列表里的值切换，要进列表
    /// 一列也没有时，属性名为 <c>Status</c>、没选枚举的整数列由生成器在实体里出 <c>&lt;类&gt;Status</c>（<c>Active</c> 0、<c>Disabled</c> 1，同各包的状态枚举）；沿用已有实体时实体是手写的，不出
    /// </remarks>
    /// <param name="table">表配置</param>
    /// <param name="context">生成上下文，找到的状态列写进去</param>
    /// <returns>没有、有歧义或没进列表的错误，找到为空</returns>
    private static Error? ResolveStatus(SysCodeGenTable table, CodeGenContext context)
    {
        // 先收启停枚举的列；一列也没有再看能不能把整数的 Status 列改成生成的枚举
        var candidates = context.Columns.Where(static c => c.IsBusiness && c.Enum is { IsActiveDisabled: true }).ToList();
        if (candidates.Count == 0
            && context.ExistingEntity is null
            && context.Columns.FirstOrDefault(static c => c.IsBusiness && c.CSharpProperty == "Status" && string.IsNullOrWhiteSpace(c.EnumTypeName) && c.CSharpType.TrimEnd('?') is "int" or "long" or "short" or "byte") is { } integer)
        {
            integer.Enum = new CodeGenEnumFacts(table.ClassName + "Status", context.EntityNamespace, context.Namespace, ["Active", "Disabled"]) { IsGenerated = true };
            integer.CSharpType = integer.Enum.ShortName + (integer.CSharpType.EndsWith('?') ? "?" : string.Empty);
            candidates.Add(integer);
        }

        // 属性名叫 Status 的优先，否则只有恰好一列才不含糊
        var status = candidates.FirstOrDefault(static c => c.CSharpProperty == "Status") ?? (candidates.Count == 1 ? candidates[0] : null);
        if (status is null)
        {
            return candidates.Count == 0
                ? Invalid(CodeGenerationMessages.GenerateStatusMissing, ("table", table.TableName))
                : Invalid(CodeGenerationMessages.GenerateStatusAmbiguous, ("columns", string.Join(", ", candidates.Select(static c => c.ColumnName))));
        }

        if (!status.IsList)
        {
            return Invalid(CodeGenerationMessages.GenerateStatusNotListed, ("column", status.ColumnName));
        }

        context.StatusColumn = status;
        return null;
    }

    /// <summary>
    /// 找出树表的父级列与名称列，写到上下文上
    /// </summary>
    /// <remarks>
    /// 父级列要 Guid；名称列承载展开箭头、要进列表
    /// </remarks>
    /// <param name="table">表配置</param>
    /// <param name="context">生成上下文，找到的两列写进去</param>
    /// <returns>第一处不合规的错误，都找到为空</returns>
    private static Error? ResolveTree(SysCodeGenTable table, CodeGenContext context)
    {
        var parent = Find(context.Columns, table.TreeParentColumn);
        if (parent is null || parent.CSharpType.TrimEnd('?') != nameof(Guid))
        {
            return Invalid(CodeGenerationMessages.GenerateTreeParentInvalid, ("table", table.TableName), ("column", table.TreeParentColumn ?? string.Empty));
        }

        var name = Find(context.Columns, table.TreeNameColumn);
        if (name is null || !name.IsList)
        {
            return Invalid(CodeGenerationMessages.GenerateTreeNameInvalid, ("table", table.TableName), ("column", table.TreeNameColumn ?? string.Empty));
        }

        context.TreeParentColumn = parent;
        context.TreeNameColumn = name;
        return null;
    }

    /// <summary>
    /// 找出明细表的主表
    /// </summary>
    /// <param name="table">明细表的配置</param>
    /// <param name="columns">明细表的全部列</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>主表；主表不在、外键列没配或对不上即失败</returns>
    private async Task<Result<CodeGenRelatedTable>> ResolveMasterAsync(SysCodeGenTable table, IReadOnlyList<CodeGenColumnModel> columns, CancellationToken cancellationToken)
    {
        // 主表与指向它的外键列缺一不可
        var foreignKey = Find(columns, table.MasterForeignKey);
        var master = table.MasterTableId is { } masterId ? (await tables.FindAsync(masterId, cancellationToken).ConfigureAwait(false)).ValueOr(null!) : null;
        if (master is null || foreignKey is null)
        {
            return Invalid(CodeGenerationMessages.GenerateMasterInvalid, ("table", table.TableName));
        }

        var masterColumns = (await tableService.ColumnsOfAsync(master.Id, cancellationToken).ConfigureAwait(false)).Select(Model).ToList();
        return Related(master, masterColumns, foreignKey);
    }

    /// <summary>
    /// 以这张表为主表的明细表
    /// </summary>
    /// <param name="table">主表的配置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>明细表，按表名排序，没有为空</returns>
    private async Task<IReadOnlyList<CodeGenRelatedTable>> DetailTablesAsync(SysCodeGenTable table, CancellationToken cancellationToken)
    {
        var tableId = table.Id;
        var details = await tables.ListAsync(EntityQuery.All<SysCodeGenTable>().Where(new Specification<SysCodeGenTable>(t => t.MasterTableId == tableId)), cancellationToken).ConfigureAwait(false);
        var result = new List<CodeGenRelatedTable>(details.Count);
        foreach (var detail in details.OrderBy(static d => d.TableName, StringComparer.Ordinal))
        {
            var detailColumns = (await tableService.ColumnsOfAsync(detail.Id, cancellationToken).ConfigureAwait(false)).Select(Model).ToList();
            var foreignKey = Find(detailColumns, detail.MasterForeignKey);
            // 明细表自己没配好不该拦住主表，跳过它
            if (foreignKey is not null && NamesOf(detail).IsSuccess)
            {
                result.Add(Related(detail, detailColumns, foreignKey));
            }
        }

        return result;
    }

    /// <summary>
    /// 主从关系里另一张表的模型
    /// </summary>
    /// <param name="table">另一张表的配置</param>
    /// <param name="columns">另一张表的列</param>
    /// <param name="foreignKey">明细表里指向主表的外键列</param>
    /// <returns>模型</returns>
    private static CodeGenRelatedTable Related(SysCodeGenTable table, IReadOnlyList<CodeGenColumnModel> columns, CodeGenColumnModel foreignKey) => new()
    {
        TableId = table.Id,
        TableName = table.TableName,
        DisplayName = DisplayNameOf(table),
        ClassName = table.ClassName,
        Resource = ResourceOf(table.ClassName),
        ModuleCode = NamesOf(table).TryGetValue(out var names) ? names.Module.ToLowerInvariant() : string.Empty,
        ForeignKeyColumn = foreignKey.ColumnName,
        ForeignKeyProperty = foreignKey.CSharpProperty,
        Columns = columns,
    };

    /// <summary>
    /// 按列名找一列，不分大小写
    /// </summary>
    /// <param name="columns">在哪些列里找</param>
    /// <param name="name">列名，为空即没配</param>
    /// <returns>找到的列，没配或找不到为空</returns>
    private static CodeGenColumnModel? Find(IEnumerable<CodeGenColumnModel> columns, string? name)
        => string.IsNullOrWhiteSpace(name) ? null : columns.FirstOrDefault(c => string.Equals(c.ColumnName, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 包名的写法：字母开头的字母与数字
    /// </summary>
    /// <returns>正则</returns>
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9]*$")]
    private static partial Regex ModulePattern();

    /// <summary>
    /// 命名空间的写法：点分的标识符
    /// </summary>
    /// <returns>正则</returns>
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$")]
    private static partial Regex NamespacePattern();
}
