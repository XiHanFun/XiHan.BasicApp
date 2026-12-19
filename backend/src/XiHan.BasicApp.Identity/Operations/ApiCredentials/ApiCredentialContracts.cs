// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.ApiCredentials;

/// <summary>
/// 凭证管理列表的一行
/// </summary>
/// <param name="Id">凭证 ID</param>
/// <param name="Name">名称</param>
/// <param name="AppKey">AppKey</param>
/// <param name="UserId">归属人</param>
/// <param name="UserName">归属人的登录名</param>
/// <param name="DisplayName">归属人的显示名</param>
/// <param name="HomeTenantId">归属人的注册地（凭证调用落在这一侧）</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="LastUsedAt">最近一次验签通过的时间</param>
/// <param name="CreatedAt">创建时间</param>
/// <param name="RateLimitMode">额度的取法</param>
/// <param name="RateLimitPermits">单独设的周期内次数；取缺省或不限时为空</param>
/// <param name="RateLimitPeriodSeconds">单独设的周期（秒）；取缺省或不限时为空</param>
public sealed record ApiCredentialAdminResponse(
    Guid Id,
    string Name,
    string AppKey,
    Guid UserId,
    string UserName,
    string DisplayName,
    string HomeTenantId,
    bool IsEnabled,
    DateTimeOffset? LastUsedAt,
    DateTimeOffset CreatedAt,
    ApiCredentialRateLimitMode RateLimitMode,
    int? RateLimitPermits,
    int? RateLimitPeriodSeconds)
{
    /// <summary>
    /// 从凭证与归属人投影
    /// </summary>
    /// <param name="credential">凭证</param>
    /// <param name="owner">归属人；查不到为 <see langword="null"/>，登录名、显示名与注册地留空</param>
    /// <returns>列表的一行，不带密钥</returns>
    public static ApiCredentialAdminResponse From(SysUserApiCredential credential, SysUser? owner)
    {
        ArgumentNullException.ThrowIfNull(credential);
        // 没单独设即取缺省；单独设的分不限与自定义两种，只有自定义才带出次数与周期
        var limit = credential.RateLimitOverride();
        var mode = limit is null ? ApiCredentialRateLimitMode.Default : limit.IsUnlimited ? ApiCredentialRateLimitMode.Unlimited : ApiCredentialRateLimitMode.Custom;
        return new(
            credential.Id,
            credential.Name,
            credential.AppKey,
            credential.UserId,
            owner?.UserName ?? string.Empty,
            owner?.DisplayName ?? string.Empty,
            owner?.HomeTenantId ?? string.Empty,
            credential.IsEnabled,
            credential.LastUsedAt,
            credential.CreatedAt,
            mode,
            mode == ApiCredentialRateLimitMode.Custom ? limit!.Permits : null,
            mode == ApiCredentialRateLimitMode.Custom ? limit!.PeriodSeconds : null);
    }
}

/// <summary>
/// <c>api-credentials.set-rate-limit</c> 的请求：给一批凭证设额度
/// </summary>
/// <param name="Ids">凭证 ID，1 到 100 个</param>
/// <param name="Mode">取缺省、单独设或不限</param>
/// <param name="Permits">单独设时周期内的次数</param>
/// <param name="PeriodSeconds">单独设时的周期（秒）</param>
public sealed record SetApiCredentialRateLimitRequest(
    [Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids,
    ApiCredentialRateLimitMode Mode,
    [Range(1, ApiCredentialRateLimit.MaxPermits)] int? Permits = null,
    [Range(1, ApiCredentialRateLimit.MaxPeriodSeconds)] int? PeriodSeconds = null) : IValidatableObject
{
    /// <summary>
    /// 要写进凭证的额度
    /// </summary>
    /// <remarks>
    /// 取缺省时为 <see langword="null"/>
    /// </remarks>
    /// <returns>不限的额度或单独设的额度</returns>
    public ApiCredentialRateLimit? ToRateLimit() => Mode switch
    {
        ApiCredentialRateLimitMode.Custom => new ApiCredentialRateLimit(Permits!.Value, PeriodSeconds!.Value),
        ApiCredentialRateLimitMode.Unlimited => ApiCredentialRateLimit.Unlimited,
        _ => null,
    };

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // 单独设时次数与周期都要给，别的取法不收这两项，免得以为设上了
        if (Mode == ApiCredentialRateLimitMode.Custom && (Permits is null || PeriodSeconds is null))
        {
            yield return new ValidationResult(IdentityMessages.ApiCredentialRateLimitIncomplete.L(), [nameof(Permits), nameof(PeriodSeconds)]);
        }
        else if (Mode != ApiCredentialRateLimitMode.Custom && (Permits is not null || PeriodSeconds is not null))
        {
            yield return new ValidationResult(IdentityMessages.ApiCredentialRateLimitUnexpected.L(), [nameof(Permits), nameof(PeriodSeconds)]);
        }
    }
}

/// <summary>
/// <c>api-credentials.set-status</c> 的请求：启用或停用一批凭证
/// </summary>
/// <param name="Ids">凭证 ID，1 到 100 个</param>
/// <param name="IsEnabled">启用或停用</param>
public sealed record SetApiCredentialStatusRequest(
    [Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids,
    bool IsEnabled);

/// <summary>
/// 凭证额度的取法
/// </summary>
public enum ApiCredentialRateLimitMode
{
    /// <summary>
    /// 取系统参数的缺省额度
    /// </summary>
    Default = 0,

    /// <summary>
    /// 单独设的额度
    /// </summary>
    Custom = 1,

    /// <summary>
    /// 不限
    /// </summary>
    Unlimited = 2,
}
