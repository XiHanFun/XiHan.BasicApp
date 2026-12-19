// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;

namespace XiHan.BasicApp.Contracts.Printing;

/// <summary>
/// 打印数据源定义的规则
/// </summary>
/// <remarks>
/// 编码不超过 100 个字符、不含空白；名称不为空；样例是根为对象或数组的 JSON；至少一个字段、键不重复；
/// 字段种类只有 text / image / barcode / qrcode / table，样例控件只有 boolean / date / datetime / number / text / textarea；明细表至少一列、列不重复，别的种类不能带列
/// 启动时登记的（Printing 的注册表）与运行期贡献的（插件安装时）按同一套规则核对
/// </remarks>
public static class PrintDataSourceRules
{
    /// <summary>
    /// 编码与字段键的最大长度
    /// </summary>
    public const int MaxCodeLength = 100;

    private static readonly HashSet<string> _kinds = new(StringComparer.Ordinal)
    {
        PrintFieldKinds.Text, PrintFieldKinds.Image, PrintFieldKinds.Barcode, PrintFieldKinds.QrCode, PrintFieldKinds.Table,
    };

    private static readonly HashSet<string> _inputTypes = new(StringComparer.Ordinal)
    {
        "boolean", "date", "datetime", "number", "text", "textarea",
    };

    /// <summary>
    /// 找出定义里第一处不合规则的地方
    /// </summary>
    /// <param name="definition">数据源定义</param>
    /// <returns>合规为 <see langword="null"/>，否则是一句说明</returns>
    public static string? Problem(PrintDataSourceDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        // 依次核对，遇到第一处不合规则就返回：先看数据源自身的编码、名称与样例，再逐个看字段
        if (string.IsNullOrWhiteSpace(definition.Code) || definition.Code.Length > MaxCodeLength || definition.Code.Any(char.IsWhiteSpace))
        {
            return $"Print data source code '{definition.Code}' must be at most {MaxCodeLength} characters without whitespace.";
        }

        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            return $"Print data source '{definition.Code}' needs a name.";
        }

        if (SampleProblem(definition) is { } sample)
        {
            return sample;
        }

        if (definition.Fields is not { Count: > 0 })
        {
            return $"Print data source '{definition.Code}' needs at least one field.";
        }

        // keys 记下见过的字段键，逐个核对时顺带查重；找到第一处问题就不再往后看
        var keys = new HashSet<string>(StringComparer.Ordinal);
        return definition.Fields.Select(field => FieldProblem(definition.Code, field, keys)).FirstOrDefault(static p => p is not null);
    }

    /// <summary>
    /// 核对样例数据
    /// </summary>
    /// <remarks>
    /// 要是根为对象或数组的 JSON
    /// </remarks>
    /// <param name="definition">数据源定义</param>
    /// <returns>合规为 <see langword="null"/>，否则是一句说明</returns>
    private static string? SampleProblem(PrintDataSourceDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.SampleDataJson))
        {
            return $"The sample data of print data source '{definition.Code}' is empty.";
        }

        // 解析只为核对，内容不留。写得不是 JSON 也按不合规则回答，不让解析异常往上抛
        try
        {
            using var document = JsonDocument.Parse(definition.SampleDataJson);
            return document.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                ? null
                : $"The sample data of print data source '{definition.Code}' must be a JSON object or array.";
        }
        catch (JsonException)
        {
            return $"The sample data of print data source '{definition.Code}' is not valid JSON.";
        }
    }

    /// <summary>
    /// 核对一个字段，明细表连同它的列
    /// </summary>
    /// <param name="source">数据源编码（说明里用）</param>
    /// <param name="field">字段</param>
    /// <param name="keys">见过的字段键，这个字段的键会加进去</param>
    /// <returns>合规为 <see langword="null"/>，否则是一句说明</returns>
    private static string? FieldProblem(string source, PrintDataSourceField? field, HashSet<string> keys)
    {
        // 各种字段都要过的规则：键与标题齐全、键的写法、种类认识、键不重复、样例控件支持
        if (field is null || string.IsNullOrWhiteSpace(field.Key) || string.IsNullOrWhiteSpace(field.Label))
        {
            return $"Every field of print data source '{source}' needs a key and a label.";
        }

        if (field.Key.Length > MaxCodeLength || field.Key.Any(char.IsWhiteSpace))
        {
            return $"Print field key '{field.Key}' of '{source}' must be at most {MaxCodeLength} characters without whitespace.";
        }

        if (!_kinds.Contains(field.Kind))
        {
            return $"Print field '{field.Key}' of '{source}' has an unknown kind '{field.Kind}'.";
        }

        if (!keys.Add(field.Key))
        {
            return $"Print data source '{source}' declares field '{field.Key}' more than once.";
        }

        if (InputTypeProblem(field.InputType, $"print field '{field.Key}' of '{source}'") is { } inputType)
        {
            return inputType;
        }

        // 列只对明细表有意义：别的种类带列是写错了种类或多写了列，在设计器与解析里都是死数据
        if (!string.Equals(field.Kind, PrintFieldKinds.Table, StringComparison.Ordinal))
        {
            return field.Columns is { Count: > 0 } ? $"Print field '{field.Key}' of '{source}' is '{field.Kind}' and cannot declare table columns." : null;
        }

        // 明细表至少要有一列，每列的字段名与标题齐全、字段名不重复、样例控件支持
        if (field.Columns is not { Count: > 0 })
        {
            return $"Table field '{field.Key}' of '{source}' needs at least one column.";
        }

        var columns = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in field.Columns)
        {
            if (column is null || string.IsNullOrWhiteSpace(column.Field) || string.IsNullOrWhiteSpace(column.Title) || column.Field.Any(char.IsWhiteSpace))
            {
                return $"Every column of table '{field.Key}' in '{source}' needs a field without whitespace and a title.";
            }

            if (!columns.Add(column.Field))
            {
                return $"Table '{field.Key}' of '{source}' declares column '{column.Field}' more than once.";
            }

            if (InputTypeProblem(column.InputType, $"column '{column.Field}' of table '{field.Key}' in '{source}'") is { } columnInputType)
            {
                return columnInputType;
            }
        }

        return null;
    }

    /// <summary>
    /// 核对样例控件的种类
    /// </summary>
    /// <param name="inputType">控件种类；为空即没指定，不核对</param>
    /// <param name="label">说明里怎么称呼这一处</param>
    /// <returns>合规为 <see langword="null"/>，否则是一句说明</returns>
    private static string? InputTypeProblem(string? inputType, string label)
        => inputType is not null && !_inputTypes.Contains(inputType) ? $"The sample input type '{inputType}' of {label} is not supported." : null;
}

/// <summary>
/// 运行期贡献的打印数据源
/// </summary>
/// <remarks>
/// 插件加载时带进来、停用时撤回；Printing 的注册表把它们与启动时登记的合在一起列出与查找
/// </remarks>
public interface IRuntimePrintDataSources
{
    /// <summary>
    /// 此刻贡献的数据源
    /// </summary>
    IReadOnlyList<PrintDataSourceDefinition> PrintDataSources { get; }
}
