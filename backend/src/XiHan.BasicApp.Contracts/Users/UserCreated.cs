// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Domain.Events;

namespace XiHan.BasicApp.Contracts.Users;

/// <summary>
/// 建了一个用户
/// </summary>
/// <remarks>
/// 领域事件，主题 <see cref="Topics.IdentityUserCreated"/>，信封带发生时的租户：平台代租户建（含开通租户时初始化的管理员）时是平台一侧、不带租户，用户的注册地看 <paramref name="HomeTenantId"/>
/// 管理员新建、导入、自助注册与开通租户时初始化的管理员都算，种子建的不算
/// </remarks>
/// <param name="UserId">用户</param>
/// <param name="HomeTenantId">注册地租户（平台账号为 <c>platform</c>）</param>
/// <param name="UserName">登录名</param>
/// <param name="DisplayName">显示名</param>
/// <param name="OccurredAt">发生时间（UTC）</param>
public sealed record UserCreated(Guid UserId, string HomeTenantId, string UserName, string DisplayName, DateTimeOffset OccurredAt) : IDomainEvent;
