// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;

namespace XiHan.BasicApp.Access.Operations.StepUpRules;

/// <summary>
/// <c>step-up-rules.operations</c> 的请求（无参数）
/// </summary>
public sealed record StepUpOperationsRequest;

/// <summary>
/// 一个能配置二次验证的操作
/// </summary>
/// <param name="Id">操作 ID</param>
/// <param name="Title">操作的显示名；没有文案时为空</param>
/// <param name="Permission">操作要求的权限码；只要求登录的为空</param>
/// <param name="DeclaredMaxAge">代码声明的二次验证有效期（秒）；没有声明为空</param>
public sealed record StepUpOperationResponse(string Id, string? Title, string? Permission, int? DeclaredMaxAge);

/// <summary>
/// <c>step-up-rules.operations</c> 的响应
/// </summary>
/// <remarks>
/// 要求登录的操作（<c>auth</c> 资源除外），按操作 ID 排序
/// </remarks>
/// <param name="Items">操作</param>
public sealed record StepUpOperationsResponse(IReadOnlyList<StepUpOperationResponse> Items);

/// <summary>
/// <c>step-up-rules.create</c> 的请求
/// </summary>
/// <param name="OperationId">操作 ID（见 <c>step-up-rules.operations</c>），一个操作只有一条</param>
/// <param name="MaxAge">有效期（秒，30 到 86400）：最近一次认证距今超过它即要求再验证；代码声明了有效期的须比它短</param>
/// <param name="Remark">备注</param>
public sealed record CreateStepUpRuleRequest(
    [Required, StringLength(128, MinimumLength = 1)] string OperationId,
    [Range(SysStepUpRule.MinMaxAge, SysStepUpRule.MaxMaxAge)] int MaxAge,
    [StringLength(512)] string? Remark = null)
{
    /// <summary>
    /// 转成规则定义
    /// </summary>
    public StepUpRuleDefinition ToDefinition() => new(OperationId.Trim(), MaxAge, Remark);
}

/// <summary>
/// <c>step-up-rules.update</c> 的请求
/// </summary>
/// <remarks>
/// 改有效期与备注，操作不能换。标识由路由值 <c>{id}</c> 绑定
/// </remarks>
/// <param name="Id">规则 ID</param>
/// <param name="MaxAge">有效期（秒，30 到 86400）</param>
/// <param name="Remark">备注</param>
public sealed record UpdateStepUpRuleRequest(
    Guid Id,
    [Range(SysStepUpRule.MinMaxAge, SysStepUpRule.MaxMaxAge)] int MaxAge,
    [StringLength(512)] string? Remark = null);

/// <summary>
/// <c>step-up-rules.delete</c> 的请求
/// </summary>
/// <param name="Ids">规则 ID，1 到 100 个</param>
public sealed record StepUpRuleIdsRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);

/// <summary>
/// 一条二次验证规则
/// </summary>
/// <param name="Id">规则 ID</param>
/// <param name="OperationId">操作 ID</param>
/// <param name="OperationTitle">操作的显示名；操作已不在登记表里或没有文案时为空</param>
/// <param name="MaxAge">配置的有效期（秒）</param>
/// <param name="DeclaredMaxAge">代码声明的有效期（秒）；没有声明为空</param>
/// <param name="Remark">备注</param>
/// <param name="CreatedAt">创建时间（UTC）</param>
public sealed record StepUpRuleResponse(
    Guid Id,
    string OperationId,
    string? OperationTitle,
    int MaxAge,
    int? DeclaredMaxAge,
    string? Remark,
    DateTimeOffset CreatedAt);
