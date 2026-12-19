// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Domain.Events;

namespace XiHan.BasicApp.Contracts.Organization;

/// <summary>
/// 部门的名称或负责人变了
/// </summary>
/// <remarks>
/// 领域事件，主题 <see cref="Topics.OrganizationDepartmentChanged"/>，信封带发生时的租户；只改别的资料不发
/// 不带改后的值：消息到达顺序不保证与发生顺序一致，订阅方以部门为线索、按处理时的部门资料来
/// </remarks>
/// <param name="DepartmentId">部门</param>
/// <param name="OccurredAt">发生时间（UTC）</param>
public sealed record DepartmentChanged(Guid DepartmentId, DateTimeOffset OccurredAt) : IDomainEvent;
