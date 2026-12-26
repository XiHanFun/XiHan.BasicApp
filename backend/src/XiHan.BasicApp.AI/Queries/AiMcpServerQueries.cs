// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Operations.McpServers;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.AI.Queries;

/// <summary>
/// 外部 MCP 服务的列表查询
/// </summary>
/// <remarks>
/// 关键字匹配编码、名称与地址；筛选：状态（<c>eq</c> / <c>in</c>）、是否开放给租户（<c>eq</c>）；
/// 排序：名称、编码、状态、上次拉取时间、排序号、创建时间，没给即排序号再名称升序。别的筛选与排序是 <c>AI_VALIDATION_101</c>
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
public sealed class AiMcpServerQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldName = "name";
    private const string FieldCode = "code";
    private const string FieldStatus = "status";
    private const string FieldAllowTenants = "allowTenants";
    private const string FieldSyncedAt = "syncedAt";
    private const string FieldOrder = "order";
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 分页列出外部 MCP 服务
    /// </summary>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页服务，带工具数</returns>
    public async ValueTask<Result<PageResult<McpServerResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var query = await TenantScopedQuery.ForAsync<SysAiMcpServer>(unitOfWork.ConnectionFor(typeof(SysAiMcpServer)), context).ConfigureAwait(false);
        // 关键字命中编码、名称或地址
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(s => s.Code.Contains(keyword) || s.Name.Contains(keyword) || s.Endpoint.Contains(keyword));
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
            query = query.OrderBy(s => s.Order, OrderByType.Asc).OrderBy(s => s.Name, OrderByType.Asc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldName => query.OrderBy(s => s.Name, direction),
                FieldCode => query.OrderBy(s => s.Code, direction),
                FieldStatus => query.OrderBy(s => s.Status, direction),
                FieldSyncedAt => query.OrderBy(s => s.SyncedAt, direction),
                FieldOrder => query.OrderBy(s => s.Order, direction),
                FieldCreatedAt => query.OrderBy(s => s.CreatedAt, direction),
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
        var counts = await CountToolsAsync(rows.Select(static s => s.Id).ToList(), context.CancellationToken).ConfigureAwait(false);
        return new PageResult<McpServerResponse>(rows.Select(s => McpServerResponse.From(s, counts.GetValueOrDefault(s.Id))).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 投影一个服务，带上工具数
    /// </summary>
    /// <param name="server">外部 MCP 服务</param>
    /// <param name="context">调用上下文</param>
    /// <returns>响应</returns>
    public async Task<McpServerResponse> ProjectAsync(SysAiMcpServer server, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(context);
        var counts = await CountToolsAsync([server.Id], context.CancellationToken).ConfigureAwait(false);
        return McpServerResponse.From(server, counts.GetValueOrDefault(server.Id));
    }

    /// <summary>
    /// 数各服务的工具
    /// </summary>
    /// <param name="serverIds">服务 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按服务的工具数；没有工具的不在里面</returns>
    private async Task<Dictionary<Guid, McpToolCounts>> CountToolsAsync(List<Guid> serverIds, CancellationToken cancellationToken)
    {
        if (serverIds.Count == 0)
        {
            return [];
        }

        // 按服务与是否放行分组，一次查完这一页的
        var rows = await unitOfWork.ConnectionFor(typeof(SysAiMcpTool)).Queryable<SysAiMcpTool>()
            .Where(t => serverIds.Contains(t.ServerId))
            .GroupBy(t => new { t.ServerId, t.IsApproved })
            .Select(t => new { t.ServerId, t.IsApproved, Count = SqlFunc.AggregateCount(t.Id) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(static r => r.ServerId).ToDictionary(static g => g.Key, static g => new McpToolCounts(g.Sum(static r => r.Count), g.Where(static r => r.IsApproved).Sum(static r => r.Count)));
    }

    /// <summary>
    /// 在查询上叠加一个筛选
    /// </summary>
    /// <param name="query">查询</param>
    /// <param name="filter">筛选：字段、运算符与值</param>
    /// <returns>加了条件的查询；字段、运算符或值不支持即 <c>AI_VALIDATION_101</c></returns>
    private static Result<ISugarQueryable<SysAiMcpServer>> Apply(ISugarQueryable<SysAiMcpServer> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            (FieldStatus, "eq" or "in") when FilterEnums.Of<AiStatus>(value) is { } statuses => Result.Success(query.Where(s => statuses.Contains(s.Status))),
            (FieldAllowTenants, "eq") when bool.TryParse(value, out var allowTenants) => Result.Success(query.Where(s => s.AllowTenants == allowTenants)),
            _ => Error.Validation(AIErrors.QueryUnsupported, AIMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }
}
