// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;
using XiHan.BasicApp.OpenPlatform.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Webhooks.Inbound;

namespace XiHan.BasicApp.OpenPlatform.Operations.InboundWebhooks;

/// <summary>
/// 入站报文列表
/// </summary>
/// <remarks>
/// <c>POST /api/inbound-webhooks:list</c>。报文落平台库，只在平台一侧看
/// </remarks>
/// <param name="queries">入站报文查询</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.InboundWebhooksRead)]
public sealed class ListInboundWebhooks(InboundWebhookQueries queries) : IOperation<PageRequest, PageResult<InboundWebhookResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "inbound-webhooks.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<InboundWebhookResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 入站报文详情
/// </summary>
/// <remarks>
/// <c>GET /api/inbound-webhooks/{id}</c>。带查询串、请求头与请求体，签名、密钥、令牌这类值已打码
/// </remarks>
/// <param name="queries">入站报文查询</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.InboundWebhooksRead)]
public sealed class GetInboundWebhook(InboundWebhookQueries queries) : IOperation<InboundWebhookIdRequest, InboundWebhookDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "inbound-webhooks.get";

    /// <inheritdoc />
    public ValueTask<Result<InboundWebhookDetailResponse>> HandleAsync(InboundWebhookIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.GetAsync(request.Id, context);
    }
}

/// <summary>
/// 批量重放入站报文
/// </summary>
/// <remarks>
/// <c>POST /api/inbound-webhooks:replay</c>。用存下的原始报文再走一遍接收方：重新验签，通过后派发并以服务身份调用操作，处理次数加 1，结果回写报文；
/// 逐项给出结果（找不到、类型没有接收方、验签不通过与处理失败都是失败项），处理方必须幂等。回写独立于本次调用的事务
/// </remarks>
/// <param name="replayer">框架的重放器</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.InboundWebhooksReplay)]
public sealed class ReplayInboundWebhooks(WebhookReplayer replayer) : IOperation<ReplayInboundWebhooksRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "inbound-webhooks.replay";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(ReplayInboundWebhooksRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 一次挑得太多、存储读不出时整次失败，一条也没重放
        var replayed = await replayer.ReplayAsync(request.Ids.Select(static id => id.ToString("N")).ToList(), context.CancellationToken).ConfigureAwait(false);
        if (!replayed.TryGetValue(out var results))
        {
            return replayed.Error!;
        }

        // 其余逐条有结果，一条失败不影响别的，拆成成功与失败两组返回
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var result in results)
        {
            var id = InboundWebhookCodec.IdOf(result.Id);
            if (result.Outcome.IsSuccess)
            {
                succeeded.Add(id);
            }
            else
            {
                failed.Add(BatchFailure.From(id, result.Outcome.Error!));
            }
        }

        return new BatchResult(succeeded, failed);
    }
}
