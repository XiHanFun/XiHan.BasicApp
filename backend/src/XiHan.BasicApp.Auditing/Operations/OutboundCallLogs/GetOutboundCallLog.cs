// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Auditing.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Auditing.Operations.OutboundCallLogs;

/// <summary>
/// 出站调用日志详情
/// </summary>
/// <remarks>
/// <c>GET /api/outbound-call-logs/{id}</c>。带正文摘要；不在当前一侧即找不到
/// </remarks>
/// <param name="queries">出站调用日志查询</param>
[Operation(Id, Expose = Expose.Http, Permission = AuditingPermissions.OutboundCallLogsRead)]
public sealed class GetOutboundCallLog(OutboundCallLogQueries queries) : IOperation<GetOutboundCallLogRequest, OutboundCallLogDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "outbound-call-logs.get";

    /// <inheritdoc />
    public ValueTask<Result<OutboundCallLogDetailResponse>> HandleAsync(GetOutboundCallLogRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.GetAsync(request.Id, context);
    }
}
