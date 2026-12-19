// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Operations.TelegramChatBindings;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Queries;

/// <summary>
/// Telegram 群绑定的列表（只看当前一侧的）
/// </summary>
/// <remarks>
/// 筛选与排序逐个登记，未登记的报 <c>NOTIFICATION_VALIDATION_005</c>
/// </remarks>
/// <param name="service">绑定服务（主体类型的名称）</param>
public sealed class TelegramChatBindingQueries(TelegramChatBindingService service)
{
    /// <summary>
    /// 分页列出本侧的群绑定
    /// </summary>
    /// <remarks>
    /// 关键字匹配主体显示名、主体键与群名称；筛选状态 <c>eq / in</c>、机器人与主体类型 <c>eq</c>；缺省按生成时间倒序
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页绑定</returns>
    public async Task<Result<PageResult<TelegramChatBindingResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 群绑定落平台库、按归属侧区分，只取当前一侧的
        var query = (await TenantScopedQuery.ForAsync<SysTelegramChatBinding>(context).ConfigureAwait(false)).OwnedByCurrentTenant(context);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(b => b.OwnerName.Contains(keyword) || b.OwnerKey.Contains(keyword) || (b.ChatTitle != null && b.ChatTitle.Contains(keyword)));
        }

        // 筛选逐个套上；字段、运算符没登记或值解析不出来都得 null，整次查询报错而不是悄悄忽略
        foreach (var f in request.Filters)
        {
            var value = f.Value ?? string.Empty;
            ISugarQueryable<SysTelegramChatBinding>? filtered = (f.Field, f.Operator) switch
            {
                ("status", "eq" or "in") when Enums.Of<TelegramChatBindingStatus>(value) is { } statuses => query.Where(b => statuses.Contains(b.Status)),
                ("botId", "eq") when Guid.TryParse(value, out var botId) => query.Where(b => b.BotId == botId),
                ("ownerKind", "eq") => query.Where(b => b.OwnerKind == value),
                _ => null,
            };
            if (filtered is null)
            {
                return Error.Validation(NotificationErrors.QueryUnsupported, NotificationMessages.FilterUnsupported, MessageArguments.Of(("field", f.Field), ("operator", f.Operator)));
            }

            query = filtered;
        }

        // 没指定排序即按生成时间倒序，指定了就按给的先后逐个套上
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(b => b.CreatedAt, OrderByType.Desc);
        }

        foreach (var s in request.Sorts)
        {
            var direction = s.Descending ? OrderByType.Desc : OrderByType.Asc;
            ISugarQueryable<SysTelegramChatBinding>? sorted = s.Field switch
            {
                "createdAt" => query.OrderBy(b => b.CreatedAt, direction),
                "codeExpiresAt" => query.OrderBy(b => b.CodeExpiresAt, direction),
                "confirmedAt" => query.OrderBy(b => b.ConfirmedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(NotificationErrors.QueryUnsupported, NotificationMessages.SortUnsupported, MessageArguments.Of(("field", s.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        // 绑定里只存机器人 ID，名称按这一页用到的一次查出
        var botIds = rows.Select(static b => b.BotId).Distinct().ToList();
        var botNames = new Dictionary<Guid, string>();
        if (botIds.Count > 0)
        {
            var bots = await (await TenantScopedQuery.ForAsync<SysTelegramBot>(context).ConfigureAwait(false)).Where(b => botIds.Contains(b.Id)).ToListAsync(context.CancellationToken).ConfigureAwait(false);
            botNames = bots.ToDictionary(static b => b.Id, static b => b.Name);
        }

        // 主体类型的名称按查看人的语言翻；类型已没有业务包登记时显示类型本身
        var labels = service.Owners().ToDictionary(static o => o.Kind, o => context.Localize(o.LabelKey), StringComparer.Ordinal);
        var items = rows.Select(b => TelegramChatBindingResponse.From(b, botNames.GetValueOrDefault(b.BotId), labels.GetValueOrDefault(b.OwnerKind) ?? b.OwnerKind)).ToList();
        return new PageResult<TelegramChatBindingResponse>(items, total.Value, request.Page);
    }

    /// <summary>
    /// 能绑群的机器人（未删除的，按排序与名称）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>机器人</returns>
    public static async Task<IReadOnlyList<TelegramBindingBotResponse>> BotsAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var rows = await (await TenantScopedQuery.ForAsync<SysTelegramBot>(context).ConfigureAwait(false))
            .OrderBy(b => b.Order).OrderBy(b => b.Name)
            .Take(1000)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return rows.Select(static b => new TelegramBindingBotResponse(b.Id, b.Name, b.IsEnabled)).ToList();
    }
}
