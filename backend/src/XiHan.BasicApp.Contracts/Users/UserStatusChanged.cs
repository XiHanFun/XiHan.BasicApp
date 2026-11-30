// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Domain.Events;

namespace XiHan.BasicApp.Contracts.Users;

/// <summary>
/// 用户的账号状态变了
/// </summary>
/// <remarks>
/// 领域事件，主题 <see cref="Topics.IdentityUserStatusChanged"/>，信封带发生时的租户（平台代租户改时不带），用户的注册地看 <paramref name="HomeTenantId"/>
/// 停用、启用、锁定、解锁与本人注销都算；状态没变（如已停用的再停用）不发
/// </remarks>
/// <param name="UserId">用户</param>
/// <param name="HomeTenantId">注册地租户（平台账号为 <c>platform</c>）</param>
/// <param name="Status">新状态：<c>Active</c>、<c>Disabled</c> 或 <c>Locked</c></param>
/// <param name="OccurredAt">发生时间（UTC）</param>
public sealed record UserStatusChanged(Guid UserId, string HomeTenantId, string Status, DateTimeOffset OccurredAt) : IDomainEvent;
