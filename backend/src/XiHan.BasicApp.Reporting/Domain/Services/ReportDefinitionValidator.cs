// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Domain.Services;

/// <summary>
/// 报表定义 JSON 的保存校验
/// </summary>
/// <remarks>
/// 结构（<c>REPORTING_VALIDATION_002</c>）：根是对象、<c>schemaVersion</c> 为 1、<c>id</c> 非空、<c>datasets</c> 是数组且 <c>id</c> 不重复、<c>body.type</c> 是 table / group / crosstab / dashboard 之一；
/// 数据集（<c>REPORTING_VALIDATION_003</c>）：每个都已登记且在报表所在的一侧提供，没写 <c>formula</c> 的字段都在登记的字段里且类型一致，参数是登记的参数的子集且类型与多选一致；
/// 向租户开放的全局报表只能用两侧都有或租户一侧的数据集（<c>REPORTING_VALIDATION_008</c>）。视图、卡片与计算字段的写法交给前端的报表核心校验，后端原样保存
/// </remarks>
/// <param name="registry">数据集注册表</param>
public sealed class ReportDefinitionValidator(ReportDatasetRegistry registry)
{
    /// <summary>
    /// 支持的报表定义版本
    /// </summary>
    public const int SchemaVersion = 1;

    private static readonly Dictionary<string, ReportBodyType> _bodies = new(StringComparer.Ordinal)
    {
        ["table"] = ReportBodyType.Table,
        ["group"] = ReportBodyType.Group,
        ["crosstab"] = ReportBodyType.Crosstab,
        ["dashboard"] = ReportBodyType.Dashboard,
    };

    /// <summary>
    /// 核对一份报表定义
    /// </summary>
    /// <param name="json">报表定义 JSON</param>
    /// <param name="side">报表所在的一侧</param>
    /// <param name="openToTenants">是向租户开放的全局报表</param>
    /// <returns>主体种类与用到的数据集编码（按编码排序）</returns>
    public Result<ReportDefinitionInfo> Validate(string json, string side, bool openToTenants)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            // 先核对整体结构，哪一条不符就报哪一条，后面的不再看
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Invalid(ReportingMessages.ReportJsonRoot);
            }

            if (!root.TryGetProperty("schemaVersion", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetDouble(out var number) || number != SchemaVersion)
            {
                return Invalid(ReportingMessages.ReportJsonSchemaVersion);
            }

            if (!root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
            {
                return Invalid(ReportingMessages.ReportJsonId);
            }

            if (!root.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Object
                || !body.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || !_bodies.TryGetValue(type.GetString()!, out var bodyType))
            {
                return Invalid(ReportingMessages.ReportJsonBody);
            }

            if (!root.TryGetProperty("datasets", out var datasets) || datasets.ValueKind != JsonValueKind.Array)
            {
                return Invalid(ReportingMessages.ReportJsonDatasets);
            }

            // 再逐个核对数据集，编码收进 codes：既用来查重，也是最后交回的排序结果
            var codes = new SortedSet<string>(StringComparer.Ordinal);
            var index = 0;
            foreach (var dataset in datasets.EnumerateArray())
            {
                index++;
                var problem = CheckDataset(dataset, index, side, openToTenants, codes);
                if (problem is not null)
                {
                    return problem;
                }
            }

            return new ReportDefinitionInfo(bodyType, [.. codes]);
        }
        catch (JsonException)
        {
            // 连 JSON 都不是：解析时抛出，同样按结构错误报
            return Invalid(ReportingMessages.ReportJsonSyntax);
        }
    }

    /// <summary>
    /// 核对一个数据集，并把它的编码收进 codes
    /// </summary>
    /// <remarks>
    /// 依次看：有没有编码、编码是否重复、是否登记、报表所在的一侧是否提供、能否给租户用，最后核对字段与参数
    /// </remarks>
    /// <param name="dataset">数据集的 JSON</param>
    /// <param name="index">第几个数据集（从 1 起），没有编码时靠它报位置</param>
    /// <param name="side">报表所在的一侧</param>
    /// <param name="openToTenants">是向租户开放的全局报表</param>
    /// <param name="codes">已出现过的编码，这个数据集的编码补进来</param>
    /// <returns>第一处不符的错误；都对上为 <see langword="null"/></returns>
    private Error? CheckDataset(JsonElement dataset, int index, string side, bool openToTenants, SortedSet<string> codes)
    {
        // 没有可用的编码，只能报是第几个
        if (dataset.ValueKind != JsonValueKind.Object || !dataset.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
        {
            return Error.Validation(ReportingErrors.ReportJsonInvalid, ReportingMessages.ReportJsonDataset, MessageArguments.Of(("index", index)));
        }

        var code = id.GetString()!;
        // 同一份定义里一个数据集只能出现一次
        if (!codes.Add(code))
        {
            return Error.Validation(ReportingErrors.ReportJsonInvalid, ReportingMessages.ReportJsonDatasetDuplicate, MessageArguments.Of(("dataset", code)));
        }

        // 注册表查找时会去掉首尾空白，这里还要求逐字一致，带空白的编码不存
        if (registry.Find(code) is not { } registration || !string.Equals(registration.Definition.Code, code, StringComparison.Ordinal))
        {
            return Mismatch(ReportingMessages.DatasetUnknown, ("dataset", code));
        }

        var definition = registration.Definition;
        // 数据集按作用侧提供：平台的报表不能用只给租户的，反过来也一样
        if (!ReportDatasetRegistry.IsOffered(definition, TenantIds.IsPlatform(side)))
        {
            return Mismatch(ReportingMessages.DatasetNotOffered, ("dataset", code));
        }

        // 开放给租户的全局报表，租户也得取得到数，只在平台一侧的数据集不行
        if (openToTenants && definition.Scope == PermissionScope.Platform)
        {
            return Error.Validation(ReportingErrors.DatasetNotForTenants, ReportingMessages.DatasetNotForTenants, MessageArguments.Of(("dataset", code)));
        }

        return CheckFields(definition, dataset) ?? CheckParameters(definition, dataset);
    }

    /// <summary>
    /// 核对数据集写的字段都已登记且类型一致
    /// </summary>
    /// <param name="definition">数据集的登记</param>
    /// <param name="dataset">数据集的 JSON</param>
    /// <returns>第一处不符的错误；都对上为 <see langword="null"/></returns>
    private static Error? CheckFields(ReportDatasetDefinition definition, JsonElement dataset)
    {
        if (!dataset.TryGetProperty("fields", out var fields) || fields.ValueKind != JsonValueKind.Array)
        {
            return Error.Validation(ReportingErrors.ReportJsonInvalid, ReportingMessages.ReportJsonFields, MessageArguments.Of(("dataset", definition.Code)));
        }

        var registered = definition.Fields.ToDictionary(static f => f.Name, StringComparer.Ordinal);
        foreach (var field in fields.EnumerateArray())
        {
            if (!TryNameAndType(field, out var name, out var type))
            {
                return Error.Validation(ReportingErrors.ReportJsonInvalid, ReportingMessages.ReportJsonFields, MessageArguments.Of(("dataset", definition.Code)));
            }

            // 计算字段由报表自己求值，不必在登记里
            if (field.TryGetProperty("formula", out var formula) && formula.ValueKind == JsonValueKind.String)
            {
                continue;
            }

            if (!registered.TryGetValue(name, out var declared))
            {
                return Mismatch(ReportingMessages.FieldUnknown, ("dataset", definition.Code), ("field", name));
            }

            if (!string.Equals(declared.Type, type, StringComparison.Ordinal))
            {
                return Mismatch(ReportingMessages.FieldTypeMismatch, ("dataset", definition.Code), ("field", name), ("type", declared.Type));
            }
        }

        return null;
    }

    /// <summary>
    /// 核对数据集写的参数都已登记，类型与多选一致
    /// </summary>
    /// <param name="definition">数据集的登记</param>
    /// <param name="dataset">数据集的 JSON</param>
    /// <returns>第一处不符的错误；都对上或没写参数为 <see langword="null"/></returns>
    private static Error? CheckParameters(ReportDatasetDefinition definition, JsonElement dataset)
    {
        // 参数可以不写，不写就没有要核对的
        if (!dataset.TryGetProperty("parameters", out var parameters) || parameters.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (parameters.ValueKind != JsonValueKind.Array)
        {
            return Error.Validation(ReportingErrors.ReportJsonInvalid, ReportingMessages.ReportJsonParameters, MessageArguments.Of(("dataset", definition.Code)));
        }

        var registered = (definition.Parameters ?? []).ToDictionary(static p => p.Name, StringComparer.Ordinal);
        foreach (var parameter in parameters.EnumerateArray())
        {
            if (!TryNameAndType(parameter, out var name, out var type))
            {
                return Error.Validation(ReportingErrors.ReportJsonInvalid, ReportingMessages.ReportJsonParameters, MessageArguments.Of(("dataset", definition.Code)));
            }

            // 只要求是登记参数的子集：登记了没写的不管，写了没登记的报错
            if (!registered.TryGetValue(name, out var declared))
            {
                return Mismatch(ReportingMessages.ParameterNotDeclared, ("dataset", definition.Code), ("parameter", name));
            }

            // 多选只有明写 true 才算，没写即单选
            var multiple = parameter.TryGetProperty("multiple", out var flag) && flag.ValueKind == JsonValueKind.True;
            if (!string.Equals(declared.Type, type, StringComparison.Ordinal) || declared.Multiple != multiple)
            {
                return Mismatch(ReportingMessages.ParameterTypeMismatch, ("dataset", definition.Code), ("parameter", name), ("type", declared.Type));
            }
        }

        return null;
    }

    /// <summary>
    /// 读出字段或参数的名字与类型
    /// </summary>
    /// <param name="item">字段或参数的 JSON</param>
    /// <param name="name">名字，读不出为空串</param>
    /// <param name="type">类型，读不出为空串</param>
    /// <returns>名字非空且类型在支持的范围里为真</returns>
    private static bool TryNameAndType(JsonElement item, out string name, out string type)
    {
        name = string.Empty;
        type = string.Empty;
        // 名字与类型缺一个，或类型不认识，都算写法不对
        if (item.ValueKind != JsonValueKind.Object
            || !item.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(n.GetString())
            || !item.TryGetProperty("type", out var t) || t.ValueKind != JsonValueKind.String || !ReportFieldTypes.All.Contains(t.GetString()!))
        {
            return false;
        }

        name = n.GetString()!;
        type = t.GetString()!;
        return true;
    }

    /// <summary>
    /// 定义结构不合格式的错误
    /// </summary>
    /// <param name="message">消息键</param>
    /// <returns><c>REPORTING_VALIDATION_002</c></returns>
    private static Error Invalid(string message) => Error.Validation(ReportingErrors.ReportJsonInvalid, message);

    /// <summary>
    /// 与登记的数据集对不上的错误
    /// </summary>
    /// <param name="message">消息键</param>
    /// <param name="arguments">消息参数</param>
    /// <returns><c>REPORTING_VALIDATION_003</c></returns>
    private static Error Mismatch(string message, params (string Name, object? Value)[] arguments)
        => Error.Validation(ReportingErrors.DatasetMismatch, message, MessageArguments.Of(arguments));
}

/// <summary>
/// 核对通过的报表定义里后端要用的信息
/// </summary>
/// <param name="BodyType">主体种类</param>
/// <param name="DatasetCodes">用到的数据集编码，按编码排序</param>
public sealed record ReportDefinitionInfo(ReportBodyType BodyType, IReadOnlyList<string> DatasetCodes)
{
    /// <summary>
    /// 数据集编码拼成存库的清单
    /// </summary>
    public string? JoinedDatasetCodes => DatasetCodes.Count == 0 ? null : string.Join(',', DatasetCodes);
}
