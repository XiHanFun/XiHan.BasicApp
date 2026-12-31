// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Operations.Messaging;
using XiHan.BasicApp.Notification.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Operations.TelegramRelayRules;

/// <summary>
/// 分页列出 Telegram 中转规则
/// </summary>
/// <remarks>
/// <c>POST /api/telegram-relay-rules:list</c>
/// </remarks>
[Operation(Id, Expose = Expose.Http, Permission = NotificationPermissions.TelegramRelayRulesRead)]
public sealed class ListTelegramRelayRules : IOperation<PageRequest, PageResult<TelegramRelayRuleResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-relay-rules.list";

    /// <inheritdoc />
    public async ValueTask<Result<PageResult<TelegramRelayRuleResponse>>> HandleAsync(PageRequest request, InvocationContext context) => await TelegramRelayRuleQueries.ListAsync(request, context).ConfigureAwait(false);
}

/// <summary>
/// 取一条 Telegram 中转规则
/// </summary>
/// <remarks>
/// <c>GET /api/telegram-relay-rules/{id}</c>
/// </remarks>
/// <param name="service">规则服务</param>
[Operation(Id, Expose = Expose.Http, Permission = NotificationPermissions.TelegramRelayRulesRead)]
public sealed class GetTelegramRelayRule(TelegramRelayRuleService service) : IOperation<MessagingIdRequest, TelegramRelayRuleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-relay-rules.get";

    /// <inheritdoc />
    public async ValueTask<Result<TelegramRelayRuleResponse>> HandleAsync(MessagingIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var rule) ? await TelegramRelayRuleQueries.DescribeAsync(rule, context).ConfigureAwait(false) : found.Error!;
    }
}

/// <summary>
/// 编辑中转规则时的选项
/// </summary>
/// <remarks>
/// <c>GET /api/telegram-relay-rules:options</c>：能选的机器人
/// </remarks>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = NotificationPermissions.TelegramRelayRulesRead)]
public sealed class GetTelegramRelayRuleOptions : IOperation<TelegramRelayRuleOptionsRequest, TelegramRelayRuleOptionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-relay-rules.options";

    /// <inheritdoc />
    public async ValueTask<Result<TelegramRelayRuleOptionsResponse>> HandleAsync(TelegramRelayRuleOptionsRequest request, InvocationContext context)
        => new TelegramRelayRuleOptionsResponse(await TelegramChatBindingQueries.BotsAsync(context).ConfigureAwait(false));
}

/// <summary>
/// 新建 Telegram 中转规则
/// </summary>
/// <remarks>
/// <c>POST /api/telegram-relay-rules</c>（机器人不存在 <c>NOTIFICATION_NOTFOUND_009</c>、名单写法 <c>NOTIFICATION_VALIDATION_022</c>、正则 <c>023</c>、群 <c>024</c>、模板语法 <c>007</c>、成环 <c>NOTIFICATION_CONFLICT_015</c>）
/// </remarks>
/// <param name="service">规则服务</param>
[Operation(Id, Expose = Expose.Http, Permission = NotificationPermissions.TelegramRelayRulesCreate)]
public sealed class CreateTelegramRelayRule(TelegramRelayRuleService service) : IOperation<CreateTelegramRelayRuleRequest, TelegramRelayRuleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-relay-rules.create";

    /// <inheritdoc />
    public async ValueTask<Result<TelegramRelayRuleResponse>> HandleAsync(CreateTelegramRelayRuleRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var created = await service.CreateAsync(request.ToDraft(), context.CancellationToken).ConfigureAwait(false);
        return created.TryGetValue(out var rule) ? await TelegramRelayRuleQueries.DescribeAsync(rule, context).ConfigureAwait(false) : created.Error!;
    }
}

/// <summary>
/// 修改 Telegram 中转规则
/// </summary>
/// <remarks>
/// <c>PUT /api/telegram-relay-rules/{id}</c>（校验与新建相同）
/// </remarks>
/// <param name="service">规则服务</param>
[Operation(Id, Expose = Expose.Http, Permission = NotificationPermissions.TelegramRelayRulesUpdate)]
public sealed class UpdateTelegramRelayRule(TelegramRelayRuleService service) : IOperation<UpdateTelegramRelayRuleRequest, TelegramRelayRuleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-relay-rules.update";

    /// <inheritdoc />
    public async ValueTask<Result<TelegramRelayRuleResponse>> HandleAsync(UpdateTelegramRelayRuleRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var rule))
        {
            return found.Error!;
        }

        var updated = await service.UpdateAsync(rule, request.ToDraft(), context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : await TelegramRelayRuleQueries.DescribeAsync(rule, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 批量删除 Telegram 中转规则
/// </summary>
/// <remarks>
/// <c>DELETE /api/telegram-relay-rules?ids=</c>
/// </remarks>
/// <param name="service">规则服务</param>
[Operation(Id, Expose = Expose.Http, Permission = NotificationPermissions.TelegramRelayRulesDelete)]
public sealed class DeleteTelegramRelayRules(TelegramRelayRuleService service) : IOperation<MessagingIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-relay-rules.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(MessagingIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await service.DeleteAsync(request.Ids, context.CancellationToken).ConfigureAwait(false);
    }
}
