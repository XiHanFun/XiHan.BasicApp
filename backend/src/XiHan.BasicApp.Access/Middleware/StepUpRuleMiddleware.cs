// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Authorization;

namespace XiHan.BasicApp.Access.Middleware;

/// <summary>
/// 运营配置的二次验证（Authorize 阶段）
/// </summary>
/// <remarks>
/// 排在框架授权之后：权限不够的调用者先被拒，不会被引导去重新验证
/// 代码声明的有效期由框架判定，这里只补规则（<see cref="StepUpRules"/>）比它更严的那部分：没有声明、或规则更短时，按规则的有效期用 <see cref="StepUpAuthentication.Evaluate"/> 判定，失败与框架同码（<c>SECURITY_DENIED_007</c> / <c>008</c>），HTTP 照常给 401 与质询
/// 不能配置规则的操作（匿名、<c>auth</c> 资源）不查缓存
/// </remarks>
/// <param name="rules">规则缓存</param>
/// <param name="clock">时间源</param>
public sealed class StepUpRuleMiddleware(StepUpRules rules, TimeProvider clock) : IPipelineMiddleware
{
    /// <inheritdoc />
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        // 不是操作，或是不能配置规则的操作：不查规则
        if (!context.FindOperation().TryGetValue(out var operation) || !StepUpRuleService.IsEligible(operation.Contract))
        {
            await nextStep(context).ConfigureAwait(false);
            return;
        }

        var configured = await rules.MaxAgeOfAsync(operation.Id, context.CancellationToken).ConfigureAwait(false);
        // 没配规则，或代码声明的有效期不比规则长（框架已按它判过）：不用再判
        if (configured is not { } maxAge || operation.Contract.StepUpMaxAge is { } declared && declared <= maxAge)
        {
            await nextStep(context).ConfigureAwait(false);
            return;
        }

        // 规则更严：按规则的有效期再看一次上次验证是什么时候
        var verified = StepUpAuthentication.Evaluate(context.GetSecurity().Principal, maxAge, clock.GetUtcNow());
        if (verified.IsFailure)
        {
            context.SetOutcome(verified.Error!);
            return;
        }

        await nextStep(context).ConfigureAwait(false);
    }
}
