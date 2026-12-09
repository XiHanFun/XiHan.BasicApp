// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.BasicApp.Reporting.Operations.Reports;
using XiHan.BasicApp.Runtime.Queries;

namespace XiHan.BasicApp.Reporting;

/// <summary>
/// 报表模块登记的字段安全实体
/// </summary>
/// <remarks>
/// 一个实体（报表）：列表的查询门控、新建的只读字段与修改、启停的只读字段，规则由 Access 的字段安全中间件统一套用。字段按详情响应生成（列表项是它去掉草稿 JSON 的子集）
/// 数据集取数套的是各业务包自己的字段安全实体（数据集定义里声明），不经这里
/// </remarks>
public static class ReportingFieldSecurity
{
    /// <summary>
    /// 登记本模块的实体与操作
    /// </summary>
    /// <param name="services">服务集合</param>
    public static void Register(IServiceCollection services)
        => services.AddFieldSecurity("reporting", ReportingJsonContext.Default, fields => fields
            .Entity<ReportDetailResponse>("reporting.reports", "reporting.reports.title", "reporting.reports.fields.")
                .Reads(ListReports.Id, GetReport.Id)
                .Creates(CreateReport.Id)
                .Updates<UpdateReportRequest>(UpdateReport.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysReport>(context, request.Id, ReportDetailResponse.From))
                .Updates<SetReportStatusRequest>(SetReportStatus.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysReport>(context, request.Id, ReportDetailResponse.From))
                .Keyword("reportCode", "reportName", "remark"));
}
