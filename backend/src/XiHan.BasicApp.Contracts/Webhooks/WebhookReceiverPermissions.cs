// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Contracts.Webhooks;

/// <summary>
/// 入站 Webhook 接收方调用操作时持有的权限码
/// </summary>
/// <remarks>
/// 接收方按类型在框架里登记（<c>AddWebhookReceiver</c>），以类型为 ID 的服务主体调用内部操作；它要用的权限码在这里另行声明，OpenPlatform 把它们授给这个主体，命中后照常经作用侧、套餐等过滤器收窄
/// 作用侧是接收方派发调用的那一侧：<see cref="PermissionScope.Platform"/> 只在平台调用里算数，<see cref="PermissionScope.Tenant"/> 只在带租户的调用里算数，<see cref="PermissionScope.Both"/> 两侧都算
/// 权限码须在权限目录里、属于声明的作用侧，不许 <c>*</c>；同一类型只能声明一次。不合格的在启动时就失败
/// </remarks>
/// <param name="Kind">接收方类型</param>
/// <param name="Scope">作用侧</param>
/// <param name="Permissions">权限码</param>
public sealed record WebhookReceiverPermissions(string Kind, PermissionScope Scope, IReadOnlyList<string> Permissions);

/// <summary>
/// 入站 Webhook 接收方权限码的登记
/// </summary>
public static class WebhookReceiverPermissionsServiceCollectionExtensions
{
    /// <summary>
    /// 声明一个接收方类型调用操作时持有的权限码
    /// </summary>
    /// <remarks>
    /// 与 <c>AddWebhookReceiver</c> 写在一起：<c>services.AddWebhookReceiver&lt;PaymentNotifyReceiver&gt;("payment").AddWebhookReceiverPermissions("payment", PermissionScope.Tenant, PaymentPermissions.Confirm)</c>
    /// 码是否在权限目录里、是否属于这一侧由 OpenPlatform 在启动时核对
    /// </remarks>
    /// <param name="services">服务集合</param>
    /// <param name="kind">接收方类型</param>
    /// <param name="scope">作用侧</param>
    /// <param name="permissions">权限码，至少一个</param>
    /// <returns>服务集合</returns>
    /// <exception cref="ArgumentException">没有权限码、码为空白或是 <c>*</c></exception>
    public static IServiceCollection AddWebhookReceiverPermissions(this IServiceCollection services, string kind, PermissionScope scope, params string[] permissions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentNullException.ThrowIfNull(permissions);
        if (!Enum.IsDefined(scope))
        {
            throw new ArgumentOutOfRangeException(nameof(scope), scope, $"The scope of webhook receiver '{kind}' is not a permission scope.");
        }

        if (permissions.Length == 0)
        {
            throw new ArgumentException($"Webhook receiver '{kind}' must declare at least one permission.", nameof(permissions));
        }

        foreach (var permission in permissions)
        {
            // 通配授予会让接收方的服务身份越过一切权限码，声明只能逐个列出
            if (string.IsNullOrWhiteSpace(permission) || string.Equals(permission, "*", StringComparison.Ordinal))
            {
                throw new ArgumentException($"Webhook receiver '{kind}' declares '{permission}'; list the permission codes one by one.", nameof(permissions));
            }
        }

        services.AddSingleton(new WebhookReceiverPermissions(kind, scope, [.. permissions.Distinct(StringComparer.Ordinal)]));
        return services;
    }
}
