// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;
using XiHan.BasicApp.OpenPlatform.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Operations.WebhookDeliveries;

/// <summary>
/// 本侧的 Webhook 投递列表
/// </summary>
/// <remarks>
/// <c>POST /api/webhook-deliveries:list</c>。可按事件、业务键、订阅、状态与入队时间检索
/// </remarks>
/// <param name="queries">查询</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.WebhookDeliveriesRead)]
public sealed class ListWebhookDeliveries(WebhookQueries queries) : IOperation<PageRequest, PageResult<WebhookDeliveryResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-deliveries.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<WebhookDeliveryResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListDeliveriesAsync(request, context);
    }
}

/// <summary>
/// Webhook 投递详情
/// </summary>
/// <remarks>
/// <c>GET /api/webhook-deliveries/{id}</c>。带请求体与最近一次的响应体
/// </remarks>
/// <param name="queries">查询</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.WebhookDeliveriesRead)]
public sealed class GetWebhookDelivery(WebhookQueries queries) : IOperation<WebhookDeliveryIdRequest, WebhookDeliveryDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-deliveries.get";

    /// <inheritdoc />
    public ValueTask<Result<WebhookDeliveryDetailResponse>> HandleAsync(WebhookDeliveryIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.GetDeliveryAsync(request.Id, context);
    }
}

/// <summary>
/// 批量重推 Webhook 投递
/// </summary>
/// <remarks>
/// <c>POST /api/webhook-deliveries:redeliver</c>。每一项另起一条新的投递（同一个事件 ID、目标地址与请求体，按订阅当前的密钥签名）立即发出，原来那条留作历史；
/// 还在等待的、订阅已删除或没启用的逐项失败
/// </remarks>
/// <param name="dispatcher">入队与排期</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.WebhookDeliveriesRedeliver)]
public sealed class RedeliverWebhookDeliveries(WebhookDispatcher dispatcher) : IOperation<RedeliverWebhookDeliveriesRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-deliveries.redeliver";

    /// <inheritdoc />
    public ValueTask<Result<BatchResult>> HandleAsync(RedeliverWebhookDeliveriesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return dispatcher.RedeliverAsync(context, request.Ids);
    }
}
