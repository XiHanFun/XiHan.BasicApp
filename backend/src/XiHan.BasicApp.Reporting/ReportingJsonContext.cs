// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.BasicApp.Reporting.Operations.ReportDatasetRows;
using XiHan.BasicApp.Reporting.Operations.ReportDatasets;
using XiHan.BasicApp.Reporting.Operations.Reports;

namespace XiHan.BasicApp.Reporting;

/// <summary>
/// 报表模块操作的请求 / 响应序列化上下文
/// </summary>
/// <remarks>
/// 源生成；枚举按字符串。缓存里的报表（<see cref="CachedReport"/>）也经它往返
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(PageRequest))]
[JsonSerializable(typeof(PageResult<ReportResponse>))]
[JsonSerializable(typeof(ReportIdRequest))]
[JsonSerializable(typeof(CreateReportRequest))]
[JsonSerializable(typeof(UpdateReportRequest))]
[JsonSerializable(typeof(PublishReportRequest))]
[JsonSerializable(typeof(RestoreReportVersionRequest))]
[JsonSerializable(typeof(SetReportStatusRequest))]
[JsonSerializable(typeof(ReportIdsRequest))]
[JsonSerializable(typeof(BrowseReportsRequest))]
[JsonSerializable(typeof(ResolveReportRequest))]
[JsonSerializable(typeof(ReportResponse))]
[JsonSerializable(typeof(ReportDetailResponse))]
[JsonSerializable(typeof(ReportVersionsResponse))]
[JsonSerializable(typeof(ReportCatalogResponse))]
[JsonSerializable(typeof(ResolvedReportResponse))]
[JsonSerializable(typeof(BatchResult))]
[JsonSerializable(typeof(ListReportDatasetsRequest))]
[JsonSerializable(typeof(ReportDatasetsResponse))]
[JsonSerializable(typeof(QueryReportDatasetRequest))]
[JsonSerializable(typeof(ReportDatasetRowsResponse))]
[JsonSerializable(typeof(ListReportDatasetRowsRequest))]
[JsonSerializable(typeof(PageResult<IReadOnlyDictionary<string, JsonElement>>))]
[JsonSerializable(typeof(CachedReport))]
[JsonSerializable(typeof(string))]
public sealed partial class ReportingJsonContext : JsonSerializerContext;
