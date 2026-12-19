// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Reporting;

/// <summary>
/// 报表数据集的取数实现（业务包实现）
/// </summary>
/// <remarks>
/// 调用前 Reporting 已核对作用侧、权限码与参数；实现用自己的查询取数（租户过滤、数据范围与它的列表一致），按参数与时间区间筛选，交回一页明细行与总行数
/// 不在这里套字段安全、不裁字段：Reporting 收到后统一处理
/// </remarks>
public interface IReportDataset
{
    /// <summary>
    /// 取一页明细行
    /// </summary>
    /// <param name="query">已核对的参数、时间区间与分页</param>
    /// <param name="context">调用上下文</param>
    /// <returns>这一页的行与符合条件的总行数</returns>
    ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context);
}

/// <summary>
/// 交给数据集实现的取数条件
/// </summary>
/// <remarks>
/// 参数已按定义核对：没给值的参数不出现，多选参数是数组；声明了时间区间时 <see cref="TimeRange"/> 总有值，那两个日期参数不再出现在 <see cref="Parameters"/> 里
/// </remarks>
/// <param name="Parameters">参数取值</param>
/// <param name="TimeRange">时间区间（起含、止不含）</param>
/// <param name="Offset">跳过的行数</param>
/// <param name="Limit">最多取的行数</param>
public sealed record ReportDatasetQuery(IReadOnlyDictionary<string, JsonElement> Parameters, ReportTimeRange? TimeRange, int Offset, int Limit)
{
    /// <summary>
    /// 单选字符串参数的取值
    /// </summary>
    /// <param name="name">参数名</param>
    /// <returns>没给值为 <see langword="null"/></returns>
    public string? Text(string name) => Parameters.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// 多选字符串参数的取值
    /// </summary>
    /// <param name="name">参数名</param>
    /// <returns>没给值为空</returns>
    public IReadOnlyList<string> Texts(string name)
        => Parameters.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Where(static v => v.ValueKind == JsonValueKind.String).Select(static v => v.GetString()!)]
            : [];

    /// <summary>
    /// 布尔参数的取值
    /// </summary>
    /// <param name="name">参数名</param>
    /// <returns>没给值为 <see langword="null"/></returns>
    public bool? Flag(string name) => Parameters.TryGetValue(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    /// <summary>
    /// 数字参数的取值
    /// </summary>
    /// <param name="name">参数名</param>
    /// <returns>没给值为 <see langword="null"/></returns>
    public decimal? Number(string name) => Parameters.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDecimal() : null;

    /// <summary>
    /// 日期参数的取值
    /// </summary>
    /// <param name="name">参数名</param>
    /// <returns>没给值为 <see langword="null"/></returns>
    public DateOnly? Day(string name)
        => Text(name) is { } text && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
}

/// <summary>
/// 报表数据集的时间区间
/// </summary>
/// <param name="Start">起始时刻（含）</param>
/// <param name="End">结束时刻（不含）</param>
public sealed record ReportTimeRange(DateTimeOffset Start, DateTimeOffset End)
{
    /// <summary>
    /// 换成列表查询的时间筛选
    /// </summary>
    /// <remarks>
    /// 起点 <c>ge</c>；终点按列表接受的运算符给：<c>lt</c> 直接用不含的终点，<c>le</c> 用终点前 1 微秒（各种库的时间精度都能精确表示）
    /// </remarks>
    /// <param name="field">列表的时间筛选字段</param>
    /// <param name="inclusiveEnd">列表只接受 <c>le</c></param>
    /// <returns>两条筛选</returns>
    public IReadOnlyList<PageFilter> Filters(string field, bool inclusiveEnd = false)
        => inclusiveEnd
            ? [new PageFilter(field, "ge", Iso(Start)), new PageFilter(field, "le", Iso(End.AddTicks(-TimeSpan.TicksPerMicrosecond)))]
            : [new PageFilter(field, "ge", Iso(Start)), new PageFilter(field, "lt", Iso(End))];

    /// <summary>
    /// 时刻写成筛选条件里的文本
    /// </summary>
    /// <param name="at">时刻</param>
    /// <returns>UTC 的往返格式文本</returns>
    private static string Iso(DateTimeOffset at) => at.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
}

/// <summary>
/// 数据集交回的一页明细行
/// </summary>
/// <param name="Rows">行：JSON 对象，键是字段名</param>
/// <param name="Total">符合条件的总行数</param>
public sealed record ReportDatasetRows(IReadOnlyList<JsonElement> Rows, long Total)
{
    /// <summary>
    /// 用业务包自己的行类型拼行
    /// </summary>
    /// <remarks>
    /// 按行类型的源生成序列化（属性名即字段名、枚举按字符串）
    /// </remarks>
    /// <typeparam name="T">行类型</typeparam>
    /// <param name="items">行</param>
    /// <param name="type">行类型的序列化信息</param>
    /// <param name="total">符合条件的总行数</param>
    /// <returns>明细行</returns>
    public static ReportDatasetRows Of<T>(IEnumerable<T> items, JsonTypeInfo<T> type, long total)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(type);
        return new ReportDatasetRows([.. items.Select(item => JsonSerializer.SerializeToElement(item, type))], total);
    }

    /// <summary>
    /// 经业务包的分页列表取一段行
    /// </summary>
    /// <remarks>
    /// 按 <see cref="PageInfo.MaxSize"/> 一页地取，列表每页的批量补查（角色、部门、显示名）不会超出各种库的参数上限；第一页的总数已超过要的行数就不再往下取（Reporting 会以行数上限拒绝）
    /// 跳过的行数须是每页行数的整数倍：Reporting 取全部明细时从 0 开始，导出中心逐页取时一页不超过 <see cref="PageInfo.MaxSize"/>
    /// </remarks>
    /// <typeparam name="T">行类型</typeparam>
    /// <param name="query">取数条件</param>
    /// <param name="type">行类型的序列化信息</param>
    /// <param name="page">按页取列表：页码与页大小已算好，交回这一页与总数</param>
    /// <returns>明细行与总数；列表失败原样返回</returns>
    public static async ValueTask<Result<ReportDatasetRows>> FromPagesAsync<T>(ReportDatasetQuery query, JsonTypeInfo<T> type, Func<PageInfo, ValueTask<Result<PageResult<T>>>> page)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(page);
        var size = Math.Min(query.Limit, PageInfo.MaxSize);
        // 起点要正好落在某一页的开头，列表才能按页码取；对不上是调用方算错，抛出
        if (size <= 0 || query.Offset < 0 || query.Offset % size != 0)
        {
            throw new ArgumentException($"Offset {query.Offset} must be a non-negative multiple of the page size {size}.", nameof(query));
        }

        var rows = new List<JsonElement>();
        var index = (query.Offset / size) + 1;
        long total = 0;
        // 一页接一页地取，直到凑够要的行数
        while (rows.Count < query.Limit)
        {
            var listed = await page(new PageInfo { Index = index, Size = size }).ConfigureAwait(false);
            if (!listed.TryGetValue(out var result))
            {
                return listed.Error!;
            }

            total = result.Total;
            rows.AddRange(result.Items.Take(query.Limit - rows.Count).Select(item => JsonSerializer.SerializeToElement(item, type)));
            // 不满一页说明已经到底。总数超出要取的范围也停下：取全部明细时 Reporting 会以行数上限拒绝，往下取也是白取
            if (result.Items.Count < size || total > query.Offset + query.Limit)
            {
                break;
            }

            index++;
        }

        return new ReportDatasetRows(rows, total);
    }
}
