// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Security;

/// <summary>
/// 操作声明的二次验证有效期
/// </summary>
/// <remarks>
/// 写在 <c>[Operation(StepUpMaxAge = …)]</c> 上：最近一次认证距今超过它即 <c>SECURITY_DENIED_007</c>，客户端经 <c>auth.step-up</c> 再验证一次后重试；模仿会话一律不满足（<c>SECURITY_DENIED_008</c>）
/// 运营可以在二次验证规则里给操作再缩短，不能放宽
/// </remarks>
public static class StepUpMaxAges
{
    /// <summary>
    /// 敏感操作（秒）
    /// </summary>
    /// <remarks>
    /// 改密钥、重置他人凭据、发起模仿、删除租户这类做错了难以挽回、被盗用的会话也不该做成的操作
    /// </remarks>
    public const int Sensitive = 300;
}
