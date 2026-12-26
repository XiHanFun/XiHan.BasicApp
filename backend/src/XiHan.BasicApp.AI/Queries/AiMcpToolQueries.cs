// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Operations.AiAssistants;
using XiHan.BasicApp.AI.Operations.McpTools;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.AI.Queries;

/// <summary>
/// 外部工具的列表查询
/// </summary>
/// <remarks>
/// 关键字匹配对方的工具名与说明；筛选（都是 <c>eq</c>）：所属服务、是否放行、对方是否声明只读；
/// 排序：对方的工具名、是否放行、是否只读，没给即工具名升序。别的筛选与排序是 <c>AI_VALIDATION_101</c>
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
public sealed class AiMcpToolQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldServerId = "serverId";
    private const string FieldRemoteName = "remoteName";
    private const string FieldIsApproved = "isApproved";
    private const string FieldIsReadOnly = "isReadOnly";

    /// <summary>
    /// 分页列出外部工具
    /// </summary>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页工具</returns>
    public async ValueTask<Result<PageResult<McpToolResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var query = await TenantScopedQuery.ForAsync<SysAiMcpTool>(unitOfWork.ConnectionFor(typeof(SysAiMcpTool)), context).ConfigureAwait(false);
        // 关键字命中对方的工具名或说明
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(t => t.RemoteName.Contains(keyword) || t.Description!.Contains(keyword));
        }

        // 筛选逐个叠加，有一个不支持就整个请求失败，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 没指定排序用缺省的；指定了按给的先后依次排
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(t => t.RemoteName, OrderByType.Asc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldRemoteName => query.OrderBy(t => t.RemoteName, direction),
                FieldIsApproved => query.OrderBy(t => t.IsApproved, direction),
                FieldIsReadOnly => query.OrderBy(t => t.IsReadOnly, direction),
                _ => null,
            };
            // 不支持的排序字段
            if (sorted is null)
            {
                return Error.Validation(AIErrors.QueryUnsupported, AIMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<McpToolResponse>(rows.Select(McpToolResponse.From).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 助手现在能勾选的外部工具
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>启用的服务里已放行的工具，按服务的排序再按工具名</returns>
    public async Task<IReadOnlyList<AiAssistantToolItem>> ListSelectableAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var connection = unitOfWork.ConnectionFor(typeof(SysAiMcpServer));
        var servers = await connection.Queryable<SysAiMcpServer>().Where(s => s.Status == AiStatus.Active && !s.IsDeleted).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var serverIds = servers.Select(static s => s.Id).ToList();
        // 没有启用的服务就不用查工具
        var tools = serverIds.Count == 0 ? [] : await connection.Queryable<SysAiMcpTool>().Where(t => t.IsApproved && serverIds.Contains(t.ServerId)).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return servers.OrderBy(static s => s.Order).ThenBy(static s => s.Name, StringComparer.Ordinal)
            .GroupJoin(tools, static s => s.Id, static t => t.ServerId, static (server, owned) => owned
                .OrderBy(static t => t.RemoteName, StringComparer.Ordinal)
                .Select(tool => new AiAssistantToolItem(tool.Name, tool.Description, server.Name, tool.RemoteName)))
            .SelectMany(static items => items)
            .ToList();
    }

    /// <summary>
    /// 在查询上叠加一个筛选
    /// </summary>
    /// <param name="query">查询</param>
    /// <param name="filter">筛选：字段、运算符与值</param>
    /// <returns>加了条件的查询；字段、运算符或值不支持即 <c>AI_VALIDATION_101</c></returns>
    private static Result<ISugarQueryable<SysAiMcpTool>> Apply(ISugarQueryable<SysAiMcpTool> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            (FieldServerId, "eq") when Guid.TryParse(value, out var serverId) => Result.Success(query.Where(t => t.ServerId == serverId)),
            (FieldIsApproved, "eq") when bool.TryParse(value, out var isApproved) => Result.Success(query.Where(t => t.IsApproved == isApproved)),
            (FieldIsReadOnly, "eq") when bool.TryParse(value, out var isReadOnly) => Result.Success(query.Where(t => t.IsReadOnly == isReadOnly)),
            _ => Error.Validation(AIErrors.QueryUnsupported, AIMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }
}
