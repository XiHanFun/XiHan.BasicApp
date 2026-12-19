// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Webhooks;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Webhooks.Receivers;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;

/// <summary>
/// 入站 Webhook 接收方声明的权限码
/// </summary>
/// <remarks>
/// 单例：构造时收下各包经 <see cref="WebhookReceiverPermissionsServiceCollectionExtensions.AddWebhookReceiverPermissions"/> 投进来的声明并逐个核对，
/// 类型不合文法或重复、权限码不在权限目录里或不属于声明的作用侧即抛出（Feature 把构造登记为启动核对，应用在启动阶段就失败）
/// 只认启动时登记的权限目录：插件运行期贡献的码随加载与卸载变化，不能给接收方
/// </remarks>
public sealed class InboundWebhookGrants
{
    private readonly FrozenDictionary<string, WebhookReceiverPermissions> _declarations;

    /// <summary>
    /// 收下全部声明并核对
    /// </summary>
    /// <param name="declarations">各包的声明</param>
    /// <param name="registered">已登记的权限目录</param>
    /// <exception cref="ArgumentException">类型不合文法，或权限码不在目录里、不属于声明的作用侧</exception>
    /// <exception cref="InvalidOperationException">同一类型声明了两次</exception>
    public InboundWebhookGrants(IEnumerable<WebhookReceiverPermissions> declarations, RegisteredPermissions registered)
    {
        ArgumentNullException.ThrowIfNull(declarations);
        ArgumentNullException.ThrowIfNull(registered);
        var catalog = registered.BuiltIn.ToDictionary(static p => p.Code, StringComparer.Ordinal);
        var byKind = new Dictionary<string, WebhookReceiverPermissions>(StringComparer.Ordinal);
        foreach (var declaration in declarations)
        {
            // 类型要合文法，每种类型只能声明一次
            WebhookKind.Validate(declaration.Kind);
            if (!byKind.TryAdd(declaration.Kind, declaration))
            {
                throw new InvalidOperationException($"The permissions of webhook receiver '{declaration.Kind}' are declared more than once.");
            }

            // 声明的每个权限码都要在目录里，而且在声明的作用侧上能用
            foreach (var code in declaration.Permissions)
            {
                if (!catalog.TryGetValue(code, out var permission))
                {
                    throw new ArgumentException($"Webhook receiver '{declaration.Kind}' declares '{code}', which is not in the permission catalog.", nameof(declarations));
                }

                if (!Covers(permission.Scope, declaration.Scope))
                {
                    throw new ArgumentException($"Webhook receiver '{declaration.Kind}' declares '{code}' on the {declaration.Scope} side, but the permission only applies to the {permission.Scope} side.", nameof(declarations));
                }
            }
        }

        _declarations = byKind.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>
    /// 一次调用里服务主体持有的权限码
    /// </summary>
    /// <remarks>
    /// 只认 <see cref="WebhookIdentity.Scheme"/> 方案下以类型为 ID 的主体；调用的一侧不在声明的作用侧里即没有
    /// </remarks>
    /// <param name="security">调用的安全上下文</param>
    /// <returns>权限码；不是接收方的服务主体或没有声明时为空</returns>
    public IReadOnlyList<string> Of(SecurityContext security)
    {
        ArgumentNullException.ThrowIfNull(security);
        // 不是接收方的服务主体，或这个类型没声明过权限码，一个也不给
        if (!string.Equals(security.Principal.AuthenticationScheme, WebhookIdentity.Scheme, StringComparison.Ordinal)
            || security.Principal.Id is not { } kind
            || !_declarations.TryGetValue(kind, out var declaration))
        {
            return [];
        }

        // 没有租户即平台一侧；声明的作用侧不含调用所在的一侧也不给
        var side = security.Tenant is null ? PermissionScope.Platform : PermissionScope.Tenant;
        return Covers(declaration.Scope, side) ? declaration.Permissions : [];
    }

    /// <summary>
    /// 作用侧 <paramref name="scope"/> 是否盖住 <paramref name="side"/> 的全部
    /// </summary>
    /// <param name="scope">登记或声明的作用侧</param>
    /// <param name="side">要用到的一侧</param>
    /// <returns>盖得住为真</returns>
    private static bool Covers(PermissionScope scope, PermissionScope side) => scope == PermissionScope.Both || scope == side;
}

/// <summary>
/// 入站 Webhook 接收方的授予
/// </summary>
/// <remarks>
/// 接收方以服务主体调用内部操作（框架 <see cref="WebhookIdentity"/>）：声明过的权限码就是它持有的码，授予不落在框架的授予存储里，命中后照常经作用侧、套餐与模仿的过滤器收窄
/// </remarks>
/// <param name="grants">接收方声明的权限码</param>
public sealed class InboundWebhookGrantSource(InboundWebhookGrants grants) : IPermissionGrantSource
{
    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyCollection<string>>> GetGrantsAsync(SecurityContext security, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(security);
        return ValueTask.FromResult<Result<IReadOnlyCollection<string>>>(Result.Success<IReadOnlyCollection<string>>(grants.Of(security)));
    }
}
