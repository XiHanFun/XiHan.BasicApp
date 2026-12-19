// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Workflow;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Plugins.Operations.PluginApprovals;

/// <summary>
/// 插件发起一张单据的审批
/// </summary>
/// <remarks>
/// <c>POST /api/plugin-approvals:start</c>，插件回调：插件处理提交时以自己的身份调它，替提交单据的用户发起。业务必须是调用方插件贡献的（别的主体拿到权限码也调不了）；
/// 发起在这次回调的事务里，同一单据已有进行中的实例、发起即故障时失败，插件据此不改单据。工作流模块关着时不可用
/// </remarks>
/// <param name="businesses">运行期贡献的审批业务</param>
/// <param name="workflows">审批业务服务（工作流模块装了才有）</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = PluginsPermissions.PluginApprovalsStart)]
public sealed class StartPluginApproval(IEnumerable<IRuntimeWorkflowBusinesses> businesses, IEnumerable<IWorkflowBusinessService> workflows) : IOperation<StartPluginApprovalRequest, StartPluginApprovalResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "plugin-approvals.start";

    /// <inheritdoc />
    public async ValueTask<Result<StartPluginApprovalResponse>> HandleAsync(StartPluginApprovalRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先确认调用方就是贡献这个业务的插件，且工作流模块开着
        var service = PluginApprovals.Check(request.BusinessCode, businesses, workflows, context);
        if (!service.TryGetValue(out var workflow))
        {
            return service.Error!;
        }

        // 发起人是请求里给的用户，不是插件主体
        var started = await workflow.StartAsync(new WorkflowBusinessStartRequest(request.BusinessCode, request.BusinessId, request.Title, request.Variables, request.StarterId), context).ConfigureAwait(false);
        return started.TryGetValue(out var result)
            ? new StartPluginApprovalResponse(result.InstanceId, result.Status, result.Outcome)
            : started.Error!;
    }
}

/// <summary>
/// 插件撤回一张单据进行中的审批
/// </summary>
/// <remarks>
/// <c>POST /api/plugin-approvals:withdraw</c>，插件回调：业务必须是调用方插件贡献的；撤回不回调插件的中止回写（是插件自己撤的）
/// </remarks>
/// <param name="businesses">运行期贡献的审批业务</param>
/// <param name="workflows">审批业务服务（工作流模块装了才有）</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = PluginsPermissions.PluginApprovalsWithdraw)]
public sealed class WithdrawPluginApproval(IEnumerable<IRuntimeWorkflowBusinesses> businesses, IEnumerable<IWorkflowBusinessService> workflows) : IOperation<WithdrawPluginApprovalRequest, WithdrawPluginApprovalResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "plugin-approvals.withdraw";

    /// <inheritdoc />
    public async ValueTask<Result<WithdrawPluginApprovalResponse>> HandleAsync(WithdrawPluginApprovalRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 与发起同样的前置判定，插件只能撤回自己业务的审批
        var service = PluginApprovals.Check(request.BusinessCode, businesses, workflows, context);
        if (!service.TryGetValue(out var workflow))
        {
            return service.Error!;
        }

        // 没有进行中的审批不算失败，应答里说明没有撤回
        var withdrawn = await workflow.WithdrawAsync(request.BusinessCode, request.BusinessId, request.Reason, context).ConfigureAwait(false);
        return withdrawn.TryGetValue(out var done)
            ? new WithdrawPluginApprovalResponse(done)
            : withdrawn.Error!;
    }
}

/// <summary>
/// 插件审批回调的前置判定
/// </summary>
internal static class PluginApprovals
{
    /// <summary>
    /// 调用方是贡献这个业务的插件，且宿主开了审批
    /// </summary>
    /// <remarks>
    /// 先判贡献者：别的插件或用户拿到了回调权限码，也不能替别人的业务发起；贡献者是插件主体（认证方案 <c>Plugin</c>）的清单 ID
    /// </remarks>
    /// <param name="code">业务码</param>
    /// <param name="businesses">运行期贡献的审批业务</param>
    /// <param name="workflows">审批业务服务，工作流模块没装即没有</param>
    /// <param name="context">调用上下文</param>
    /// <returns>审批业务服务；不是贡献者 <c>PLUGINS_DENIED_105</c>，工作流模块没装 <c>PLUGINS_UNAVAILABLE_105</c></returns>
    public static Result<IWorkflowBusinessService> Check(string code, IEnumerable<IRuntimeWorkflowBusinesses> businesses, IEnumerable<IWorkflowBusinessService> workflows, InvocationContext context)
    {
        var principal = context.GetSecurity().Principal;
        var owner = businesses.Select(source => source.OwnerOf(code)).OfType<string>().FirstOrDefault();
        // 没有插件贡献这个业务、调用方没认证、调用方不是贡献它的插件，都拒绝
        if (owner is null || !principal.IsAuthenticated || !string.Equals(principal.Id, owner, StringComparison.Ordinal))
        {
            return Error.Denied(PluginsErrors.ApprovalNotOwned, PluginsMessages.ApprovalNotOwned, MessageArguments.Of(("code", code)));
        }

        return workflows.FirstOrDefault() is { } workflow
            ? Result.Success(workflow)
            : Error.Unavailable(PluginsErrors.ApprovalUnavailable, PluginsMessages.ApprovalUnavailable);
    }
}
