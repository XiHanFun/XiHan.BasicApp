// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.Permissions;

/// <summary>
/// <c>permissions.list</c> 的响应：调用方作用侧可授予的权限目录
/// </summary>
/// <param name="Items">权限，按权限码排序</param>
public sealed record PermissionCatalogResponse(IReadOnlyList<PermissionResponse> Items);

/// <summary>
/// 一条权限描述
/// </summary>
/// <param name="Code">权限码 <c>&lt;包&gt;.&lt;资源&gt;.&lt;动作&gt;</c></param>
/// <param name="DisplayName">显示名</param>
/// <param name="Description">说明</param>
/// <param name="Package">包</param>
/// <param name="Resource">资源</param>
/// <param name="ResourceName">资源显示名，与接口文档的资源标签同名</param>
/// <param name="Action">动作</param>
/// <param name="Scope">作用侧</param>
/// <param name="Audited">是否审计</param>
/// <param name="External">是否对外开放（外部账号只能持有对外开放的码）</param>
public sealed record PermissionResponse(string Code, string DisplayName, string? Description, string Package, string Resource, string ResourceName, string Action, PermissionScope Scope, bool Audited, bool External = false)
{
    /// <summary>
    /// 由描述投影，显示名、说明与资源显示名取调用方区域的文案
    /// </summary>
    /// <param name="descriptor">权限描述</param>
    /// <param name="context">调用上下文（文案取调用方的区域）</param>
    /// <returns>权限目录里的一项</returns>
    public static PermissionResponse From(PermissionDescriptor descriptor, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return new PermissionResponse(descriptor.Code, PermissionTexts.NameOf(descriptor, context), PermissionTexts.DescriptionOf(descriptor, context), descriptor.Package, descriptor.Resource, PermissionTexts.ResourceNameOf(descriptor, context), descriptor.Action, descriptor.Scope, descriptor.Audited, descriptor.External);
    }
}
