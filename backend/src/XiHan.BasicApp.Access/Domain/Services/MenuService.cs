// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 菜单域服务
/// </summary>
/// <remarks>
/// 只在平台侧管理、页面登记的查找（恢复默认用）、上级节点的规则、外链地址的规则
/// 规则：目录、外链与顶层页面可在顶层或某个目录下，目录可以一层层套下去，但不能挂到自己或自己的下级目录下；子页面钉在登记的父页面下
/// </remarks>
/// <param name="menus">菜单仓储</param>
/// <param name="pages">已登记的全部页面（含已安装插件的）</param>
public sealed class MenuService(IRepository<SysMenu, Guid> menus, RegisteredPages pages)
{
    /// <summary>
    /// 运营节点的包名与编码前缀
    /// </summary>
    public const string CustomPackage = "custom";

    /// <summary>
    /// 要求菜单只在平台侧管理
    /// </summary>
    /// <remarks>
    /// 权限是平台侧的；不受套餐限制的租户持有 <c>*</c> 也在这里拒绝
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>平台侧为空；租户侧是拒绝的错误</returns>
    public static Error? RequirePlatform(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.GetSecurity().Tenant is null ? null : Error.Denied(AccessErrors.MenuPlatformOnly, AccessMessages.MenuPlatformOnly);
    }

    /// <summary>
    /// 运营节点的编码
    /// </summary>
    /// <param name="name">运营填写的名</param>
    /// <returns><c>custom.&lt;名&gt;</c></returns>
    public static string CustomCode(string name) => $"{CustomPackage}.{name}";

    /// <summary>
    /// 内嵌节点的路由：编码 <c>custom.&lt;名&gt;</c> 对应 <c>/embed/&lt;名&gt;</c>
    /// </summary>
    /// <param name="code">内嵌节点的编码</param>
    /// <returns>前端路由</returns>
    public static string EmbedRoute(string code) => $"/embed/{code[(CustomPackage.Length + 1)..]}";

    /// <summary>
    /// 全部菜单行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>没删除的菜单行，含停用与隐藏的</returns>
    public ValueTask<IReadOnlyList<SysMenu>> ListAsync(CancellationToken cancellationToken) => menus.ListAllAsync(EntityQuery.All<SysMenu>(), cancellationToken);

    /// <summary>
    /// 在页面登记里找页面
    /// </summary>
    /// <param name="code">页面码</param>
    /// <returns>登记与父页面码（顶层为空）；登记里没有即空</returns>
    public (PageDescriptor Page, string? ParentCode)? FindRegistered(string code)
    {
        foreach (var section in pages.Sections)
        {
            if (Find(section.Pages, null) is { } found)
            {
                return found;
            }
        }

        return null;

        // 在一层页面与它们的子页面里逐层找，parent 是这一层的父页面码
        (PageDescriptor, string?)? Find(IReadOnlyList<PageDescriptor> pages, string? parent)
        {
            foreach (var page in pages)
            {
                if (string.Equals(page.Code, code, StringComparison.Ordinal))
                {
                    return (page, parent);
                }

                if (Find(page.Children, page.Code) is { } child)
                {
                    return child;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// 校验上级节点
    /// </summary>
    /// <remarks>
    /// 种类为 <paramref name="kind"/> 的节点改挂到 <paramref name="parentId"/> 是否合规（见类说明）；<paramref name="registeredChild"/> 为真时只能留在 <paramref name="currentParentId"/>
    /// <paramref name="selfId"/> 是已有节点的主键（新建为空）：目录沿上级链往上走，碰到自己即成环
    /// </remarks>
    /// <param name="kind">节点的种类</param>
    /// <param name="registeredChild">是不是登记在父页面下的子页面</param>
    /// <param name="currentParentId">现在的上级</param>
    /// <param name="parentId">要改挂到的上级，为空即顶层</param>
    /// <param name="rows">全部菜单行</param>
    /// <param name="selfId">已有节点的主键，新建为空</param>
    /// <returns>不合规的错误；合规为空</returns>
    public static Error? CheckParent(MenuKind kind, bool registeredChild, Guid? currentParentId, Guid? parentId, IReadOnlyList<SysMenu> rows, Guid? selfId = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        // 登记的子页面钉在父页面下，上级不能变
        if (registeredChild)
        {
            return parentId == currentParentId ? null : Error.Validation(AccessErrors.MenuParentInvalid, AccessMessages.MenuParentInvalid);
        }

        if (parentId is null)
        {
            return null;
        }

        var byId = rows.ToDictionary(static r => r.Id);
        // 上级要存在，而且只能是目录
        if (!byId.TryGetValue(parentId.Value, out var parent) || parent.Kind != MenuKind.Directory)
        {
            return Error.Validation(AccessErrors.MenuParentInvalid, AccessMessages.MenuParentInvalid);
        }

        // 不是目录当不了上级，新建的还没有下级，都不会成环
        if (kind != MenuKind.Directory || selfId is null)
        {
            return null;
        }

        // 只有目录能当上级，所以环只会出在目录之间：新上级是自己，或在自己的子树里
        // 走过的节点记下来：库里万一已有环（绕过操作写进去的）也不会转不出来
        var seen = new HashSet<Guid>();
        var cursor = parent;
        while (cursor is not null && seen.Add(cursor.Id))
        {
            if (cursor.Id == selfId.Value)
            {
                return Error.Validation(AccessErrors.MenuParentInvalid, AccessMessages.MenuParentInvalid);
            }

            cursor = cursor.ParentId is { } next && byId.TryGetValue(next, out var up) ? up : null;
        }

        return null;
    }

    /// <summary>
    /// 外链地址须是 http / https 的绝对地址
    /// </summary>
    /// <param name="url">外链地址</param>
    /// <returns>合法为真</returns>
    public static bool IsValidUrl(string? url)
        => !string.IsNullOrWhiteSpace(url)
           && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
           && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    /// <summary>
    /// 顶层页面的缺省上级：登记的目录
    /// </summary>
    /// <param name="page">页面登记</param>
    /// <param name="rows">现有的菜单行</param>
    /// <returns>目录节点的主键；页面没登记目录或目录不在（运营删了）即空</returns>
    public static Guid? DirectoryOf(PageDescriptor page, IEnumerable<SysMenu> rows)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(rows);
        return page.Directory is null
            ? null
            : rows.FirstOrDefault(r => r.Kind == MenuKind.Directory && string.Equals(r.Code, page.Directory, StringComparison.Ordinal))?.Id;
    }

    /// <summary>
    /// 按内置节点的定义建菜单行
    /// </summary>
    /// <param name="id">新行的主键</param>
    /// <param name="node">内置节点的定义</param>
    /// <param name="parentId">所属目录的主键；顶层为空</param>
    /// <returns>还没入库的菜单行</returns>
    public static SysMenu FromBuiltIn(Guid id, BuiltInMenu node, Guid? parentId)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new SysMenu
        {
            Id = id,
            Code = node.Code,
            Kind = node.Kind,
            Package = CustomPackage,
            Route = node.Kind == MenuKind.Embed ? EmbedRoute(node.Code) : string.Empty,
            ParentId = parentId,
            TitleKey = node.TitleKey,
            Icon = node.Icon,
            Order = node.Order,
            ExternalUrl = node.ExternalUrl,
            Permission = node.Permission,
            IsVisible = node.IsVisible,
            KeepAlive = node.KeepAlive,
            IsAffix = node.IsAffix,
            Status = node.Status,
            Badge = node.Badge?.Text,
            BadgeType = node.Badge?.Tone,
            BadgeDot = node.Badge?.Dot ?? false,
        };
    }

    /// <summary>
    /// 页面登记的启停状态
    /// </summary>
    /// <param name="page">页面登记</param>
    /// <returns>登记为启用即启用，否则停用</returns>
    public static MenuStatus StatusOf(PageDescriptor page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Enabled ? MenuStatus.Active : MenuStatus.Disabled;
    }

    /// <summary>
    /// 把页面节点的展示字段恢复为登记的值并清掉定制标记
    /// </summary>
    /// <param name="row">要恢复的页面节点</param>
    /// <param name="page">页面登记</param>
    /// <param name="parentId">登记对应的上级；顶层为空</param>
    public static void ResetPresentation(SysMenu row, PageDescriptor page, Guid? parentId)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(page);
        // 标题覆盖清掉，按登记的文案键取；其余取登记的值
        row.Title = null;
        row.Icon = page.Icon;
        row.Order = page.Order;
        row.ParentId = parentId;
        row.IsVisible = page.Visible;
        row.KeepAlive = page.KeepAlive;
        row.IsAffix = page.Affix;
        row.Status = StatusOf(page);
        row.Badge = page.Badge?.Text;
        row.BadgeType = page.Badge?.Tone;
        row.BadgeDot = page.Badge?.Dot ?? false;
        // 清掉定制标记，之后又随登记对齐
        row.IsCustomized = false;
    }
}
