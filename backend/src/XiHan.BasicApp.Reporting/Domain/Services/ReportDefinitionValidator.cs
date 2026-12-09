// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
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
            return Invalid(ReportingMessages.ReportJsonSyntax);
        }
    }

    private Error? CheckDataset(JsonElement dataset, int index, string side, bool openToTenants, SortedSet<string> codes)
    {
        if (dataset.ValueKind != JsonValueKind.Object || !dataset.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
        {
            return Error.Validation(ReportingErrors.ReportJsonInvalid, ReportingMessages.ReportJsonDataset, MessageArguments.Of(("index", index)));
        }

        var code = id.GetString()!;
        if (!codes.Add(code))
        {
            return Error.Validation(ReportingErrors.ReportJsonInvalid, ReportingMessages.ReportJsonDatasetDuplicate, MessageArguments.Of(("dataset", code)));
        }

        if (registry.Find(code) is not { } registration || !string.Equals(registration.Definition.Code, code, StringComparison.Ordinal))
        {
            return Mismatch(ReportingMessages.DatasetUnknown, ("dataset", code));
        }

        var definition = registration.Definition;
        if (!ReportDatasetRegistry.IsOffered(definition, ReportService.IsPlatform(side)))
        {
            return Mismatch(ReportingMessages.DatasetNotOffered, ("dataset", code));
        }

        if (openToTenants && definition.Scope == PermissionScope.Platform)
        {
            return Error.Validation(ReportingErrors.DatasetNotForTenants, ReportingMessages.DatasetNotForTenants, MessageArguments.Of(("dataset", code)));
        }

        return CheckFields(definition, dataset) ?? CheckParameters(definition, dataset);
    }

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

    private static Error? CheckParameters(ReportDatasetDefinition definition, JsonElement dataset)
    {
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

            if (!registered.TryGetValue(name, out var declared))
            {
                return Mismatch(ReportingMessages.ParameterNotDeclared, ("dataset", definition.Code), ("parameter", name));
            }

            var multiple = parameter.TryGetProperty("multiple", out var flag) && flag.ValueKind == JsonValueKind.True;
            if (!string.Equals(declared.Type, type, StringComparison.Ordinal) || declared.Multiple != multiple)
            {
                return Mismatch(ReportingMessages.ParameterTypeMismatch, ("dataset", definition.Code), ("parameter", name), ("type", declared.Type));
            }
        }

        return null;
    }

    private static bool TryNameAndType(JsonElement item, out string name, out string type)
    {
        name = string.Empty;
        type = string.Empty;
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

    private static Error Invalid(string message) => Error.Validation(ReportingErrors.ReportJsonInvalid, message);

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
