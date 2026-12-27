// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Operations.BotConfigs;
using XiHan.BasicApp.Notification.Operations.Messaging;
using XiHan.BasicApp.Notification.Operations.TelegramBots;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Domain.Entities;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Queries;

/// <summary>
/// 模板、邮件与短信配置、发送记录的列表（都只看当前一侧，模板另带平台的）
/// </summary>
/// <remarks>
/// 筛选与排序逐个登记，未登记的报 <c>NOTIFICATION_VALIDATION_005</c>
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
/// <param name="bots">机器人配置服务</param>
public sealed class MessagingQueries(SqlSugarUnitOfWork unitOfWork, BotConfigService bots)
{
    /// <summary>
    /// 分页列出消息模板
    /// </summary>
    /// <remarks>
    /// 自己的与平台的（租户覆盖的两份都列出）；关键字匹配编码与名称；筛选渠道与语言 <c>eq / in</c>、是否启用 <c>eq</c>；缺省按排序、编码、语言
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页模板</returns>
    public Task<Result<PageResult<MessageTemplateResponse>>> TemplatesAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 本侧的与平台的一起列：租户覆盖了平台的模板时，同编码的两份都看得到
        var owner = SideRows.SideOf(context);
        var platform = TenantIds.Platform;
        var query = Owned<SysMessageTemplate>().Where(t => t.OwnerTenantId == owner || t.OwnerTenantId == platform);
        if (Keyword(request) is { } keyword)
        {
            query = query.Where(t => t.Code.Contains(keyword) || t.Name.Contains(keyword));
        }

        // 两个 switch 登记认得的筛选与排序；字段、运算符不认识或值解析不出来都落到 null，由 PageAsync 报错
        return PageAsync(query, request, context, (q, f, v) => (f.Field, f.Operator) switch
        {
            ("channel", "eq" or "in") when FilterEnums.Of<TemplateChannel>(v) is { } channels => q.Where(t => channels.Contains(t.Channel)),
            ("language", "eq" or "in") when LanguagesOf(v) is { } languages => q.Where(t => languages.Contains(t.Language)),
            ("isEnabled", "eq") when bool.TryParse(v, out var enabled) => q.Where(t => t.IsEnabled == enabled),
            _ => null,
        }, static (q, field, d) => field switch
        {
            "order" => q.OrderBy(t => t.Order, d),
            "code" => q.OrderBy(t => t.Code, d),
            "createdAt" => q.OrderBy(t => t.CreatedAt, d),
            _ => null,
        }, static q => q.OrderBy(t => t.Order).OrderBy(t => t.Code).OrderBy(t => t.Language), MessageTemplateResponse.From);
    }

    /// <summary>
    /// 分页列出邮件配置
    /// </summary>
    /// <remarks>
    /// 关键字匹配编码、名称与主机；筛选是否启用；缺省缺省配置在前、再按排序
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页配置</returns>
    public Task<Result<PageResult<EmailConfigResponse>>> EmailConfigsAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只列本侧的：租户没有缺省配置时由平台代发，但平台那份配置不在租户的列表里
        var owner = SideRows.SideOf(context);
        var query = Owned<SysEmailConfig>().Where(c => c.OwnerTenantId == owner);
        if (Keyword(request) is { } keyword)
        {
            query = query.Where(c => c.Code.Contains(keyword) || c.Name.Contains(keyword) || c.SmtpHost.Contains(keyword));
        }

        return PageAsync(query, request, context, (q, f, v) => (f.Field, f.Operator) switch
        {
            ("isEnabled", "eq") when bool.TryParse(v, out var enabled) => q.Where(c => c.IsEnabled == enabled),
            _ => null,
        }, static (q, field, d) => field switch
        {
            "order" => q.OrderBy(c => c.Order, d),
            "createdAt" => q.OrderBy(c => c.CreatedAt, d),
            _ => null,
        }, static q => q.OrderBy(c => c.IsDefault, OrderByType.Desc).OrderBy(c => c.Order).OrderBy(c => c.Code), EmailConfigResponse.From);
    }

    /// <summary>
    /// 分页列出短信配置
    /// </summary>
    /// <remarks>
    /// 关键字匹配编码与名称；筛选服务商 <c>eq / in</c>、是否启用；缺省缺省配置在前、再按排序
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页配置</returns>
    public Task<Result<PageResult<SmsConfigResponse>>> SmsConfigsAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只列本侧的，平台代发用的那份同样不列给租户
        var owner = SideRows.SideOf(context);
        var query = Owned<SysSmsConfig>().Where(c => c.OwnerTenantId == owner);
        if (Keyword(request) is { } keyword)
        {
            query = query.Where(c => c.Code.Contains(keyword) || c.Name.Contains(keyword));
        }

        return PageAsync(query, request, context, (q, f, v) => (f.Field, f.Operator) switch
        {
            ("provider", "eq" or "in") when FilterEnums.Of<SmsProvider>(v) is { } providers => q.Where(c => providers.Contains(c.Provider)),
            ("isEnabled", "eq") when bool.TryParse(v, out var enabled) => q.Where(c => c.IsEnabled == enabled),
            _ => null,
        }, static (q, field, d) => field switch
        {
            "order" => q.OrderBy(c => c.Order, d),
            "createdAt" => q.OrderBy(c => c.CreatedAt, d),
            _ => null,
        }, static q => q.OrderBy(c => c.IsDefault, OrderByType.Desc).OrderBy(c => c.Order).OrderBy(c => c.Code), SmsConfigResponse.From);
    }

    /// <summary>
    /// 分页列出机器人配置
    /// </summary>
    /// <remarks>
    /// 关键字匹配编码与名称；筛选服务商 <c>eq / in</c>、是否启用；缺省按服务商、缺省在前、再按排序
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页配置</returns>
    public Task<Result<PageResult<BotConfigResponse>>> BotConfigsAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只列本侧的：机器人不由平台代发，每一侧用自己的
        var owner = SideRows.SideOf(context);
        var query = Owned<SysBotConfig>().Where(c => c.OwnerTenantId == owner);
        if (Keyword(request) is { } keyword)
        {
            query = query.Where(c => c.Code.Contains(keyword) || c.Name.Contains(keyword));
        }

        return PageAsync(query, request, context, (q, f, v) => (f.Field, f.Operator) switch
        {
            ("provider", "eq" or "in") when FilterEnums.Of<BotProvider>(v) is { } providers => q.Where(c => providers.Contains(c.Provider)),
            ("isEnabled", "eq") when bool.TryParse(v, out var enabled) => q.Where(c => c.IsEnabled == enabled),
            _ => null,
        }, static (q, field, d) => field switch
        {
            "order" => q.OrderBy(c => c.Order, d),
            "createdAt" => q.OrderBy(c => c.CreatedAt, d),
            _ => null,
        }, static q => q.OrderBy(c => c.Provider).OrderBy(c => c.IsDefault, OrderByType.Desc).OrderBy(c => c.Order).OrderBy(c => c.Code), c => BotConfigResponse.From(c, bots));
    }

    /// <summary>
    /// 分页列出 Telegram 机器人（平台托管，不分侧）
    /// </summary>
    /// <remarks>
    /// 关键字匹配名称；筛选是否启用、是否兜底回复；缺省按排序再按名称
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页机器人</returns>
    public Task<Result<PageResult<TelegramBotResponse>>> TelegramBotsAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 机器人由平台托管、没有归属侧，不按侧过滤
        var query = Owned<SysTelegramBot>();
        if (Keyword(request) is { } keyword)
        {
            query = query.Where(b => b.Name.Contains(keyword));
        }

        return PageAsync(query, request, context, (q, f, v) => (f.Field, f.Operator) switch
        {
            ("isEnabled", "eq") when bool.TryParse(v, out var enabled) => q.Where(b => b.IsEnabled == enabled),
            ("enableFallbackReply", "eq") when bool.TryParse(v, out var fallback) => q.Where(b => b.EnableFallbackReply == fallback),
            ("enableTranslation", "eq") when bool.TryParse(v, out var translation) => q.Where(b => b.EnableTranslation == translation),
            _ => null,
        }, static (q, field, d) => field switch
        {
            "order" => q.OrderBy(b => b.Order, d),
            "name" => q.OrderBy(b => b.Name, d),
            "createdAt" => q.OrderBy(b => b.CreatedAt, d),
            _ => null,
        }, static q => q.OrderBy(b => b.Order).OrderBy(b => b.Name), TelegramBotResponse.From);
    }

    /// <summary>
    /// 分页列出邮件发送记录
    /// </summary>
    /// <remarks>
    /// 关键字匹配收件地址与主题；筛选状态 <c>eq / in</c>、模板与业务类型 <c>eq</c>、写入时间 <c>ge / le</c>；缺省按写入时间倒序
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页记录</returns>
    public Task<Result<PageResult<EmailRecordResponse>>> EmailsAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只看本侧发出的，由平台代发的也记在发送这一侧
        var owner = SideRows.SideOf(context);
        var query = Owned<SysEmail>().Where(e => e.OwnerTenantId == owner);
        if (Keyword(request) is { } keyword)
        {
            query = query.Where(e => e.ToEmail.Contains(keyword) || e.Subject.Contains(keyword));
        }

        return PageAsync(query, request, context, (q, f, v) => (f.Field, f.Operator) switch
        {
            ("status", "eq" or "in") when FilterEnums.Of<MessageSendStatus>(v) is { } statuses => q.Where(e => statuses.Contains(e.Status)),
            ("templateCode", "eq") => q.Where(e => e.TemplateCode == v),
            ("businessType", "eq") => q.Where(e => e.BusinessType == v),
            ("createdAt", "ge") when DateTimeOffset.TryParse(v, out var from) => q.Where(e => e.CreatedAt >= from),
            ("createdAt", "le") when DateTimeOffset.TryParse(v, out var to) => q.Where(e => e.CreatedAt <= to),
            _ => null,
        }, static (q, field, d) => field switch
        {
            "createdAt" => q.OrderBy(e => e.CreatedAt, d),
            "sentAt" => q.OrderBy(e => e.SentAt, d),
            _ => null,
        }, static q => q.OrderBy(e => e.CreatedAt, OrderByType.Desc), EmailRecordResponse.From);
    }

    /// <summary>
    /// 分页列出短信发送记录
    /// </summary>
    /// <remarks>
    /// 关键字匹配手机号与正文；筛选同邮件记录；缺省按写入时间倒序
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页记录</returns>
    public Task<Result<PageResult<SmsRecordResponse>>> SmsAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只看本侧发出的，口径同邮件记录
        var owner = SideRows.SideOf(context);
        var query = Owned<SysSms>().Where(s => s.OwnerTenantId == owner);
        if (Keyword(request) is { } keyword)
        {
            query = query.Where(s => s.ToPhone.Contains(keyword) || s.Content.Contains(keyword));
        }

        return PageAsync(query, request, context, (q, f, v) => (f.Field, f.Operator) switch
        {
            ("status", "eq" or "in") when FilterEnums.Of<MessageSendStatus>(v) is { } statuses => q.Where(s => statuses.Contains(s.Status)),
            ("templateCode", "eq") => q.Where(s => s.TemplateCode == v),
            ("businessType", "eq") => q.Where(s => s.BusinessType == v),
            ("createdAt", "ge") when DateTimeOffset.TryParse(v, out var from) => q.Where(s => s.CreatedAt >= from),
            ("createdAt", "le") when DateTimeOffset.TryParse(v, out var to) => q.Where(s => s.CreatedAt <= to),
            _ => null,
        }, static (q, field, d) => field switch
        {
            "createdAt" => q.OrderBy(s => s.CreatedAt, d),
            "sentAt" => q.OrderBy(s => s.SentAt, d),
            _ => null,
        }, static q => q.OrderBy(s => s.CreatedAt, OrderByType.Desc), SmsRecordResponse.From);
    }

    /// <summary>
    /// 取关键字
    /// </summary>
    /// <param name="request">分页请求</param>
    /// <returns>去掉首尾空白的关键字，没填为空</returns>
    private static string? Keyword(PageRequest request) => Texts.Trimmed(request.Keyword);

    /// <summary>
    /// 把筛选值解析成一组语言
    /// </summary>
    /// <param name="value">一个或逗号隔开的多个语言代码</param>
    /// <returns>语言代码；没有值或有一项不在 <see cref="MessageLanguages.All"/> 里为 <see langword="null"/>，由调用方报筛选不支持</returns>
    private static List<string>? LanguagesOf(string value)
    {
        var codes = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        return codes.Count > 0 && codes.All(static c => MessageLanguages.All.Any(l => string.Equals(l.Code, c, StringComparison.Ordinal))) ? codes : null;
    }

    /// <summary>
    /// 一张表里未删除的行
    /// </summary>
    /// <remarks>
    /// 不按侧过滤，归属由调用方自己加条件
    /// </remarks>
    /// <returns>查询</returns>
    private ISugarQueryable<T> Owned<T>()
        where T : Contracts.Entities.AppAuditedEntity, new()
        => unitOfWork.ConnectionFor(typeof(T)).Queryable<T>().Where(Undeleted<T>());

    /// <summary>
    /// 未删除的条件按具体类型的属性建
    /// </summary>
    /// <remarks>
    /// 与 <c>TenantScopedQuery</c> 同一做法，泛型基类上的成员表达式 SqlSugar 译不出列名
    /// </remarks>
    private static Expression<Func<T, bool>> Undeleted<T>()
        where T : Contracts.Entities.AppAuditedEntity
    {
        var row = Expression.Parameter(typeof(T), "e");
        return Expression.Lambda<Func<T, bool>>(Expression.Not(Expression.Property(row, nameof(Contracts.Entities.AppAuditedEntity.IsDeleted))), row);
    }

    /// <summary>
    /// 套上筛选与排序后取一页
    /// </summary>
    /// <param name="query">已按侧与关键字收窄的查询</param>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <param name="filter">套一个筛选（查询、筛选、值）；返回空即不支持</param>
    /// <param name="sort">套一个排序（查询、字段、方向）；返回空即不支持</param>
    /// <param name="fallback">没指定排序时的缺省排序</param>
    /// <param name="project">行转成响应</param>
    /// <returns>一页结果；有不支持的筛选或排序即 <c>NOTIFICATION_VALIDATION_005</c></returns>
    private static async Task<Result<PageResult<TResponse>>> PageAsync<T, TResponse>(
        ISugarQueryable<T> query,
        PageRequest request,
        InvocationContext context,
        Func<ISugarQueryable<T>, PageFilter, string, ISugarQueryable<T>?> filter,
        Func<ISugarQueryable<T>, string, OrderByType, ISugarQueryable<T>?> sort,
        Func<ISugarQueryable<T>, ISugarQueryable<T>> fallback,
        Func<T, TResponse> project)
        where T : class, IEntity<Guid>
    {
        // 筛选逐个套上，有一个不支持就整次报错，不悄悄忽略
        foreach (var f in request.Filters)
        {
            var filtered = filter(query, f, f.Value ?? string.Empty);
            if (filtered is null)
            {
                return Error.Validation(NotificationErrors.QueryUnsupported, NotificationMessages.FilterUnsupported, MessageArguments.Of(("field", f.Field), ("operator", f.Operator)));
            }

            query = filtered;
        }

        // 没指定排序用缺省的；指定了就按给的先后逐个套上，同样不放过不支持的字段
        if (request.Sorts.Count == 0)
        {
            query = fallback(query);
        }

        foreach (var s in request.Sorts)
        {
            var sorted = sort(query, s.Field, s.Descending ? OrderByType.Desc : OrderByType.Asc);
            if (sorted is null)
            {
                return Error.Validation(NotificationErrors.QueryUnsupported, NotificationMessages.SortUnsupported, MessageArguments.Of(("field", s.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<TResponse>(rows.Select(project).ToList(), total.Value, request.Page);
    }
}
