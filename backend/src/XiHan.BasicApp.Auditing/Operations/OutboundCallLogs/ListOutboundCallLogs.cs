// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Auditing.Queries;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Auditing.Operations.OutboundCallLogs;

/// <summary>
/// 出站调用日志列表
/// </summary>
/// <remarks>
/// <c>POST /api/outbound-call-logs:list</c>。只看当前一侧（平台主体看平台的，租户主体看本租户的）；后台发起的调用都在平台一侧
/// </remarks>
/// <param name="queries">出站调用日志查询</param>
[Operation(Id, Expose = Expose.Http, Permission = AuditingPermissions.OutboundCallLogsRead)]
public sealed class ListOutboundCallLogs(OutboundCallLogQueries queries) : IOperation<PageRequest, PageResult<OutboundCallLogResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "outbound-call-logs.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<OutboundCallLogResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}
