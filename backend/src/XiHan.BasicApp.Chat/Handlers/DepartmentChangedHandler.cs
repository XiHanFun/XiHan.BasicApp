// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Chat.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Handlers;

/// <summary>
/// 部门改了名或换了负责人：对齐部门群的名称与群主
/// </summary>
/// <remarks>
/// 订阅 Organization 的领域事件 <see cref="Topics.OrganizationDepartmentChanged"/>（竞争消费，信封带租户）
/// 只管已经建了的部门群；按处理时的部门资料对齐，乱序或重复投递都收敛到同一结果。真的改了才推会话变更给群里的人
/// 解不开或写库失败即投递失败、由代理重试
/// </remarks>
/// <param name="store">按侧读写聊天表</param>
/// <param name="conversations">会话服务</param>
/// <param name="push">推送</param>
public sealed class DepartmentChangedHandler(ChatStore store, ChatConversationService conversations, ChatPush push) : IMessageHandler
{
    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        var changed = JsonSerializer.Deserialize(delivery.Envelope.Data.Span, ChatJsonContext.Default.DepartmentChanged)
            ?? throw new InvalidOperationException($"Message '{delivery.Envelope.Id}' on '{delivery.Topic}' has no data.");
        var side = SideRows.SideOf(context);
        // 没人打开过这个部门的群：不用管，第一次打开时按当时的部门资料建
        if (await conversations.DepartmentConversationAsync(side, changed.DepartmentId, context.CancellationToken).ConfigureAwait(false) is not { } conversation)
        {
            return Result.Success();
        }

        var aligned = await conversations.AlignDepartmentAsync(side, conversation.Id, context.CancellationToken).ConfigureAwait(false);
        if (!aligned.TryGetValue(out var alignment))
        {
            return aligned.Error!;
        }

        // 本来就对得上（重复投递，或打开部门群时已经对齐过）就不打扰群里的人
        if (alignment.Changed)
        {
            var recipients = await store.MemberIdsAsync(side, conversation.Id, context.CancellationToken).ConfigureAwait(false);
            await push.ChangedAsync(side, conversation.Id, ChatRealtimeMethods.ChangeTypes.InfoChanged, recipients, context.CancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }
}
