// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using XiHan.BasicApp.Runtime.Demo;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.Middleware;

/// <summary>
/// 只读演示环境拒绝外部进来的写入操作
/// </summary>
/// <remarks>
/// Authorize 阶段开头：<see cref="DemoModeOptions.ReadOnly"/> 打开时，来源是 HTTP、gRPC 或 MCP 的非只读操作一律 403（<see cref="RuntimeErrors.DemoReadOnly"/>），
/// 排在授权之前，访客不会先被要求二次验证再被拒；<see cref="SessionOperations"/> 里的会话操作照常
/// 没有来源的内部调用（种子、缓存回源）与作业、消息派发、工作流发起的调用不受影响；上传等普通端点由宿主的端点过滤器同样拒绝
/// </remarks>
/// <param name="options">演示环境配置</param>
public sealed class DemoReadOnlyMiddleware(DemoModeOptions options) : IPipelineMiddleware
{
    /// <summary>
    /// 只读演示环境里照常放行的写入操作
    /// </summary>
    /// <remarks>
    /// 只改访客自己的会话：登录、刷新、退出、验证码、双因素与通行密钥登录、二次验证、锁屏、切换租户、激活会话角色与模仿登录
    /// </remarks>
    public static FrozenSet<string> SessionOperations { get; } = FrozenSet.Create(StringComparer.Ordinal,
    [
        "auth.login",
        "auth.refresh",
        "auth.logout",
        "auth.captcha",
        "auth.verify-two-factor",
        "auth.begin-passkey-login",
        "auth.login-by-passkey",
        "auth.step-up",
        "auth.lock",
        "auth.unlock",
        "auth.switch-tenant",
        "auth.activate-roles",
        "impersonation.start",
        "impersonation.stop",
    ]);

    /// <inheritdoc />
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        // 拒绝即定下结果、不再往下走，操作不会执行
        if (options.ReadOnly && IsRejected(context))
        {
            context.SetOutcome(Error.Denied(RuntimeErrors.DemoReadOnly, RuntimeMessages.DemoReadOnly));
            return;
        }

        await nextStep(context).ConfigureAwait(false);
    }

    /// <summary>
    /// 是不是只读演示环境要拒绝的写入
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>要拒绝为真</returns>
    private static bool IsRejected(InvocationContext context)
        => context.FindOperation().TryGetValue(out var operation)
            // 只读操作与只改访客自己会话的操作放行
            && !operation.Contract.IsReadOnly
            && !SessionOperations.Contains(operation.Id)
            // 只拦从外部协议进来的：没有来源的内部调用、作业与消息派发照常
            && context.FindOrigin().TryGetValue(out var origin)
            && origin.Protocol is InvocationProtocols.Http or InvocationProtocols.Grpc or InvocationProtocols.Mcp;
}
