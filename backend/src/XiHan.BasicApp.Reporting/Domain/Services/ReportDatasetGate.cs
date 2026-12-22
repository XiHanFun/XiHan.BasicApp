// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Reporting.Domain.Services;

/// <summary>
/// 报表数据集的取数门卫
/// </summary>
/// <remarks>
/// 取数前核对：数据集已登记（<c>REPORTING_NOTFOUND_004</c>）、在调用方这一侧提供（<c>REPORTING_DENIED_004</c>）、持有它声明的全部权限码（<c>REPORTING_DENIED_003</c>）、
/// 参数齐全且类型对（<c>REPORTING_VALIDATION_006</c>，时间区间按业务时区换成起止时刻）；取回后套字段安全（声明了实体时）、只留声明的字段，
/// 一次取数超过行数上限即 <c>REPORTING_VALIDATION_007</c>（不截断）。判定本身失败（授予存储不可达等）原样返回
/// </remarks>
/// <param name="registry">数据集注册表</param>
/// <param name="permissions">权限判定</param>
/// <param name="clocks">业务时钟（Settings 实现；没装即按 UTC 切日）</param>
/// <param name="options">报表参数</param>
/// <param name="time">时钟</param>
public sealed class ReportDatasetGate(ReportDatasetRegistry registry, IPermissionChecker permissions, IEnumerable<IBusinessClock> clocks, ReportingOptions options, TimeProvider time)
{
    /// <summary>
    /// 文本参数的最大长度
    /// </summary>
    private const int MaxTextLength = 200;

    /// <summary>
    /// 多选参数最多给几个值
    /// </summary>
    private const int MaxValues = 100;

    /// <summary>
    /// JSON 的 null，给不出值的字段用它
    /// </summary>
    private static readonly JsonElement _null = JsonElement.Parse("null");

    /// <summary>
    /// 调用方能取数的数据集
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>这一侧提供且持有全部权限码的数据集，按编码排序</returns>
    public async ValueTask<Result<IReadOnlyList<ReportDatasetDefinition>>> UsableAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var usable = new List<ReportDatasetDefinition>();
        foreach (var definition in registry.All)
        {
            var checkedAccess = await CheckAsync(definition, context).ConfigureAwait(false);
            if (checkedAccess.IsSuccess)
            {
                usable.Add(definition);
            }
            else if (checkedAccess.Error!.Code is not (ReportingErrors.DatasetNotOnSide or ReportingErrors.DatasetPermissionMissing))
            {
                // 判定本身失败（授予存储不可达等）不当作没有权限
                return checkedAccess.Error!;
            }
        }

        return usable;
    }

    /// <summary>
    /// 调用方能否取某个数据集
    /// </summary>
    /// <param name="code">数据集编码</param>
    /// <param name="context">调用上下文</param>
    /// <returns>能取为数据集的登记；没登记 <c>REPORTING_NOTFOUND_004</c>，不在这一侧 <c>REPORTING_DENIED_004</c>，缺权限 <c>REPORTING_DENIED_003</c></returns>
    public async ValueTask<Result<ReportDatasetRegistration>> AccessAsync(string code, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 先看登记过没有，再看这一侧提供不提供、权限码齐不齐
        if (registry.Find(code) is not { } registration)
        {
            return Error.NotFound(ReportingErrors.DatasetNotFound, ReportingMessages.DatasetNotFound, MessageArguments.Of(("dataset", code)));
        }

        var checkedAccess = await CheckAsync(registration.Definition, context).ConfigureAwait(false);
        return checkedAccess.IsSuccess ? registration : checkedAccess.Error!;
    }

    /// <summary>
    /// 一次取数：报表中心、大屏与设计器预览用
    /// </summary>
    /// <param name="code">数据集编码</param>
    /// <param name="parameters">参数取值</param>
    /// <param name="context">调用上下文</param>
    /// <returns>全部明细行；超过行数上限 <c>REPORTING_VALIDATION_007</c></returns>
    public async ValueTask<Result<ReportDatasetPage>> QueryAsync(string code, IReadOnlyDictionary<string, JsonElement>? parameters, InvocationContext context)
    {
        var access = await AccessAsync(code, context).ConfigureAwait(false);
        if (!access.TryGetValue(out var registration))
        {
            return access.Error!;
        }

        // 按上限取第一页，再看总行数有没有超
        var limit = MaxRowsOf(registration.Definition);
        var page = await FetchAsync(registration, parameters, 0, limit, context).ConfigureAwait(false);
        if (!page.TryGetValue(out var rows))
        {
            return page.Error!;
        }

        // 超了就报错让人缩小范围，不悄悄截断
        return rows.Total > limit || rows.Rows.Count > limit
            ? Error.Validation(ReportingErrors.TooManyRows, ReportingMessages.TooManyRows, MessageArguments.Of(("dataset", registration.Definition.Code), ("total", rows.Total), ("limit", limit)))
            : rows;
    }

    /// <summary>
    /// 取一页明细：导出中心逐页调用，不受行数上限限制
    /// </summary>
    /// <param name="code">数据集编码</param>
    /// <param name="parameters">参数取值</param>
    /// <param name="offset">跳过的行数</param>
    /// <param name="limit">这一页的行数</param>
    /// <param name="context">调用上下文</param>
    /// <returns>这一页的行与总行数</returns>
    public async ValueTask<Result<ReportDatasetPage>> PageAsync(string code, IReadOnlyDictionary<string, JsonElement>? parameters, int offset, int limit, InvocationContext context)
    {
        var access = await AccessAsync(code, context).ConfigureAwait(false);
        return access.TryGetValue(out var registration)
            ? await FetchAsync(registration, parameters, offset, limit, context).ConfigureAwait(false)
            : access.Error!;
    }

    /// <summary>
    /// 数据集一次取数的有效行数上限
    /// </summary>
    /// <param name="definition">数据集定义</param>
    public int MaxRowsOf(ReportDatasetDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.MaxRows is { } own ? Math.Min(own, options.MaxRows) : options.MaxRows;
    }

    /// <summary>
    /// 核对一侧是否提供与权限码是否齐全
    /// </summary>
    /// <param name="definition">数据集定义</param>
    /// <param name="context">调用上下文</param>
    /// <returns>能取为成功；不在这一侧 <c>REPORTING_DENIED_004</c>，缺权限 <c>REPORTING_DENIED_003</c>，判定本身失败原样返回</returns>
    private async ValueTask<Result> CheckAsync(ReportDatasetDefinition definition, InvocationContext context)
    {
        if (!ReportDatasetRegistry.IsOffered(definition, TenantIds.IsPlatform(SideRows.SideOf(context))))
        {
            return Error.Denied(ReportingErrors.DatasetNotOnSide, ReportingMessages.DatasetNotOnSide, MessageArguments.Of(("dataset", definition.Code)));
        }

        var security = context.GetSecurity();
        // 声明的权限码要全部持有，缺一个都不给取
        foreach (var permission in definition.Permissions)
        {
            var held = await permissions.HasPermissionAsync(security, permission, context.CancellationToken).ConfigureAwait(false);
            if (!held.TryGetValue(out var granted))
            {
                return held.Error!;
            }

            if (!granted)
            {
                return Error.Denied(ReportingErrors.DatasetPermissionMissing, ReportingMessages.DatasetPermissionMissing, MessageArguments.Of(("dataset", definition.Code), ("permission", permission)));
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 核对参数后取一页明细
    /// </summary>
    /// <param name="registration">数据集的登记</param>
    /// <param name="parameters">参数取值，没给为空</param>
    /// <param name="offset">跳过的行数</param>
    /// <param name="limit">这一页的行数</param>
    /// <param name="context">调用上下文</param>
    /// <returns>套过字段安全的行与总行数；参数不合格 <c>REPORTING_VALIDATION_006</c>，用受保护的字段筛选 <c>REPORTING_DENIED_005</c></returns>
    private async ValueTask<Result<ReportDatasetPage>> FetchAsync(ReportDatasetRegistration registration, IReadOnlyDictionary<string, JsonElement>? parameters, int offset, int limit, InvocationContext context)
    {
        var definition = registration.Definition;
        var resolved = await ResolveParametersAsync(definition, parameters ?? new Dictionary<string, JsonElement>(), context).ConfigureAwait(false);
        if (!resolved.TryGetValue(out var query))
        {
            return resolved.Error!;
        }

        // 与列表的查询门控一致：按受保护的字段筛选会泄露它的值，参数与字段同名即按那个字段核对
        var rules = definition.FieldSecurityEntity is { } entity ? await FieldSecurityQuery.ResolveAsync(context, entity).ConfigureAwait(false) : FieldRules.None;
        if (query.Parameters.Keys.FirstOrDefault(name => rules.Find(name) is { IsReadProtected: true }) is { } protectedName)
        {
            return Error.Denied(ReportingErrors.ParameterProtected, ReportingMessages.ParameterProtected, MessageArguments.Of(("dataset", definition.Code), ("parameter", protectedName)));
        }

        // 明细由贡献它的包自己查，取回后再统一收口
        var dataset = (IReportDataset)context.Services.GetRequiredService(registration.Implementation);
        var fetched = await dataset.QueryAsync(query with { Offset = offset, Limit = limit }, context).ConfigureAwait(false);
        if (!fetched.TryGetValue(out var rows))
        {
            return fetched.Error!;
        }

        return new ReportDatasetPage([.. rows.Rows.Select(row => Project(definition, row, rules))], rows.Total);
    }

    /// <summary>
    /// 只留声明的字段并套字段安全：受保护的文本按策略打码，其余类型的受保护字段一律为空
    /// </summary>
    /// <param name="definition">数据集定义</param>
    /// <param name="row">数据集返回的一行</param>
    /// <param name="rules">调用方的字段安全规则</param>
    /// <returns>按字段名索引的取值，声明了而没给的字段为 JSON 的 null</returns>
    private static Dictionary<string, JsonElement> Project(ReportDatasetDefinition definition, JsonElement row, FieldRules rules)
    {
        // 返回的行不是对象是数据集写错了，按缺陷抛出
        if (row.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException($"Report dataset '{definition.Code}' returned a row that is not a JSON object.");
        }

        var projected = new Dictionary<string, JsonElement>(definition.Fields.Count, StringComparer.Ordinal);
        foreach (var field in definition.Fields)
        {
            // 只认声明过的字段，数据集多给的不带出去
            var value = row.TryGetProperty(field.Name, out var raw) ? raw : _null;
            if (rules.Find(field.Name) is { IsReadProtected: true } rule)
            {
                value = value.ValueKind == JsonValueKind.String && rule.Mask(value.GetString()) is { } masked
                    ? JsonSerializer.SerializeToElement(masked, ReportingJsonContext.Default.String)
                    : _null;
            }

            projected[field.Name] = value;
        }

        return projected;
    }

    /// <summary>
    /// 核对参数并换成取数条件
    /// </summary>
    /// <param name="definition">数据集定义</param>
    /// <param name="input">调用方给的参数取值</param>
    /// <param name="context">调用上下文</param>
    /// <returns>取数条件，两个日期已换成起止时刻；不合格 <c>REPORTING_VALIDATION_006</c></returns>
    private async ValueTask<Result<ReportDatasetQuery>> ResolveParametersAsync(ReportDatasetDefinition definition, IReadOnlyDictionary<string, JsonElement> input, InvocationContext context)
    {
        // 没声明过的参数直接拒绝，不悄悄忽略
        var declared = (definition.Parameters ?? []).ToDictionary(static p => p.Name, StringComparer.Ordinal);
        if (input.Keys.FirstOrDefault(name => !declared.ContainsKey(name)) is { } unknown)
        {
            return InvalidParameter(definition, unknown, ReportingMessages.ParameterUnknown);
        }

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var parameter in declared.Values)
        {
            // 没给、给了 null 或空数组都算没填：必填的报错，选填的就不带这个条件
            if (!input.TryGetValue(parameter.Name, out var value) || value.ValueKind == JsonValueKind.Null || (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0))
            {
                if (parameter.Required)
                {
                    return InvalidParameter(definition, parameter.Name, ReportingMessages.ParameterRequired);
                }

                continue;
            }

            if (!IsValid(parameter, value))
            {
                return InvalidParameter(definition, parameter.Name, ReportingMessages.ParameterValueInvalid);
            }

            values[parameter.Name] = value.Clone();
        }

        // 没声明时间区间的数据集到此为止
        if (definition.TimeRange is not { } range)
        {
            return new ReportDatasetQuery(values, null, 0, 0);
        }

        var resolved = await TimeRangeAsync(definition, range, values, context).ConfigureAwait(false);
        if (!resolved.TryGetValue(out var timeRange))
        {
            return resolved.Error!;
        }

        // 两个日期已经换成起止时刻，不再当普通参数交给数据集
        values.Remove(range.From);
        values.Remove(range.To);
        return new ReportDatasetQuery(values, timeRange, 0, 0);
    }

    /// <summary>
    /// 两个日期参数换成业务时区里的起止时刻：缺的一端按缺省天数补，跨度不超过上限
    /// </summary>
    /// <param name="definition">数据集定义</param>
    /// <param name="range">时间区间的声明</param>
    /// <param name="values">核对过的参数取值</param>
    /// <param name="context">调用上下文</param>
    /// <returns>起止时刻（起含、止不含）；日期靠近日历两端、起晚于止或跨度超过上限 <c>REPORTING_VALIDATION_006</c></returns>
    private async ValueTask<Result<ReportTimeRange>> TimeRangeAsync(ReportDatasetDefinition definition, ReportDatasetTimeRange range, Dictionary<string, JsonElement> values, InvocationContext context)
    {
        var zoned = await TodayAsync(context).ConfigureAwait(false);
        if (!zoned.TryGetValue(out var today))
        {
            return zoned.Error!;
        }

        // 都没给取最近几天，只给起到今天为止，只给止从它往前推，都给了就照用
        var query = new ReportDatasetQuery(values, null, 0, 0);
        var given = (From: query.Day(range.From), To: query.Day(range.To));
        // 太靠近日历两端的日期，往前补天数、取次日或换时区都会越界，直接当取值不合格
        var earliest = DateOnly.MinValue.AddDays(range.DefaultDays + 1);
        var latest = DateOnly.MaxValue.AddDays(-2);
        if (given.From < earliest || given.From > latest)
        {
            return InvalidParameter(definition, range.From, ReportingMessages.ParameterValueInvalid);
        }

        if (given.To < earliest || given.To > latest)
        {
            return InvalidParameter(definition, range.To, ReportingMessages.ParameterValueInvalid);
        }

        var (from, to) = given switch
        {
            (null, null) => (today.Date.AddDays(1 - range.DefaultDays), today.Date),
            ({ } start, null) => (start, today.Date < start ? start : today.Date),
            (null, { } end) => (end.AddDays(1 - range.DefaultDays), end),
            ({ } start, { } end) => (start, end),
        };
        if (from > to)
        {
            return InvalidParameter(definition, range.From, ReportingMessages.TimeRangeReversed);
        }

        // 跨度把首尾两天都算上
        if (to.DayNumber - from.DayNumber + 1 > range.MaxDays)
        {
            return Error.Validation(ReportingErrors.ParameterInvalid, ReportingMessages.TimeRangeTooLong, MessageArguments.Of(("dataset", definition.Code), ("days", range.MaxDays)));
        }

        // 止取次日的起点，结束那天整天都算在内
        return new ReportTimeRange(StartOf(from, today.Zone), StartOf(to.AddDays(1), today.Zone));
    }

    /// <summary>
    /// 业务时区里的今天
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>日期与业务时区，业务时钟读不出时为那个失败</returns>
    private async ValueTask<Result<(DateOnly Date, TimeZoneInfo Zone)>> TodayAsync(InvocationContext context)
    {
        var now = time.GetUtcNow();
        // 没装业务时钟就按 UTC 切日
        if (clocks.FirstOrDefault() is not { } clock)
        {
            return (DateOnly.FromDateTime(now.UtcDateTime), TimeZoneInfo.Utc);
        }

        var day = await clock.DayOfAsync(now, context).ConfigureAwait(false);
        return day.TryGetValue(out var business)
            ? (business.Date, TimeZoneInfo.FindSystemTimeZoneById(business.TimeZone))
            : day.Error!;
    }

    /// <summary>
    /// 某一天在时区里的起始时刻
    /// </summary>
    /// <remarks>
    /// 取当天正午所在业务日的起点：夏令时跳过零点时也落在同一个业务日
    /// </remarks>
    /// <param name="date">日期</param>
    /// <param name="zone">时区</param>
    /// <returns>起始时刻</returns>
    private static DateTimeOffset StartOf(DateOnly date, TimeZoneInfo zone)
    {
        var noon = date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Unspecified);
        return BusinessDay.Of(new DateTimeOffset(noon, zone.GetUtcOffset(noon)), zone).Start;
    }

    /// <summary>
    /// 取值是否合参数的声明
    /// </summary>
    /// <param name="parameter">参数的声明</param>
    /// <param name="value">取值</param>
    /// <returns>合格为真</returns>
    private static bool IsValid(ReportDatasetParameter parameter, JsonElement value)
    {
        if (!parameter.Multiple)
        {
            return IsScalar(parameter, value);
        }

        // 多选的要给数组，个数有上限，每个值单独核对
        return value.ValueKind == JsonValueKind.Array && value.GetArrayLength() <= MaxValues && value.EnumerateArray().All(item => IsScalar(parameter, item));
    }

    /// <summary>
    /// 单个值是否合参数的类型
    /// </summary>
    /// <param name="parameter">参数的声明</param>
    /// <param name="value">单个值</param>
    /// <returns>合格为真，不认得的类型一律不合格</returns>
    private static bool IsScalar(ReportDatasetParameter parameter, JsonElement value) => parameter.Type switch
    {
        // 文本不能为空、长度有上限，声明了可选值的只认那几个
        ReportFieldTypes.Text => value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= MaxTextLength } text && (parameter.Options is null || parameter.Options.Contains(text, StringComparer.Ordinal)),
        ReportFieldTypes.Number => value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out _),
        ReportFieldTypes.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        ReportFieldTypes.Date => value.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        ReportFieldTypes.DateTime => value.ValueKind == JsonValueKind.String && DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _),
        _ => false,
    };

    /// <summary>
    /// 参数不合格的错误
    /// </summary>
    /// <param name="definition">数据集定义</param>
    /// <param name="parameter">参数名</param>
    /// <param name="message">指出哪里不合的消息键</param>
    /// <returns><c>REPORTING_VALIDATION_006</c>，参数里是数据集编码与参数名</returns>
    private static Error InvalidParameter(ReportDatasetDefinition definition, string parameter, string message)
        => Error.Validation(ReportingErrors.ParameterInvalid, message, MessageArguments.Of(("dataset", definition.Code), ("parameter", parameter)));
}

/// <summary>
/// 门卫处理过的一页明细
/// </summary>
/// <param name="Rows">行：只有声明的字段，已套字段安全</param>
/// <param name="Total">符合条件的总行数</param>
public sealed record ReportDatasetPage(IReadOnlyList<IReadOnlyDictionary<string, JsonElement>> Rows, long Total);
