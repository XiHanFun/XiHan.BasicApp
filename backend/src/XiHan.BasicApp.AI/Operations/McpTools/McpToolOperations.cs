// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Queries;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.AI.Operations.McpTools;

/// <summary>
/// 外部工具列表
/// </summary>
/// <remarks>
/// <c>POST /api/mcp-tools:list</c>。筛选与排序见 <see cref="AiMcpToolQueries"/>
/// </remarks>
/// <param name="queries">外部工具查询</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = AIPermissions.McpToolsRead)]
public sealed class ListMcpTools(AiMcpToolQueries queries) : IOperation<PageRequest, PageResult<McpToolResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "mcp-tools.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<McpToolResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 批量放行或收回外部工具
/// </summary>
/// <remarks>
/// <c>POST /api/mcp-tools:set-approval</c>。逐项：不存在 <c>AI_NOTFOUND_106</c>；放行时交回的并发戳与当前的不同 <c>AI_CONFLICT_110</c>：说明可能刚被重新拉取改掉，看过的不是这一份
/// 放行之后助手才能勾选；收回之后助手的下一次回复就不带它
/// </remarks>
/// <param name="tools">外部工具仓储</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = AIPermissions.McpToolsUpdate)]
public sealed class SetMcpToolApproval(IRepository<SysAiMcpTool, Guid> tools) : IOperation<SetMcpToolApprovalRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "mcp-tools.set-approval";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(SetMcpToolApprovalRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = (await tools.FindManyAsync(request.Items.Select(static i => i.Id).ToList(), context.CancellationToken).ConfigureAwait(false)).ToDictionary(static t => t.Id);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐项处理：找不到的与看过之后变了的记进失败，不影响其余；写库出错才让整个调用失败
        foreach (var item in request.Items.DistinctBy(static i => i.Id))
        {
            if (!found.TryGetValue(item.Id, out var tool))
            {
                failed.Add(new BatchFailure(item.Id, AIErrors.McpToolNotFound, AIMessages.McpToolNotFound.L(("id", item.Id))));
                continue;
            }

            // 收回只会更严，变没变过都照做；放行必须是看过的那一份
            if (request.Approved && !string.Equals(tool.ConcurrencyStamp, item.ConcurrencyStamp, StringComparison.Ordinal))
            {
                failed.Add(new BatchFailure(item.Id, AIErrors.McpToolChanged, AIMessages.McpToolChanged.L(("name", tool.RemoteName))));
                continue;
            }

            // 本来就是这个样子的不重复写
            if (tool.IsApproved != request.Approved)
            {
                tool.IsApproved = request.Approved;
                var updated = await tools.UpdateAsync(tool, context.CancellationToken).ConfigureAwait(false);
                if (updated.IsFailure)
                {
                    return updated.Error!;
                }
            }

            succeeded.Add(item.Id);
        }

        return new BatchResult(succeeded, failed);
    }
}
