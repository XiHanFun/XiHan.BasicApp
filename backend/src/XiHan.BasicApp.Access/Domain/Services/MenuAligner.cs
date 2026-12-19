// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 菜单的页面节点与页面登记对齐
/// </summary>
/// <remarks>
/// 菜单种子与运行期（插件安装、卸载之后）共用：页面登记取 <see cref="RegisteredPages"/>（各包启动期登记的加上已安装插件的）
/// 各包的页面登记 → 页面节点。按页面码匹配：有则对齐，没有则新增，登记里已不存在的页面节点删除；子页面挂到父页面
/// 登记的字段（包、路由、组件、标题键、权限、子页面的上级）每次对齐；展示字段（图标、排序、固定标签、徽标、顶层页面的上级）只在节点没被运营定制时对齐，启停登记里没有，只有新建时取缺省值
/// 内置的目录与外链（<see cref="BuiltInMenus"/>）只首写：写过一次（含已删除的）就不再碰；运营建的目录与外链不碰
/// </remarks>
/// <param name="menus">菜单仓储</param>
/// <param name="pages">已登记的全部页面</param>
/// <param name="ids">标识生成器</param>
public sealed class MenuAligner(IRepository<SysMenu, Guid> menus, RegisteredPages pages, IIdGenerator<Guid> ids) : IPageMenuAligner
{
    /// <inheritdoc />
    public async Task<Result> AlignAsync(CancellationToken cancellationToken)
    {
        // 连已软删除的一起取：existing 只留没删的供匹配，内置节点还要知道哪些写过又被删了
        var written = await menus.ListAsync(EntityQuery.All<SysMenu>() with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false);
        var existing = written.Where(static m => !m.IsDeleted).ToDictionary(static m => m.Code, StringComparer.Ordinal);
        var builtIn = await WriteBuiltInAsync(written.Select(static m => m.Code).ToHashSet(StringComparer.Ordinal), existing, cancellationToken).ConfigureAwait(false);
        if (builtIn.IsFailure)
        {
            return builtIn;
        }

        // 逐包对齐页面登记，走过的页面码记进 seen
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in pages.Sections.OrderBy(static s => s.Package, StringComparer.Ordinal))
        {
            var aligned = await AlignAsync(section.Package, section.Pages, parentId: null, existing, seen, cancellationToken).ConfigureAwait(false);
            if (aligned.IsFailure)
            {
                return aligned;
            }
        }

        // 没走到的页面节点已不在登记里（包关掉了、插件卸载了），删除
        var stale = existing.Values.Where(m => m.Kind == MenuKind.Page && !seen.Contains(m.Code)).ToList();
        if (stale.Count > 0)
        {
            foreach (var outcome in await menus.RemoveRangeAsync(stale, cancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome;
                }
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 首写内置的目录与外链
    /// </summary>
    /// <param name="written">写过的全部编码，含已删除的</param>
    /// <param name="existing">现有节点，按编码索引；新写的节点补进来，供后面的节点当上级</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪个节点写入失败就返回那个失败</returns>
    private async Task<Result> WriteBuiltInAsync(HashSet<string> written, Dictionary<string, SysMenu> existing, CancellationToken cancellationToken)
    {
        foreach (var node in BuiltInMenus.All)
        {
            // 写过就不再碰：运营改过的保持原样，删掉的也不会再长回来
            if (written.Contains(node.Code))
            {
                continue;
            }

            var row = new SysMenu
            {
                Id = ids.NewId(),
                Code = node.Code,
                Kind = node.Kind,
                Package = MenuService.CustomPackage,
                Route = node.Kind == MenuKind.Embed ? MenuService.EmbedRoute(node.Code) : string.Empty,
                ParentId = node.ParentCode is not null && existing.TryGetValue(node.ParentCode, out var parent) && parent.Kind == MenuKind.Directory ? parent.Id : null,
                TitleKey = node.TitleKey,
                Icon = node.Icon,
                Order = node.Order,
                ExternalUrl = node.ExternalUrl,
                Badge = node.Badge?.Text,
                BadgeType = node.Badge?.Tone,
                BadgeDot = node.Badge?.Dot ?? false,
            };
            var added = await menus.AddAsync(row, cancellationToken).ConfigureAwait(false);
            if (added.IsFailure)
            {
                return added;
            }

            existing[node.Code] = row;
        }

        return Result.Success();
    }

    /// <summary>
    /// 对齐同一层的页面节点，再逐层对齐子页面
    /// </summary>
    /// <param name="package">页面所属的包</param>
    /// <param name="pages">同一层的页面登记</param>
    /// <param name="parentId">父页面节点的主键，顶层页面为空</param>
    /// <param name="existing">现有节点，按编码索引；新建的节点补进来</param>
    /// <param name="seen">走过的页面码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪个节点写入失败就返回那个失败</returns>
    private async Task<Result> AlignAsync(string package, IReadOnlyList<PageDescriptor> pages, Guid? parentId, Dictionary<string, SysMenu> existing, HashSet<string> seen, CancellationToken cancellationToken)
    {
        foreach (var page in pages)
        {
            seen.Add(page.Code);
            // 子页面的上级是父页面；顶层页面取登记的目录，目录不在即留在顶层
            var defaultParent = parentId ?? MenuService.DirectoryOf(page, existing.Values);
            Result written;
            // 已有节点：与登记有出入才写库，避免每次启动都更新一遍；没有的节点：按登记新建
            if (existing.TryGetValue(page.Code, out var row))
            {
                if (Differs(row, page, package, parentId, defaultParent))
                {
                    Apply(row, page, package, parentId, defaultParent);
                    written = await menus.UpdateAsync(row, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    written = Result.Success();
                }
            }
            else
            {
                row = new SysMenu { Id = ids.NewId(), Code = page.Code, Kind = MenuKind.Page };
                Apply(row, page, package, parentId, defaultParent);
                written = await menus.AddAsync(row, cancellationToken).ConfigureAwait(false);
                existing[page.Code] = row;
            }

            if (written.IsFailure)
            {
                return written;
            }

            // 父节点落定后才有主键可挂，子页面最后递归
            var children = await AlignAsync(package, page.Children, row.Id, existing, seen, cancellationToken).ConfigureAwait(false);
            if (children.IsFailure)
            {
                return children;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 节点与页面登记是否有出入
    /// </summary>
    /// <remarks>
    /// 子页面的上级归登记；顶层页面的上级是展示字段（可挂到运营目录下），没被定制时取缺省（登记的目录，不在即顶层）
    /// </remarks>
    /// <param name="row">菜单节点</param>
    /// <param name="page">页面登记</param>
    /// <param name="package">页面所属的包</param>
    /// <param name="parentId">父页面节点的主键，顶层页面为空</param>
    /// <param name="defaultParent">没被定制时的上级</param>
    /// <returns>有出入、需要写库为真</returns>
    private static bool Differs(SysMenu row, PageDescriptor page, string package, Guid? parentId, Guid? defaultParent)
        => row.Kind != MenuKind.Page
           // 登记的字段：不论是否定制都要一致
           || !string.Equals(row.Package, package, StringComparison.Ordinal)
           || !string.Equals(row.Route, page.Route, StringComparison.Ordinal)
           || !string.Equals(row.Component, page.Component, StringComparison.Ordinal)
           || !string.Equals(row.TitleKey, page.TitleKey, StringComparison.Ordinal)
           || !string.Equals(row.Permission, page.Permission, StringComparison.Ordinal)
           || row.ExternalUrl is not null
           || (parentId is not null && row.ParentId != parentId)
           // 展示字段：只在没被运营定制时比对
           || (!row.IsCustomized && (row.ParentId != defaultParent || !string.Equals(row.Icon, page.Icon, StringComparison.Ordinal) || row.Order != page.Order || row.IsAffix != page.Affix
               || !string.Equals(row.Badge, page.Badge?.Text, StringComparison.Ordinal) || !string.Equals(row.BadgeType, page.Badge?.Tone, StringComparison.Ordinal) || row.BadgeDot != (page.Badge?.Dot ?? false)));

    /// <summary>
    /// 把页面登记写到节点上
    /// </summary>
    /// <param name="row">菜单节点</param>
    /// <param name="page">页面登记</param>
    /// <param name="package">页面所属的包</param>
    /// <param name="parentId">父页面节点的主键，顶层页面为空</param>
    /// <param name="defaultParent">没被定制时的上级</param>
    private static void Apply(SysMenu row, PageDescriptor page, string package, Guid? parentId, Guid? defaultParent)
    {
        // 登记的字段每次都写
        row.Kind = MenuKind.Page;
        row.Package = package;
        row.Route = page.Route;
        row.Component = page.Component;
        row.TitleKey = page.TitleKey;
        row.Permission = page.Permission;
        row.ExternalUrl = null;
        // 子页面钉在登记的父页面下，运营挪不走
        if (parentId is not null)
        {
            row.ParentId = parentId;
        }

        // 展示字段：运营定制过就不覆盖
        if (!row.IsCustomized)
        {
            row.ParentId = defaultParent;
            row.Icon = page.Icon;
            row.Order = page.Order;
            row.IsAffix = page.Affix;
            row.Badge = page.Badge?.Text;
            row.BadgeType = page.Badge?.Tone;
            row.BadgeDot = page.Badge?.Dot ?? false;
        }
    }
}
