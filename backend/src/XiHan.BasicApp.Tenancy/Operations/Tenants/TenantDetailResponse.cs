// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Tenancy.Operations.Tenants;

/// <summary>
/// <c>tenants.get</c> 的响应：租户、管理员登录名与用户数
/// </summary>
/// <param name="Tenant">租户</param>
/// <param name="AdminUserName">租户管理员登录名；未初始化为空</param>
/// <param name="UserCount">注册地是该租户的用户数</param>
/// <param name="Quota">有效配额与用量（席位、存储）</param>
/// <param name="ExpiryReminder">当前到期时间的到期提醒；没有到期时间为空</param>
public sealed record TenantDetailResponse(TenantResponse Tenant, string? AdminUserName, long UserCount, TenantQuotaResponse Quota, TenantExpiryReminderResponse? ExpiryReminder);

/// <summary>
/// 租户当前到期时间的到期提醒
/// </summary>
/// <param name="IsEnabled">到期提醒是否开着（参数 <c>tenancy.expiry-reminder</c>）</param>
/// <param name="Days">参数里的提醒点，从大到小</param>
/// <param name="Sent">已经发过的提醒点，从早到晚</param>
/// <param name="NextDays">下一个提醒点；租户不是生效状态、已过到期时间或没有更晚的点为空</param>
/// <param name="NextAt">下一个提醒点到来的时刻（之后的那次整点作业发出）</param>
public sealed record TenantExpiryReminderResponse(bool IsEnabled, IReadOnlyList<int> Days, IReadOnlyList<TenantExpiryReminderItem> Sent, int? NextDays, DateTimeOffset? NextAt);

/// <summary>
/// 发过的一次到期提醒
/// </summary>
/// <param name="Days">提醒点：到期前多少天</param>
/// <param name="SentAt">发出时间</param>
/// <param name="RecipientCount">租户那侧送达的人数</param>
/// <param name="PlatformRecipientCount">平台运营送达的人数</param>
/// <param name="ErrorCode">租户那侧没送达的错误码；已送达为空</param>
/// <param name="ErrorMessage">租户那侧没送达的原因</param>
public sealed record TenantExpiryReminderItem(int Days, DateTimeOffset SentAt, int RecipientCount, int PlatformRecipientCount, string? ErrorCode, string? ErrorMessage);
