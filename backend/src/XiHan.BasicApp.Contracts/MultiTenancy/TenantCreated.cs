// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Domain.Events;

namespace XiHan.BasicApp.Contracts.MultiTenancy;

/// <summary>
/// 开通了一个租户
/// </summary>
/// <remarks>
/// 领域事件，主题 <see cref="Topics.TenancyTenantCreated"/>，在平台一侧发生，信封不带租户
/// </remarks>
/// <param name="TenantId">租户 ID（登录与令牌里的那个）</param>
/// <param name="Name">名称</param>
/// <param name="EditionId">套餐；没有为空</param>
/// <param name="OccurredAt">发生时间（UTC）</param>
public sealed record TenantCreated(string TenantId, string Name, Guid? EditionId, DateTimeOffset OccurredAt) : IDomainEvent;
