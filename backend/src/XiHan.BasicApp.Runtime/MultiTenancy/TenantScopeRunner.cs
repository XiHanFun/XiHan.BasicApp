// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Runtime.Middleware;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.MultiTenancy;

/// <summary>
/// 以指定租户新开作用域并经内核管道执行动作
/// </summary>
/// <remarks>
/// <see cref="ITenantScopeRunner"/> 的实现：新开服务作用域，把租户放进 Baggage（框架的 <c>BaggageTenantResolver</c> 读它，中间件对照租户目录校验存在且启用），再经内核管道执行动作
/// 嵌套在另一次调用里也可以（种子就是这样用的）：各自有自己的作用域、上下文与工作单元，关联 ID 沿用外层调用的
/// </remarks>
/// <param name="app">内核应用</param>
/// <param name="scopes">服务作用域工厂</param>
public sealed class TenantScopeRunner(App app, IServiceScopeFactory scopes) : ITenantScopeRunner
{
    /// <inheritdoc />
    public async Task<Result> RunAsync(string tenantId, Func<InvocationContext, ValueTask<Result>> action, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = scopes.CreateAsyncScope();
        // 平台一侧不带租户：没有租户声明也没有 Baggage 即平台
        var baggage = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!TenantIds.IsPlatform(tenantId))
        {
            baggage[BaggageKeys.Tenant] = tenantId;
        }

        if (AmbientInvocation.Current is { } outer && outer.TryGetBaggage(BaggageKeys.Correlation, out var correlation))
        {
            baggage[BaggageKeys.Correlation] = correlation;
        }

        var context = App.CreateContext(scope.ServiceProvider, new InvocationContextOptions { Baggage = baggage }, cancellationToken);
        Exception? thrown = null;
        var outcome = await app.InvokeAsync(context, async ctx =>
        {
            try
            {
                ctx.SetOutcome(await action(ctx).ConfigureAwait(false));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // 照常交给管道回滚、写异常日志并换成通用错误，这里只记住它
                thrown = exception;
                throw;
            }
        }).ConfigureAwait(false);
        // 后台作业靠它写明失败原因；返回的错误不变，接口调用方看不到异常内容
        if (outcome.IsFailure && thrown is not null)
        {
            ThrownErrors.Note(outcome.Error!, thrown);
        }

        return outcome;
    }
}
