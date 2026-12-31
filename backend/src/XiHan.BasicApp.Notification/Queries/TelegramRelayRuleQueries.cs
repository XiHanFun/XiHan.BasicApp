// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Operations.TelegramRelayRules;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Queries;

/// <summary>
/// Telegram 中转规则的列表
/// </summary>
/// <remarks>
/// 平台托管、不分侧；筛选与排序逐个登记，未登记的报 <c>NOTIFICATION_VALIDATION_005</c>
/// </remarks>
public static class TelegramRelayRuleQueries
{
    /// <summary>
    /// 分页列出中转规则
    /// </summary>
    /// <remarks>
    /// 关键字匹配两边的名单、写法与备注；筛选启用与机器人 <c>eq</c>；缺省按创建时间倒序
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页规则</returns>
    public static async Task<Result<PageResult<TelegramRelayRuleResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var query = await TenantScopedQuery.ForAsync<SysTelegramRelayRule>(context).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(r => r.SourceSenders.Contains(keyword) || r.TargetSenders.Contains(keyword) || r.Template.Contains(keyword) || (r.Remark != null && r.Remark.Contains(keyword)));
        }

        // 筛选逐个套上；字段、运算符没登记或值解析不出来都得 null，整次查询报错而不是悄悄忽略
        foreach (var f in request.Filters)
        {
            var value = f.Value ?? string.Empty;
            ISugarQueryable<SysTelegramRelayRule>? filtered = (f.Field, f.Operator) switch
            {
                ("isEnabled", "eq") when bool.TryParse(value, out var enabled) => query.Where(r => r.IsEnabled == enabled),
                ("botId", "eq") when Guid.TryParse(value, out var botId) => query.Where(r => r.BotId == botId),
                _ => null,
            };
            if (filtered is null)
            {
                return Error.Validation(NotificationErrors.QueryUnsupported, NotificationMessages.FilterUnsupported, MessageArguments.Of(("field", f.Field), ("operator", f.Operator)));
            }

            query = filtered;
        }

        // 没指定排序即按创建时间倒序，指定了就按给的先后逐个套上
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(r => r.CreatedAt, OrderByType.Desc);
        }

        foreach (var s in request.Sorts)
        {
            var direction = s.Descending ? OrderByType.Desc : OrderByType.Asc;
            ISugarQueryable<SysTelegramRelayRule>? sorted = s.Field switch
            {
                "createdAt" => query.OrderBy(r => r.CreatedAt, direction),
                "waitMinutes" => query.OrderBy(r => r.WaitMinutes, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(NotificationErrors.QueryUnsupported, NotificationMessages.SortUnsupported, MessageArguments.Of(("field", s.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
        var names = await BotNamesAsync(rows, context).ConfigureAwait(false);
        return new PageResult<TelegramRelayRuleResponse>(rows.Select(r => TelegramRelayRuleResponse.From(r, names.GetValueOrDefault(r.BotId))).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 一条规则连同机器人的名称
    /// </summary>
    /// <param name="rule">规则</param>
    /// <param name="context">调用上下文</param>
    /// <returns>响应</returns>
    public static async Task<TelegramRelayRuleResponse> DescribeAsync(SysTelegramRelayRule rule, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(context);
        return TelegramRelayRuleResponse.From(rule, (await BotNamesAsync([rule], context).ConfigureAwait(false)).GetValueOrDefault(rule.BotId));
    }

    /// <summary>
    /// 规则用到的机器人的名称
    /// </summary>
    /// <param name="rows">规则</param>
    /// <param name="context">调用上下文</param>
    /// <returns>机器人 ID 到名称；已删除的没有</returns>
    private static async Task<Dictionary<Guid, string>> BotNamesAsync(List<SysTelegramRelayRule> rows, InvocationContext context)
    {
        // 规则里只存机器人 ID，名称按用到的一次查出
        var botIds = rows.Select(static r => r.BotId).Distinct().ToList();
        if (botIds.Count == 0)
        {
            return [];
        }

        var bots = await (await TenantScopedQuery.ForAsync<SysTelegramBot>(context).ConfigureAwait(false)).Where(b => botIds.Contains(b.Id)).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return bots.ToDictionary(static b => b.Id, static b => b.Name);
    }
}
