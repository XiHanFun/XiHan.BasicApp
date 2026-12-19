// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Reporting;

/// <summary>
/// 报表数据集定义的规则
/// </summary>
/// <remarks>
/// 编码不超过 100 个字符、不含空白；名称不为空；至少一个权限码、不重复；至少一个字段，字段与参数各自名称唯一、不含空白、类型认识，字段名不以 <c>$</c> 开头；
/// 允许的取值只给字符串参数且不为空；时间区间的两个参数须是本数据集单选的 <c>date</c> 参数，跨度与缺省天数为正且缺省不超过跨度；行数上限为正
/// 权限码是否登记、作用侧是否覆盖、字段安全实体是否登记要看别的包的登记，由 Reporting 的注册表核对
/// </remarks>
public static class ReportDatasetRules
{
    /// <summary>
    /// 编码、字段名与参数名的最大长度
    /// </summary>
    public const int MaxCodeLength = 100;

    /// <summary>
    /// 找出定义里第一处不合规则的地方
    /// </summary>
    /// <param name="definition">数据集定义</param>
    /// <returns>合规为 <see langword="null"/>，否则是一句说明</returns>
    public static string? Problem(ReportDatasetDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var code = definition.Code;
        // 遇到第一处不合规则就返回。先看数据集自身：编码、名称与权限码
        if (!IsName(code))
        {
            return $"Report dataset code '{code}' must be at most {MaxCodeLength} characters without whitespace.";
        }

        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            return $"Report dataset '{code}' needs a name.";
        }

        if (definition.Permissions is not { Count: > 0 } || definition.Permissions.Any(static p => !IsName(p)))
        {
            return $"Report dataset '{code}' needs at least one permission code without whitespace.";
        }

        if (definition.Permissions.Distinct(StringComparer.Ordinal).Count() != definition.Permissions.Count)
        {
            return $"Report dataset '{code}' lists a permission more than once.";
        }

        // 再逐个看字段：名字合规且不以 $ 开头、有标题、类型认识、不重复
        if (definition.Fields is not { Count: > 0 })
        {
            return $"Report dataset '{code}' needs at least one field.";
        }

        var fields = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in definition.Fields)
        {
            if (field is null || !IsName(field.Name) || field.Name.StartsWith('$') || string.IsNullOrWhiteSpace(field.Title))
            {
                return $"Every field of report dataset '{code}' needs a name without whitespace that does not start with '$', and a title.";
            }

            if (!ReportFieldTypes.All.Contains(field.Type))
            {
                return $"Field '{field.Name}' of report dataset '{code}' has an unknown type '{field.Type}'.";
            }

            if (!fields.Add(field.Name))
            {
                return $"Report dataset '{code}' declares field '{field.Name}' more than once.";
            }
        }

        // 参数可以一个没有；按名字记下来，下面核对时间区间引用的是哪两个
        var parameters = new Dictionary<string, ReportDatasetParameter>(StringComparer.Ordinal);
        foreach (var parameter in definition.Parameters ?? [])
        {
            if (ParameterProblem(code, parameter) is { } problem)
            {
                return problem;
            }

            if (!parameters.TryAdd(parameter.Name, parameter))
            {
                return $"Report dataset '{code}' declares parameter '{parameter.Name}' more than once.";
            }
        }

        // 时间区间与行数上限都可以不设，设了才核对
        if (definition.TimeRange is { } range && TimeRangeProblem(code, range, parameters) is { } rangeProblem)
        {
            return rangeProblem;
        }

        return definition.MaxRows is <= 0 ? $"The row limit of report dataset '{code}' must be positive." : null;
    }

    /// <summary>
    /// 核对一个参数
    /// </summary>
    /// <param name="code">数据集编码（说明里用）</param>
    /// <param name="parameter">参数</param>
    /// <returns>合规为 <see langword="null"/>，否则是一句说明</returns>
    private static string? ParameterProblem(string code, ReportDatasetParameter? parameter)
    {
        if (parameter is null || !IsName(parameter.Name) || string.IsNullOrWhiteSpace(parameter.Title))
        {
            return $"Every parameter of report dataset '{code}' needs a name without whitespace and a title.";
        }

        if (!ReportFieldTypes.All.Contains(parameter.Type))
        {
            return $"Parameter '{parameter.Name}' of report dataset '{code}' has an unknown type '{parameter.Type}'.";
        }

        // 没列允许的取值即不限，不用往下看
        if (parameter.Options is null)
        {
            return null;
        }

        // 只有字符串参数能限定取值；列了就要至少一个，且不能是空值、不能重复
        if (!string.Equals(parameter.Type, ReportFieldTypes.Text, StringComparison.Ordinal) || parameter.Options.Count == 0 || parameter.Options.Any(string.IsNullOrEmpty))
        {
            return $"Only string parameters can list allowed values, and parameter '{parameter.Name}' of report dataset '{code}' must list at least one non-empty value.";
        }

        return parameter.Options.Distinct(StringComparer.Ordinal).Count() == parameter.Options.Count
            ? null
            : $"Parameter '{parameter.Name}' of report dataset '{code}' lists an allowed value more than once.";
    }

    /// <summary>
    /// 核对时间区间
    /// </summary>
    /// <param name="code">数据集编码（说明里用）</param>
    /// <param name="range">时间区间</param>
    /// <param name="parameters">已核对过的参数，按名字索引</param>
    /// <returns>合规为 <see langword="null"/>，否则是一句说明</returns>
    private static string? TimeRangeProblem(string code, ReportDatasetTimeRange range, Dictionary<string, ReportDatasetParameter> parameters)
    {
        // 起止都要引用本数据集的单选日期参数，而且是不同的两个
        foreach (var name in new[] { range.From, range.To })
        {
            if (name is null || !parameters.TryGetValue(name, out var parameter) || !string.Equals(parameter.Type, ReportFieldTypes.Date, StringComparison.Ordinal) || parameter.Multiple)
            {
                return $"The time range of report dataset '{code}' must name two single-value date parameters of the dataset.";
            }
        }

        if (string.Equals(range.From, range.To, StringComparison.Ordinal))
        {
            return $"The time range of report dataset '{code}' must name two different parameters.";
        }

        // 没给区间时按缺省天数取数，所以缺省不能超过允许的最大跨度
        return range.MaxDays <= 0 || range.DefaultDays <= 0 || range.DefaultDays > range.MaxDays
            ? $"The time range of report dataset '{code}' needs positive day counts with the default not above the maximum."
            : null;
    }

    /// <summary>
    /// 是不是合规的编码或名字
    /// </summary>
    /// <remarks>
    /// 不为空、不含空白、不超过 <see cref="MaxCodeLength"/> 个字符
    /// </remarks>
    /// <param name="value">编码、字段名、参数名或权限码</param>
    /// <returns>合规为 <see langword="true"/></returns>
    private static bool IsName(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= MaxCodeLength && !value.Any(char.IsWhiteSpace);
}
