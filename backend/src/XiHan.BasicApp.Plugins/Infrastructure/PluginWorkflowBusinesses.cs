// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Plugins.Domain.Packages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Plugins.Infrastructure;

/// <summary>
/// 插件贡献的审批业务
/// </summary>
/// <remarks>
/// 本节点加载着的插件旁挂清单里的 <c>workflow.business</c>，每个业务一个代理处理器：描述取扩展项（变量为空，单据组件是插件的脚本模块），
/// 各回调以调用方的凭据嵌套调用插件的回调操作（<see cref="PluginInvocations"/>）。贡献者是插件主体，只有它能为这个业务发起与撤回审批
/// </remarks>
/// <param name="catalog">运行期目录</param>
/// <param name="invocations">嵌套调用</param>
public sealed class PluginWorkflowBusinesses(PluginRuntimeCatalog catalog, PluginInvocations invocations) : IRuntimeWorkflowBusinesses
{
    /// <inheritdoc />
    public IReadOnlyList<IWorkflowBusinessHandler> Businesses
        => [.. catalog.Loaded.SelectMany(p => p.Businesses.Select(b => new Proxy(b, invocations)))];

    /// <inheritdoc />
    public string? OwnerOf(string code)
        => catalog.Loaded.FirstOrDefault(p => p.Businesses.Any(b => string.Equals(b.Extension.Code, code, StringComparison.Ordinal)))?.ManifestId;

    /// <summary>
    /// 一个业务的代理处理器
    /// </summary>
    /// <param name="business">业务</param>
    /// <param name="invocations">嵌套调用</param>
    private sealed class Proxy(LoadedPluginBusiness business, PluginInvocations invocations) : IWorkflowBusinessHandler
    {
        /// <inheritdoc />
        public WorkflowBusinessDescriptor Descriptor { get; } = new(business.Extension.Code, business.Extension.NameKey, business.FormComponent, [], business.Extension.Outcomes, business.DefaultDefinition);

        /// <summary>
        /// 回调插件的操作
        /// </summary>
        private PluginBusinessOperations Operations => business.Extension.Operations;

        /// <inheritdoc />
        public ValueTask<Result> OnTaskCompletingAsync(WorkflowBusinessTask task, InvocationContext context)
        {
            ArgumentNullException.ThrowIfNull(task);
            return CallAsync(Operations.Completing, () => new JsonObject
            {
                ["businessId"] = task.BusinessId,
                ["instanceId"] = task.InstanceId,
                ["taskId"] = task.TaskId,
                ["nodeId"] = task.NodeId,
                ["outcome"] = task.Outcome,
                ["actorId"] = task.ActorId,
            }, context);
        }

        /// <inheritdoc />
        public ValueTask<Result> OnChangingAsync(WorkflowBusinessChange change, InvocationContext context)
        {
            ArgumentNullException.ThrowIfNull(change);
            return CallAsync(Operations.Changing, () => new JsonObject
            {
                ["businessId"] = change.BusinessId,
                ["instanceId"] = change.InstanceId,
                ["kind"] = JsonNamingPolicy.CamelCase.ConvertName(change.Kind.ToString()),
            }, context);
        }

        /// <inheritdoc />
        public ValueTask<Result> OnOutcomeAsync(WorkflowBusinessOutcome outcome, InvocationContext context)
        {
            ArgumentNullException.ThrowIfNull(outcome);
            return CallAsync(Operations.Outcome, () => new JsonObject
            {
                ["businessId"] = outcome.BusinessId,
                ["instanceId"] = outcome.InstanceId,
                ["outcome"] = outcome.Outcome,
            }, context);
        }

        /// <inheritdoc />
        public ValueTask<Result> OnAbortedAsync(WorkflowBusinessAborted aborted, InvocationContext context)
        {
            ArgumentNullException.ThrowIfNull(aborted);
            return CallAsync(Operations.Aborted, () => new JsonObject
            {
                ["businessId"] = aborted.BusinessId,
                ["instanceId"] = aborted.InstanceId,
                ["status"] = JsonNamingPolicy.CamelCase.ConvertName(aborted.Status.ToString()),
                ["reason"] = aborted.Reason,
            }, context);
        }

        /// <inheritdoc />
        public async ValueTask<Result<string>> GetFormDataAsync(string businessId, InvocationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            var response = await invocations.InvokeAsync(Operations.Data, new JsonObject { ["businessId"] = businessId }, context).ConfigureAwait(false);
            if (!response.TryGetValue(out var payload))
            {
                return response.Error!;
            }

            // 单据组件拿到的是对象；插件交回的载荷宿主已核对过是合法的 JSON 文本，只差形状
            var text = Encoding.UTF8.GetString(payload.Span);
            try
            {
                return JsonNode.Parse(text) is JsonObject
                    ? text
                    : Unreadable(businessId);
            }
            catch (JsonException)
            {
                return Unreadable(businessId);
            }
        }

        /// <summary>
        /// 调一个可选的回调操作，没写即通过
        /// </summary>
        /// <param name="operation">回调操作的 ID，插件没写为空</param>
        /// <param name="request">造请求的委托，有操作可调时才执行</param>
        /// <param name="context">调用上下文</param>
        /// <returns>插件的操作失败就返回那个失败</returns>
        private async ValueTask<Result> CallAsync(string? operation, Func<JsonObject> request, InvocationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            // 插件没写这个回调就是不关心这一步，直接放行
            if (operation is null)
            {
                return Result.Success();
            }

            var response = await invocations.InvokeAsync(operation, request(), context).ConfigureAwait(false);
            return response.IsSuccess ? Result.Success() : response.Error!;
        }

        /// <summary>
        /// 单据数据不是 JSON 对象的错误
        /// </summary>
        /// <param name="businessId">单据 ID</param>
        /// <returns><c>PLUGINS_UNAVAILABLE_106</c>，参数里是业务码与单据 ID</returns>
        private Error Unreadable(string businessId)
            => Error.Unavailable(PluginsErrors.ApprovalDataUnreadable, PluginsMessages.ApprovalDataUnreadable, MessageArguments.Of(("code", business.Extension.Code), ("id", businessId)));
    }
}
