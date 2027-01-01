// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Security;

/// <summary>
/// 在调用上下文里登记本次调用用的开放接口凭证
/// </summary>
/// <remarks>
/// 签名开放接口验签通过后由 OpenPlatform 登记；凭证额度的限流、访问策略按凭证分区的限流与条件里的客户端类型据此取凭证，不必互相引用
/// </remarks>
public static class ApiCredentialInvocationExtensions
{
    private static readonly ContextItemKey<ApiCredentialCall> _credentialKey = new("basicapp.api-credential");

    /// <summary>
    /// 登记本次调用用的凭证
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="call">验签通过的凭证</param>
    public static void SetApiCredential(this InvocationContext context, ApiCredentialCall call)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(call);
        context.Set(_credentialKey, call);
    }

    /// <summary>
    /// 取本次调用用的凭证
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>验签通过的凭证；不是签名开放接口的调用为无值</returns>
    public static Maybe<ApiCredentialCall> FindApiCredential(this InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Find(_credentialKey);
    }
}

/// <summary>
/// 本次调用验签通过的凭证
/// </summary>
/// <param name="CredentialId">凭证 ID</param>
/// <param name="HomeTenantId">归属人的注册地</param>
/// <param name="RateLimit">管理员单独设的额度；为 <see langword="null"/> 时取系统参数的缺省额度</param>
public sealed record ApiCredentialCall(Guid CredentialId, string HomeTenantId, ApiCredentialRateLimit? RateLimit);
