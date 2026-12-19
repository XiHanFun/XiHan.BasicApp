// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.Middleware;

/// <summary>
/// 把当前调用放进异步本地值的中间件
/// </summary>
/// <remarks>
/// Transaction 阶段中间件：调用链深处拿不到调用上下文、又不在调用的服务作用域里的代码（如 <c>HttpClient</c> 的消息处理器）经 <see cref="AmbientInvocation.Current"/> 取
/// 框架的 <c>IInvocationAccessor</c> 按服务作用域存，处理器在自己的作用域里取不到，所以另经异步本地值传递
/// </remarks>
public sealed class AmbientInvocationMiddleware : IPipelineMiddleware
{
    /// <inheritdoc />
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        using (AmbientInvocation.Enter(context))
        {
            await nextStep(context).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// 当前调用的异步本地值
/// </summary>
/// <remarks>
/// 由 <see cref="AmbientInvocationMiddleware"/> 在调用期间设置；不在调用里为空
/// </remarks>
public static class AmbientInvocation
{
    private static readonly AsyncLocal<InvocationContext?> _current = new();

    /// <summary>
    /// 当前调用
    /// </summary>
    public static InvocationContext? Current => _current.Value;

    /// <summary>
    /// 设置当前调用，返回的作用域释放时恢复之前的值
    /// </summary>
    /// <param name="context">当前调用</param>
    /// <returns>作用域，释放时恢复之前的值</returns>
    public static IDisposable Enter(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var previous = _current.Value;
        _current.Value = context;
        return new Scope(previous);
    }

    /// <summary>
    /// 一段设置了当前调用的范围
    /// </summary>
    /// <param name="previous">进入之前的调用，没有为空</param>
    private sealed class Scope(InvocationContext? previous) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => _current.Value = previous;
    }
}
