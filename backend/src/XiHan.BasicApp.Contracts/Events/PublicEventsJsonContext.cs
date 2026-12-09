// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Organization;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Contracts.Workflow;

namespace XiHan.BasicApp.Contracts.Events;

/// <summary>
/// 公开事件载荷的序列化上下文
/// </summary>
/// <remarks>
/// 发出的包登记领域事件与转发时都用它，事件契约里的 JSON Schema 也由它导出：三处是同一个形状
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(MembershipChanged))]
[JsonSerializable(typeof(UserCreated))]
[JsonSerializable(typeof(UserStatusChanged))]
[JsonSerializable(typeof(TenantCreated))]
[JsonSerializable(typeof(ApprovalCompleted))]
[JsonSerializable(typeof(WorkflowTaskChanged))]
public sealed partial class PublicEventsJsonContext : JsonSerializerContext;
