// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.BasicApp.Notification.Operations.Messaging;
using XiHan.BasicApp.Notification.Queries;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Operations.TelegramChatBindings;

/// <summary>
/// 分页列出本侧的 Telegram 群绑定
/// </summary>
/// <remarks>
/// <c>POST /api/telegram-chat-bindings:list</c>（含没用掉的绑定码，码本身不回显）
/// </remarks>
/// <param name="queries">查询</param>
[Operation(Id, Expose = Expose.Http, Permission = NotificationPermissions.TelegramChatBindingsRead)]
public sealed class ListTelegramChatBindings(TelegramChatBindingQueries queries) : IOperation<PageRequest, PageResult<TelegramChatBindingResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-chat-bindings.list";

    /// <inheritdoc />
    public async ValueTask<Result<PageResult<TelegramChatBindingResponse>>> HandleAsync(PageRequest request, InvocationContext context) => await queries.ListAsync(request, context).ConfigureAwait(false);
}

/// <summary>
/// 给本侧的一个主体生成群绑定码
/// </summary>
/// <remarks>
/// <c>POST /api/telegram-chat-bindings</c>：明文只返回这一次；机器人不存在 <c>NOTIFICATION_NOTFOUND_009</c>、主体类型没登记 <c>010</c>、本侧没有这个主体 <c>011</c>
/// 本实例在运行这个机器人时，命令带上 <c>@用户名</c>：群开着隐私模式时，机器人只稳定收到点名给它的命令
/// </remarks>
/// <param name="service">绑定服务</param>
/// <param name="runtime">运行中的机器人（取用户名）</param>
[Operation(Id, Expose = Expose.Http, Permission = NotificationPermissions.TelegramChatBindingsCreate)]
public sealed class CreateTelegramChatBinding(TelegramChatBindingService service, TelegramRuntime runtime) : IOperation<CreateTelegramChatBindingRequest, TelegramChatBindingCodeResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-chat-bindings.create";

    /// <inheritdoc />
    public async ValueTask<Result<TelegramChatBindingCodeResponse>> HandleAsync(CreateTelegramChatBindingRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 库里只存绑定码的散列，明文只有这一次拿得到
        var issued = await service.IssueAsync(SideRows.SideOf(context), request.ToDraft(), context).ConfigureAwait(false);
        if (!issued.TryGetValue(out var created))
        {
            return issued.Error!;
        }

        // 拼出能直接发到群里的命令；本实例没在运行这个机器人就不知道用户名，只能不点名
        var botId = created.Binding.BotId;
        var username = runtime.Bots.FirstOrDefault(b => b.Id == botId)?.Username;
        var command = string.IsNullOrEmpty(username) ? "/bind" : "/bind@" + username;
        return new TelegramChatBindingCodeResponse(created.Binding.Id, created.Code, command + " " + created.Code, created.Binding.CodeExpiresAt);
    }
}

/// <summary>
/// 批量确认群里提交的绑定
/// </summary>
/// <remarks>
/// <c>POST /api/telegram-chat-bindings:confirm</c>：只有待确认的能确认（<c>NOTIFICATION_CONFLICT_010</c>），群已有生效的绑定 <c>011</c>；确认后机器人在群里回一句「绑定成功」
/// </remarks>
/// <param name="service">绑定服务</param>
[Operation(Id, Expose = Expose.Http, Permission = NotificationPermissions.TelegramChatBindingsConfirm)]
public sealed class ConfirmTelegramChatBindings(TelegramChatBindingService service) : IOperation<MessagingIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-chat-bindings.confirm";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(MessagingIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await service.ConfirmAsync(SideRows.SideOf(context), request.Ids, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 批量解绑（含作废没用掉的绑定码）
/// </summary>
/// <remarks>
/// <c>DELETE /api/telegram-chat-bindings?ids=</c>：已在群里提交过的，机器人在群里说一声；没用掉的绑定码直接作废
/// </remarks>
/// <param name="service">绑定服务</param>
[Operation(Id, Expose = Expose.Http, Permission = NotificationPermissions.TelegramChatBindingsDelete)]
public sealed class DeleteTelegramChatBindings(TelegramChatBindingService service) : IOperation<MessagingIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-chat-bindings.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(MessagingIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await service.DeleteAsync(SideRows.SideOf(context), request.Ids, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 生成绑定码时的选项
/// </summary>
/// <remarks>
/// <c>GET /api/telegram-chat-bindings:options</c>：登记了的主体类型与平台的机器人（两侧都能选，只给名称）
/// </remarks>
/// <param name="service">绑定服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = NotificationPermissions.TelegramChatBindingsCreate)]
public sealed class GetTelegramChatBindingOptions(TelegramChatBindingService service) : IOperation<TelegramChatBindingOptionsRequest, TelegramChatBindingOptionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-chat-bindings.options";

    /// <inheritdoc />
    public async ValueTask<Result<TelegramChatBindingOptionsResponse>> HandleAsync(TelegramChatBindingOptionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var kinds = service.Owners().Select(o => new TelegramBindingOwnerKindResponse(o.Kind, context.Localize(o.LabelKey))).ToList();
        var bots = await TelegramChatBindingQueries.BotsAsync(context).ConfigureAwait(false);
        return new TelegramChatBindingOptionsResponse(kinds, bots);
    }
}

/// <summary>
/// 查一类主体的候选
/// </summary>
/// <remarks>
/// <c>GET /api/telegram-chat-bindings:owners</c>：按关键字搜，或按已选的键回显；只给当前一侧的，最多 50 条；类型没登记 <c>NOTIFICATION_NOTFOUND_010</c>
/// </remarks>
/// <param name="service">绑定服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = NotificationPermissions.TelegramChatBindingsCreate)]
public sealed class SearchTelegramChatBindingOwners(TelegramChatBindingService service) : IOperation<SearchTelegramChatBindingOwnersRequest, TelegramChatBindingOwnersResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "telegram-chat-bindings.owners";

    /// <summary>
    /// 一次最多的条数
    /// </summary>
    public const int Limit = 50;

    /// <inheritdoc />
    public async ValueTask<Result<TelegramChatBindingOwnersResponse>> HandleAsync(SearchTelegramChatBindingOwnersRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 主体类型由业务包登记，没登记的无从查起
        if (service.OwnerOf(request.OwnerKind) is not { } owner)
        {
            return Error.NotFound(NotificationErrors.TelegramBindingOwnerKindNotFound, NotificationMessages.TelegramBindingOwnerKindNotFound, MessageArguments.Of(("kind", request.OwnerKind)));
        }

        // 给了键是回显已选的，只按键取；没给键是按关键字搜，限制条数
        var keys = request.Keys is { Count: > 0 } ? request.Keys : null;
        var limit = keys?.Count ?? Limit;
        var found = await owner.SearchAsync(new TelegramBindingOwnerQuery(request.Keyword?.Trim(), keys, limit), context).ConfigureAwait(false);
        if (!found.TryGetValue(out var options))
        {
            return found.Error!;
        }

        return new TelegramChatBindingOwnersResponse(options.Take(limit).Select(static o => new TelegramBindingOwnerResponse(o.Key, o.Label)).ToList());
    }
}
