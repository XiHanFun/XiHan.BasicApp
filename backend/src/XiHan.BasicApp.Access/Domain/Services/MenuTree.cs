// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Operations.Auth;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 菜单行 → 树，并按有效权限裁剪
/// </summary>
/// <remarks>
/// 节点要求的权限不在集合里即连同子树去掉；没有要求权限的节点登录即可见；裁剪后没有子节点的目录不下发
/// 隐藏的节点（<see cref="SysMenu.IsVisible"/> 为假）照常下发并标 <see cref="MenuNode.Hidden"/>：页面仍可直接访问，导航里不显示
/// 停用的节点（<see cref="SysMenu.Status"/>）连同子树不进树：页面没有路由
/// </remarks>
public static class MenuTree
{
    /// <summary>
    /// 从启用的菜单行建树（按 <see cref="SysMenu.Order"/>、<see cref="SysMenu.Code"/> 排序）
    /// </summary>
    /// <param name="rows">全部菜单行</param>
    /// <returns>顶层节点，各自带着子树</returns>
    public static IReadOnlyList<MenuNode> Build(IReadOnlyList<SysMenu> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        // 顶层以 Guid.Empty 为键（字典键不能可空）；停用的行不分组，它的子节点也就走不到
        var byParent = rows.Where(static r => r.Status == MenuStatus.Active).GroupBy(static r => r.ParentId ?? Guid.Empty).ToDictionary(static g => g.Key, static g => g.OrderBy(static r => r.Order).ThenBy(static r => r.Code, StringComparer.Ordinal).ToList());
        return Children(Guid.Empty);

        // 取某个上级下的节点，逐层带上它们的子树
        List<MenuNode> Children(Guid parent)
            => byParent.TryGetValue(parent, out var items)
                ? items.Select(r => new MenuNode(r.Code, r.Kind, r.Route, r.Component, r.TitleKey, r.Title, r.Icon, r.Order, r.Permission, r.ExternalUrl, !r.IsVisible, r.KeepAlive, r.IsAffix, r.Badge, r.BadgeType, r.BadgeDot, Children(r.Id))).ToList()
                : [];
    }

    /// <summary>
    /// 按有效权限裁剪
    /// </summary>
    /// <remarks>
    /// 裁剪后没有子节点的目录一并去掉
    /// </remarks>
    /// <param name="nodes">要裁剪的节点</param>
    /// <param name="permissions">有效权限码</param>
    /// <returns>裁剪后的节点</returns>
    public static IReadOnlyList<MenuNode> Prune(IReadOnlyList<MenuNode> nodes, IReadOnlySet<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(permissions);
        var result = new List<MenuNode>(nodes.Count);
        foreach (var node in nodes)
        {
            // 没有它要求的权限：连同子树一起去掉
            if (node.Permission is not null && !permissions.Contains(node.Permission))
            {
                continue;
            }

            // 先裁子节点再看自己：一个子节点都不剩的目录不下发
            var children = Prune(node.Children, permissions);
            if (node.Kind == MenuKind.Directory && children.Count == 0)
            {
                continue;
            }

            result.Add(node with { Children = children });
        }

        return result;
    }

    /// <summary>
    /// 树里全部页面码（深度优先，只含页面节点）
    /// </summary>
    /// <param name="nodes">菜单树</param>
    /// <returns>页面码</returns>
    public static IReadOnlyList<string> Codes(IReadOnlyList<MenuNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        var codes = new List<string>();
        Walk(nodes);
        return codes;

        // 深度优先走一遍：只记页面节点的码，别的节点略过、照样往下走
        void Walk(IReadOnlyList<MenuNode> items)
        {
            foreach (var item in items)
            {
                if (item.Kind == MenuKind.Page)
                {
                    codes.Add(item.Code);
                }

                Walk(item.Children);
            }
        }
    }
}
