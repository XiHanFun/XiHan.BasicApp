// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.RegularExpressions;
using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Contracts.Pages;

/// <summary>
/// 页面登记
/// </summary>
/// <remarks>
/// 方案 D4：每包一个 <c>&lt;包&gt;Pages</c>，列出页面码、路由、组件路径、图标、排序、所需权限码、子页面，以及固定标签、徽标、显示、缓存与启停的缺省值。菜单种子从各包登记派生，前端按组件路径精确映射
/// 组件路径 = 路由路径去前导斜杠 + <c>/index</c>，一律 kebab-case
/// </remarks>
public sealed partial record PageDescriptor
{
    /// <summary>
    /// 构造页面登记
    /// </summary>
    /// <param name="code">页面码</param>
    /// <param name="route">路由路径</param>
    /// <param name="titleKey">标题文案键</param>
    /// <param name="icon">图标名</param>
    /// <param name="order">同级排序</param>
    /// <param name="permission">进入页面所需的权限码；为空即只要求认证</param>
    /// <param name="children">子页面；不填即没有</param>
    /// <param name="directory">缺省所属目录的节点编码，只对顶层页面有效；为空即留在顶层</param>
    /// <param name="affix">是否缺省固定在标签栏</param>
    /// <param name="badge">缺省徽标；为空即不显示</param>
    /// <param name="visible">缺省是否在导航里显示；隐藏的页面仍可直接访问</param>
    /// <param name="keepAlive">页面标签缺省是否参与缓存</param>
    /// <param name="enabled">缺省是否启用；停用的页面连同子页面对所有角色都不下发</param>
    /// <exception cref="ArgumentException">页面码不符合 <c>&lt;包&gt;.&lt;页面&gt;</c> 文法、路由不以 <c>/</c> 开头或不是 kebab-case、权限码不符合三段文法时抛出</exception>
    public PageDescriptor(string code, string route, string titleKey, string? icon = null, int order = 0, string? permission = null, IReadOnlyList<PageDescriptor>? children = null, string? directory = null, bool affix = false, MenuBadge? badge = null, bool visible = true, bool keepAlive = false, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(route);
        ArgumentException.ThrowIfNullOrWhiteSpace(titleKey);
        // 登记写错在构造时就抛出：页面码、路由与权限码都要合文法，错的进不了菜单
        if (!CodePattern().IsMatch(code))
        {
            throw new ArgumentException($"Page code '{code}' must be '<package>.<page>' in lowercase.", nameof(code));
        }

        // 组件路径由路由推出来，前端按它精确找页面文件，所以路由限定为 kebab-case
        if (!route.StartsWith('/') || route.Length < 2 || !RoutePattern().IsMatch(route))
        {
            throw new ArgumentException($"Page route '{route}' must start with '/' and be kebab-case segments.", nameof(route));
        }

        if (permission is not null && !PermissionDescriptor.IsValidCode(permission))
        {
            throw new ArgumentException($"Page permission '{permission}' is not '<package>.<resource>.<action>'.", nameof(permission));
        }

        Code = code;
        Route = route;
        TitleKey = titleKey;
        Icon = icon;
        Order = order;
        Permission = permission;
        Children = children ?? [];
        Directory = directory;
        Affix = affix;
        Badge = badge;
        Visible = visible;
        KeepAlive = keepAlive;
        Enabled = enabled;
    }

    /// <summary>
    /// 页面码，如 <c>identity.users</c>
    /// </summary>
    public string Code { get; }

    /// <summary>
    /// 路由路径，如 <c>/identity/users</c>
    /// </summary>
    public string Route { get; }

    /// <summary>
    /// 标题文案键（前端按语言取）
    /// </summary>
    public string TitleKey { get; }

    /// <summary>
    /// 图标名
    /// </summary>
    public string? Icon { get; }

    /// <summary>
    /// 同级排序
    /// </summary>
    public int Order { get; }

    /// <summary>
    /// 进入页面所需的权限码
    /// </summary>
    /// <remarks>
    /// 为 <see langword="null"/> 时只要求认证
    /// </remarks>
    public string? Permission { get; }

    /// <summary>
    /// 子页面
    /// </summary>
    public IReadOnlyList<PageDescriptor> Children { get; }

    /// <summary>
    /// 缺省所属目录的节点编码
    /// </summary>
    /// <remarks>
    /// 只对顶层页面有效：没被运营定制的页面挂到这个目录下，目录不在（运营删了）即留在顶层
    /// </remarks>
    public string? Directory { get; }

    /// <summary>
    /// 是否缺省固定在标签栏
    /// </summary>
    /// <remarks>
    /// 没被运营定制的页面节点按它对齐，固定的标签不能关闭、也不能取消固定
    /// </remarks>
    public bool Affix { get; }

    /// <summary>
    /// 缺省徽标
    /// </summary>
    /// <remarks>
    /// 没被运营定制的页面节点按它对齐，为空即不显示徽标
    /// </remarks>
    public MenuBadge? Badge { get; }

    /// <summary>
    /// 缺省是否在导航里显示
    /// </summary>
    /// <remarks>
    /// 没被运营定制的页面节点按它对齐；隐藏的页面仍有路由、可直接访问
    /// </remarks>
    public bool Visible { get; }

    /// <summary>
    /// 页面标签缺省是否参与缓存
    /// </summary>
    /// <remarks>
    /// 没被运营定制的页面节点按它对齐
    /// </remarks>
    public bool KeepAlive { get; }

    /// <summary>
    /// 缺省是否启用
    /// </summary>
    /// <remarks>
    /// 没被运营定制的页面节点按它对齐；停用的页面连同子页面不下发、没有路由，菜单管理里照常列出、可再启用
    /// </remarks>
    public bool Enabled { get; }

    /// <summary>
    /// 组件路径：路由去前导斜杠 + <c>/index</c>
    /// </summary>
    public string Component => Route[1..] + "/index";

    /// <summary>
    /// 页面码的文法：<c>&lt;包&gt;.&lt;页面&gt;</c>，小写
    /// </summary>
    /// <returns>编译期生成的正则</returns>
    [GeneratedRegex("^[a-z][a-z0-9-]*\\.[a-z][a-z0-9-]*$")]
    private static partial Regex CodePattern();

    /// <summary>
    /// 路由的文法：斜杠开头，各段为 kebab-case
    /// </summary>
    /// <returns>编译期生成的正则</returns>
    [GeneratedRegex("^(/[a-z0-9]+(-[a-z0-9]+)*)+$")]
    private static partial Regex RoutePattern();
}
