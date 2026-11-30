// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;

namespace XiHan.BasicApp.Plugins.Infrastructure;

/// <summary>
/// 宿主替调用方调插件的操作
/// </summary>
/// <remarks>
/// 扩展点（工作台小组件、审批业务）在宿主自己的一次调用里要插件的数据或回写：嵌套调用自开作用域（同一作用域再经管道会撞上已经开始的工作单元），
/// 带调用方的凭据与区域，经完整管道（授权、租户、套餐门控与审计照常）。调用方没有凭据（后台推进的流程）时以没有凭据的调用执行，插件拿不到租户
/// </remarks>
/// <param name="scopes">服务作用域工厂</param>
/// <param name="localization">本地化配置</param>
public sealed class PluginInvocations(IServiceScopeFactory scopes, LocalizationOptions localization)
{
    /// <summary>
    /// 调一个操作
    /// </summary>
    /// <param name="operation">操作 ID</param>
    /// <param name="request">请求</param>
    /// <param name="context">调用方的上下文</param>
    /// <returns>成功时的应答载荷（UTF-8 JSON，没有应答体时为空）</returns>
    public async ValueTask<Result<ReadOnlyMemory<byte>>> InvokeAsync(string operation, JsonObject request, InvocationContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        await using var scope = scopes.CreateAsyncScope();
        var nested = App.CreateContext(scope.ServiceProvider, new InvocationContextOptions { Baggage = new Dictionary<string, string>(StringComparer.Ordinal) { [BaggageKeys.Locale] = localization.Resolve(context) } }, context.CancellationToken);
        if (context.FindCredential().TryGetValue(out var credential))
        {
            nested.SetCredential(credential);
        }

        var response = await scope.ServiceProvider.GetRequiredService<IOperationInvoker>().InvokeAsync(nested, new OperationRequest(operation, Encoding.UTF8.GetBytes(request.ToJsonString()))).ConfigureAwait(false);
        if (!response.IsSuccess)
        {
            return response.Outcome.Error!;
        }

        // 作用域随返回释放：载荷复制出来
        ReadOnlyMemory<byte> payload = response.Payload.ToArray();
        return payload;
    }
}
