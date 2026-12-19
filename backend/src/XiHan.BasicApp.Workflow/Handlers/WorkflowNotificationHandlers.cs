// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Events;
using XiHan.Framework.Workflow.Abstractions.Serialization;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Workflow.Handlers;

/// <summary>
/// 通知处理器共用的去重与站内投递（作用域）
/// </summary>
/// <remarks>
/// 经 Notification 的站内待办投递发「待办」类站内信，链接到审批中心；Notification 没装时不发，投递返回失败只记日志、不阻断流程
/// 去重照设计稿 D7：第一次处理一条消息时在同一个事务里写回执，再投递时看到回执即跳过
/// 文案按收件人的界面语言出（<see cref="IUserLocales"/>，偏好里同步的语言），收件人按语言分组各投一条；没存语言的按这次调用的区域，
/// 后台恢复流程时调用没有区域，落到缺省区域
/// </remarks>
/// <param name="rows">按侧读写</param>
/// <param name="ids">ID 生成</param>
/// <param name="deliveries">站内待办投递（Notification 实现）</param>
/// <param name="locales">用户的界面语言</param>
/// <param name="texts">文案</param>
/// <param name="logger">日志</param>
public sealed partial class WorkflowNotifier(SideRows rows, IIdGenerator<Guid> ids, IEnumerable<IInboxDelivery> deliveries, IUserLocales locales, WorkflowTexts texts, ILogger<WorkflowNotifier> logger)
{
    /// <summary>
    /// 审批中心「待我审批」
    /// </summary>
    public const string TodoLink = "/workflow/approvals?tab=todo";

    /// <summary>
    /// 审批中心「抄送我的」
    /// </summary>
    public const string CcLink = "/workflow/approvals?tab=cc";

    /// <summary>
    /// 审批中心「我发起的」
    /// </summary>
    public const string StartedLink = "/workflow/approvals?tab=started";

    /// <summary>
    /// 站内信的业务类型
    /// </summary>
    public const string BusinessType = "workflow";

    /// <summary>
    /// 第一次处理这条消息时写回执并返回 <c>true</c>，处理过的返回 <c>false</c>
    /// </summary>
    /// <param name="delivery">投递</param>
    /// <param name="context">调用上下文</param>
    /// <returns>是否第一次</returns>
    public async Task<bool> FirstTimeAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        var messageId = delivery.Envelope.Id;
        // 已有回执说明这条消息处理过了
        if (await rows.Records<SysWorkflowMessageReceipt>(side).AnyAsync(r => r.MessageId == messageId, context.CancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        // 回执与后面的处理在同一个事务里：处理失败一起回滚，重投时还能再处理
        await rows.AppendAsync(new SysWorkflowMessageReceipt { Id = ids.NewId(), TenantId = side, MessageId = messageId, Topic = delivery.Topic }, context.CancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// 给一组用户投一条待办类站内信
    /// </summary>
    /// <remarks>
    /// 收件人按界面语言分组，每组按自己的区域出一次文案、投一条
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="users">收件人</param>
    /// <param name="render">按区域出标题与正文</param>
    /// <param name="link">审批中心的链接</param>
    /// <param name="businessId">业务 ID（任务或实例）</param>
    public async Task DeliverAsync(InvocationContext context, IReadOnlyCollection<Guid> users, Func<string, (string Title, string Content)> render, string link, Guid businessId)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(render);
        // 没有收件人，或没装站内信的投递，都不用发
        if (users.Count == 0 || !deliveries.Any())
        {
            return;
        }

        // 各人用自己存下的界面语言，没存过的用这次调用的区域
        var preferred = await locales.PreferredAsync(users, context.CancellationToken).ConfigureAwait(false);
        var fallback = texts.LocaleOf(context);
        // 同一种语言的人合成一条投递
        foreach (var group in users.Distinct().GroupBy(u => preferred.TryGetValue(u, out var locale) ? texts.Negotiate(locale) : fallback, StringComparer.Ordinal))
        {
            var (title, content) = render(group.Key);
            var recipients = group.ToList();
            foreach (var delivery in deliveries)
            {
                var delivered = await delivery.DeliverAsync(context, new InboxMessage(recipients, title, content, link, BusinessType, businessId.ToString())).ConfigureAwait(false);
                // 投不出去只记日志，流程照常往下走
                if (delivered.IsFailure)
                {
                    LogDeliveryFailed(logger, delivered.Error!.Code, businessId);
                }
            }
        }
    }

    /// <summary>
    /// 记一条站内信没投出去
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="code">失败的错误码</param>
    /// <param name="businessId">业务 ID（任务或实例）</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "A workflow notification was not delivered ({Code}) for {BusinessId}; the workflow goes on.")]
    private static partial void LogDeliveryFailed(ILogger logger, string code, Guid businessId);
}

/// <summary>
/// 用户任务创建：按审批代理转交，通知受理人与抄送人，写抄送记录
/// </summary>
/// <remarks>
/// 订阅 <see cref="WorkflowTopics.TaskCreated"/>（竞争消费，信封带租户）
/// 受理人这时有生效的审批代理即转给代理人（写一条代理记录，代理人经转办事件收通知），否则受理人收「待办审批」
/// 被抄送人收「抄送」并写一条抄送记录。依次审批每一轮、会签每个受理人的任务都带着同一串抄送人，同一实例同一节点对同一人只记一次、也只通知一次
/// </remarks>
/// <param name="notifier">去重与投递</param>
/// <param name="records">审批记录</param>
/// <param name="texts">文案</param>
/// <param name="delegations">审批代理</param>
public sealed class TaskCreatedHandler(WorkflowNotifier notifier, WorkflowTaskRecords records, WorkflowTexts texts, WorkflowDelegations delegations) : IMessageHandler
{
    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        // 处理过的消息不再通知一遍
        if (!await notifier.FirstTimeAsync(delivery, context).ConfigureAwait(false))
        {
            return Result.Success();
        }

        var data = WorkflowJson.DeserializeEvent(delivery.Envelope.Data.Span);
        // 事件没带任务或节点，没有待办可通知
        if (data.TaskId is null || data.NodeId is null)
        {
            return Result.Success();
        }

        var taskId = WorkflowIds.ToContract(data.TaskId);
        var instanceId = WorkflowIds.ToContract(data.InstanceId);
        var instanceTitle = data.Title ?? data.DefinitionName;
        var title = WorkflowPayload.Text(data.Payload, UserTaskPayloadKeys.Title) ?? instanceTitle;
        var snapshot = new WorkflowTaskSnapshot(taskId, instanceId, data.DefinitionId, data.DefinitionName, instanceTitle, data.NodeId, title, data.CorrelationId, data.At);
        // 退回给发起人的待办只能本人重新提交：不按审批代理转交，通知写明被退回
        var resubmit = data.Payload?[UserTaskPayloadKeys.Resubmit] is JsonValue flag && flag.TryGetValue<bool>(out var value) && value;
        // 其余待办先看受理人有没有生效的审批代理，没转走才通知本人
        if (resubmit && WorkflowIds.UserOf(data.AssigneeId) is { } starter)
        {
            await notifier.DeliverAsync(context, [starter], locale => (texts.Render(locale, WorkflowMessages.NotifyResubmitTitle, ("title", title)), texts.Render(locale, WorkflowMessages.NotifyResubmitContent, ("instance", instanceTitle))), WorkflowNotifier.TodoLink, taskId).ConfigureAwait(false);
        }
        else if (WorkflowIds.UserOf(data.AssigneeId) is { } assignee && !await delegations.DelegateAsync(snapshot, assignee, context).ConfigureAwait(false))
        {
            await notifier.DeliverAsync(context, [assignee], locale => (texts.Render(locale, WorkflowMessages.NotifyTodoTitle, ("title", title)), texts.Render(locale, WorkflowMessages.NotifyTodoContent, ("instance", instanceTitle))), WorkflowNotifier.TodoLink, taskId).ConfigureAwait(false);
        }

        // 节点上配了抄送人的，再发抄送
        var cc = (data.CcUserIds ?? []).Select(WorkflowIds.UserOf).OfType<Guid>().Distinct().ToList();
        if (cc.Count == 0)
        {
            return Result.Success();
        }

        // 同一节点每个受理人的任务都带着同一串抄送人，已抄送过的不再记、也不再通知
        var side = SideRows.SideOf(context);
        var copied = await records.CopiedAsync(side, instanceId, data.NodeId, context.CancellationToken).ConfigureAwait(false);
        var recipients = cc.Where(u => !copied.Contains(u)).ToList();
        if (recipients.Count == 0)
        {
            return Result.Success();
        }

        await records.AppendAsync(side, snapshot, recipients, WorkflowTaskRecordAction.CarbonCopied, null, null, null, context.CancellationToken).ConfigureAwait(false);
        await notifier.DeliverAsync(context, recipients, locale => (texts.Render(locale, WorkflowMessages.NotifyCcTitle, ("title", title)), texts.Render(locale, WorkflowMessages.NotifyCcContent, ("instance", instanceTitle))), WorkflowNotifier.CcLink, taskId).ConfigureAwait(false);
        return Result.Success();
    }
}

/// <summary>
/// 转办：通知新受理人
/// </summary>
/// <remarks>
/// 订阅 <see cref="WorkflowTopics.TaskTransferred"/>，带上转办意见；按审批代理转来的（这条待办有给新受理人的代理记录）发「代理待办」，写明委托人
/// </remarks>
/// <param name="notifier">去重与投递</param>
/// <param name="texts">文案</param>
/// <param name="records">审批记录</param>
/// <param name="lookup">人名</param>
public sealed class TaskTransferredHandler(WorkflowNotifier notifier, WorkflowTexts texts, WorkflowTaskRecords records, WorkflowLookup lookup) : IMessageHandler
{
    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        // 处理过的消息不再通知一遍
        if (!await notifier.FirstTimeAsync(delivery, context).ConfigureAwait(false))
        {
            return Result.Success();
        }

        var data = WorkflowJson.DeserializeEvent(delivery.Envelope.Data.Span);
        // 新受理人不是本系统的用户，没有人可通知
        if (WorkflowIds.UserOf(data.AssigneeId) is not { } target || data.TaskId is null)
        {
            return Result.Success();
        }

        var taskId = WorkflowIds.ToContract(data.TaskId);
        // 这条待办有给新受理人的代理记录：按「代理待办」通知，写明替谁办，链接直接打开这条待办
        if (await records.DelegatedAsync(SideRows.SideOf(context), taskId, target, context.CancellationToken).ConfigureAwait(false) is { } delegated)
        {
            var names = await lookup.NamesAsync([WorkflowIds.ToEngineUser(delegated.UserId)], context).ConfigureAwait(false);
            var user = names.GetValueOrDefault(WorkflowIds.ToEngineUser(delegated.UserId)) ?? delegated.UserId.ToString();
            await notifier.DeliverAsync(
                context,
                [target],
                locale => (
                    texts.Render(locale, WorkflowMessages.NotifyDelegateTitle, ("title", delegated.Title)),
                    texts.Render(locale, WorkflowMessages.NotifyDelegateContent, ("user", user), ("instance", delegated.InstanceTitle))),
                $"{WorkflowNotifier.TodoLink}&instanceId={delegated.InstanceId}&taskId={taskId}",
                taskId).ConfigureAwait(false);
            return Result.Success();
        }

        // 本人转办或管理员改派：写了转办意见或改派原因就带上
        var reason = data.Reason;
        await notifier.DeliverAsync(
            context,
            [target],
            locale => (
                texts.Render(locale, WorkflowMessages.NotifyTransferTitle),
                string.IsNullOrWhiteSpace(reason)
                    ? texts.Render(locale, WorkflowMessages.NotifyTransferContent)
                    : texts.Render(locale, WorkflowMessages.NotifyTransferContentWithComment, ("comment", reason))),
            WorkflowNotifier.TodoLink,
            taskId).ConfigureAwait(false);
        return Result.Success();
    }
}

/// <summary>
/// 催办：通知受理人
/// </summary>
/// <remarks>
/// 订阅 <see cref="WorkflowTopics.TaskUrged"/>，带上催办的话；链接到「待我审批」里这条待办
/// </remarks>
/// <param name="notifier">去重与投递</param>
/// <param name="texts">文案</param>
public sealed class TaskUrgedHandler(WorkflowNotifier notifier, WorkflowTexts texts) : IMessageHandler
{
    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        // 处理过的消息不再通知一遍
        if (!await notifier.FirstTimeAsync(delivery, context).ConfigureAwait(false))
        {
            return Result.Success();
        }

        var data = WorkflowJson.DeserializeEvent(delivery.Envelope.Data.Span);
        // 受理人不是本系统的用户，没有人可通知
        if (WorkflowIds.UserOf(data.AssigneeId) is not { } assignee || data.TaskId is null)
        {
            return Result.Success();
        }

        var instanceTitle = data.Title ?? data.DefinitionName;
        var title = WorkflowPayload.Text(data.Payload, UserTaskPayloadKeys.Title) ?? instanceTitle;
        var reason = data.Reason;
        // 写了催办的话就带上，链接直接打开这条待办
        await notifier.DeliverAsync(
            context,
            [assignee],
            locale => (
                texts.Render(locale, WorkflowMessages.NotifyUrgeTitle, ("title", title)),
                string.IsNullOrWhiteSpace(reason)
                    ? texts.Render(locale, WorkflowMessages.NotifyUrgeContent, ("instance", instanceTitle))
                    : texts.Render(locale, WorkflowMessages.NotifyUrgeContentWithComment, ("instance", instanceTitle), ("comment", reason))),
            $"{WorkflowNotifier.TodoLink}&instanceId={WorkflowIds.ToContract(data.InstanceId)}&taskId={WorkflowIds.ToContract(data.TaskId)}",
            WorkflowIds.ToContract(data.TaskId)).ConfigureAwait(false);
        return Result.Success();
    }
}

/// <summary>
/// 实例故障：通知发起人
/// </summary>
/// <remarks>
/// 订阅 <see cref="WorkflowTopics.InstanceFaulted"/>。只通知发起人，链接到「我发起的」
/// 故障原因是消息键与参数（框架 ADR-0105），在收件人的区域里装上消息作用域再本地化，与通知的其余文案同一种语言；升级前写入的故障没有键，照旧是原文
/// </remarks>
/// <param name="notifier">去重与投递</param>
/// <param name="texts">文案</param>
/// <param name="resolver">消息解析（故障原因按区域本地化）</param>
public sealed class InstanceFaultedHandler(WorkflowNotifier notifier, WorkflowTexts texts, IMessageResolver resolver) : IMessageHandler
{
    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        // 处理过的消息不再通知一遍
        if (!await notifier.FirstTimeAsync(delivery, context).ConfigureAwait(false))
        {
            return Result.Success();
        }

        var data = WorkflowJson.DeserializeEvent(delivery.Envelope.Data.Span);
        // 没有发起人，或发起人不是本系统的用户，没有人可通知
        if (WorkflowIds.UserOf(data.StarterId) is not { } starter)
        {
            return Result.Success();
        }

        var instance = data.Title ?? data.DefinitionName;
        await notifier.DeliverAsync(
            context,
            [starter],
            locale =>
            {
                // 故障原因取的是当前消息作用域的文案，先换成收件人的区域
                using var scope = MessageScope.Use(resolver, locale);
                return (
                    texts.Render(locale, WorkflowMessages.NotifyFaultTitle, ("instance", instance)),
                    texts.Render(locale, WorkflowMessages.NotifyFaultContent, ("instance", instance), ("reason", data.Fault?.Localize() ?? string.Empty)));
            },
            WorkflowNotifier.StartedLink,
            WorkflowIds.ToContract(data.InstanceId)).ConfigureAwait(false);
        return Result.Success();
    }
}
