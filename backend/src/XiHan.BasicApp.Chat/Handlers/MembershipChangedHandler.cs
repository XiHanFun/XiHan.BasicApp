// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Chat.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Handlers;

/// <summary>
/// 部门归属变了：同步部门群的成员
/// </summary>
/// <remarks>
/// 订阅 Organization 的领域事件 <see cref="Topics.OrganizationMembershipChanged"/>（竞争消费，信封带租户）
/// 只同步已经建了的部门群，进了部门即入群、移出部门即出群，推会话变更给群里的人（被移出的人也收到）；进出的是部门负责人时群主一并跟着变
/// 以消息里的用户与部门为线索、按处理时的归属核对（同一用户进出部门的消息可能乱序到达），重复投递也只做一次，即按消息幂等
/// 解不开或写库失败即投递失败、由代理重试
/// </remarks>
/// <param name="store">按侧读写聊天表</param>
/// <param name="conversations">会话服务</param>
/// <param name="push">推送</param>
public sealed class MembershipChangedHandler(ChatStore store, ChatConversationService conversations, ChatPush push) : IMessageHandler
{
    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        var changed = JsonSerializer.Deserialize(delivery.Envelope.Data.Span, ChatJsonContext.Default.MembershipChanged)
            ?? throw new InvalidOperationException($"Message '{delivery.Envelope.Id}' on '{delivery.Topic}' has no data.");
        var side = SideRows.SideOf(context);
        var conversation = await conversations.DepartmentConversationAsync(side, changed.DepartmentId, context.CancellationToken).ConfigureAwait(false);
        if (conversation is null)
        {
            return Result.Success();
        }

        var userId = changed.UserId;
        var departmentId = changed.DepartmentId;
        var inDepartment = await (await TenantScopedQuery.ForAsync<SysUserDepartment>(context).ConfigureAwait(false)).Where(m => m.DepartmentId == departmentId && m.UserId == userId).AnyAsync(context.CancellationToken).ConfigureAwait(false);
        var member = await store.MemberAsync(side, conversation.Id, userId, context.CancellationToken).ConfigureAwait(false);
        if (inDepartment && member is null)
        {
            await conversations.AddMemberRowsAsync(side, conversation.Id, [userId], ownerUserId: null, context.CancellationToken).ConfigureAwait(false);
            var synced = await SyncAsync(side, conversation.Id, context).ConfigureAwait(false);
            if (synced.IsFailure)
            {
                return synced;
            }

            // 推给入群后的全体成员：其余成员的成员列表与人数同样要刷新
            var recipients = await store.MemberIdsAsync(side, conversation.Id, context.CancellationToken).ConfigureAwait(false);
            await push.ChangedAsync(side, conversation.Id, ChatRealtimeMethods.ChangeTypes.DepartmentJoined, recipients, context.CancellationToken).ConfigureAwait(false);
        }
        else if (!inDepartment && member is not null)
        {
            await store.Rows.SoftDeleteAsync(member, context.CancellationToken).ConfigureAwait(false);
            var synced = await SyncAsync(side, conversation.Id, context).ConfigureAwait(false);
            if (synced.IsFailure)
            {
                return synced;
            }

            // 剩下的成员刷新列表；被移出的人另收一种，端上直接把会话拿掉
            var recipients = await store.MemberIdsAsync(side, conversation.Id, context.CancellationToken).ConfigureAwait(false);
            await push.ChangedAsync(side, conversation.Id, ChatRealtimeMethods.ChangeTypes.DepartmentKicked, recipients, context.CancellationToken).ConfigureAwait(false);
            await push.ChangedAsync(side, conversation.Id, ChatRealtimeMethods.ChangeTypes.Removed, [userId], context.CancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 成员进出之后：重算成员数，再对齐群主
    /// </summary>
    /// <param name="side">侧（租户 ID）</param>
    /// <param name="conversationId">部门群</param>
    /// <param name="context">调用上下文</param>
    /// <returns>会话已经不在为失败</returns>
    private async Task<Result> SyncAsync(string side, Guid conversationId, InvocationContext context)
    {
        var recounted = await conversations.RecountAsync(side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (recounted.IsFailure)
        {
            return recounted.Error!;
        }

        // 负责人进了部门就当上群主，离开部门群里就没有群主
        var aligned = await conversations.AlignDepartmentAsync(side, conversationId, context.CancellationToken).ConfigureAwait(false);
        return aligned.IsFailure ? aligned.Error! : Result.Success();
    }
}
