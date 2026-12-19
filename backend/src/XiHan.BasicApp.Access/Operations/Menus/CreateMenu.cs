// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.Menus;

/// <summary>
/// 新建运营节点
/// </summary>
/// <remarks>
/// <c>POST /api/menus</c>（平台侧）。只能建目录、外链或内嵌（页面 <c>ACCESS_VALIDATION_008</c>）；编码存为 <c>custom.&lt;名&gt;</c> 且唯一（<c>ACCESS_CONFLICT_003</c>）；
/// 上级须是目录（<c>ACCESS_VALIDATION_006</c>），目录下可以再建目录；外链与内嵌的地址须是 http / https 绝对地址（<c>ACCESS_VALIDATION_007</c>），内嵌的路由按编码生成为 <c>/embed/&lt;名&gt;</c>；权限码须在目录里（<c>ACCESS_VALIDATION_001</c>）
/// </remarks>
/// <param name="menus">菜单仓储</param>
/// <param name="service">菜单域服务</param>
/// <param name="catalog">权限目录</param>
/// <param name="ids">标识生成器</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.MenusCreate)]
public sealed class CreateMenu(IRepository<SysMenu, Guid> menus, MenuService service, PermissionCatalog catalog, IIdGenerator<Guid> ids) : IOperation<CreateMenuRequest, MenuResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "menus.create";

    /// <inheritdoc />
    public async ValueTask<Result<MenuResponse>> HandleAsync(CreateMenuRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 菜单只在平台侧管理，租户主体（持有 * 的也一样）到这里就拒绝
        if (MenuService.RequirePlatform(context) is { } denied)
        {
            return denied;
        }

        // 页面节点只能来自页面登记，这里只建目录、外链与内嵌
        if (request.Kind == MenuKind.Page)
        {
            return Error.Validation(AccessErrors.MenuPageManaged, AccessMessages.MenuPageManaged);
        }

        // 编码统一加 custom. 前缀，不会与页面码相撞，再核对没被别的节点占用
        var code = MenuService.CustomCode(request.Code.Trim());
        var rows = await service.ListAsync(context.CancellationToken).ConfigureAwait(false);
        if (rows.Any(r => string.Equals(r.Code, code, StringComparison.Ordinal)))
        {
            return Error.Conflict(AccessErrors.MenuCodeTaken, AccessMessages.MenuCodeTaken, MessageArguments.Of(("code", code)));
        }

        // 上级只能是目录，留空即放在顶层
        if (MenuService.CheckParent(request.Kind, registeredChild: false, currentParentId: null, request.ParentId, rows) is { } parentError)
        {
            return parentError;
        }

        // 外链与内嵌必须有合规的地址，权限码要么不填、要么在目录里
        if (MenuRules.CheckUrlAndPermission(request.Kind, request.ExternalUrl, request.Permission, catalog) is { } invalid)
        {
            return invalid;
        }

        // 内嵌的路由按编码生成，外部地址只有外链与内嵌才存
        var row = new SysMenu
        {
            Id = ids.NewId(),
            Code = code,
            Kind = request.Kind,
            Package = MenuService.CustomPackage,
            Route = request.Kind == MenuKind.Embed ? MenuService.EmbedRoute(code) : string.Empty,
            ParentId = request.ParentId,
            Title = request.Title.Trim(),
            Icon = string.IsNullOrWhiteSpace(request.Icon) ? null : request.Icon.Trim(),
            Order = request.Order,
            Permission = string.IsNullOrWhiteSpace(request.Permission) ? null : request.Permission.Trim(),
            ExternalUrl = request.Kind is MenuKind.Link or MenuKind.Embed ? request.ExternalUrl!.Trim() : null,
            IsVisible = request.IsVisible,
            IsAffix = request.IsAffix,
            Status = request.Status,
            Badge = MenuRules.Normalize(request.Badge),
            BadgeType = MenuRules.Normalize(request.BadgeType),
            BadgeDot = request.BadgeDot,
        };
        var added = await menus.AddAsync(row, context.CancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : MenuResponse.From(row);
    }
}

/// <summary>
/// 菜单节点的外部地址、权限与徽标规则（新建与修改共用）
/// </summary>
internal static class MenuRules
{
    /// <summary>
    /// 徽标语气的取值：与组件库的 tone 同名
    /// </summary>
    public const string BadgeTypePattern = MenuBadge.TonePattern;

    /// <summary>
    /// 去掉首尾空白，空白即空
    /// </summary>
    /// <param name="value">原值</param>
    /// <returns>去掉首尾空白的值，原值为空或全是空白时为空</returns>
    public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// 校验外部地址与权限码
    /// </summary>
    /// <remarks>
    /// 外链与内嵌必须有合规地址、目录不能有地址；权限码可空，非空须在目录里
    /// </remarks>
    /// <param name="kind">节点种类</param>
    /// <param name="url">外部地址</param>
    /// <param name="permission">所需权限码，为空即不要求权限</param>
    /// <param name="catalog">权限目录</param>
    /// <returns>不合规时的错误，合规为空</returns>
    public static Error? CheckUrlAndPermission(MenuKind kind, string? url, string? permission, PermissionCatalog catalog)
    {
        // 外链与内嵌要有 http / https 的绝对地址，目录反过来不能带地址
        if (kind is MenuKind.Link or MenuKind.Embed ? !MenuService.IsValidUrl(url) : !string.IsNullOrWhiteSpace(url))
        {
            return Error.Validation(AccessErrors.MenuUrlInvalid, AccessMessages.MenuUrlInvalid);
        }

        // 填了权限码就要在目录里找得到，写错的当场报出来
        if (!string.IsNullOrWhiteSpace(permission) && catalog.Find(permission.Trim()) is null)
        {
            return Error.Validation(AccessErrors.PermissionUnknown, AccessMessages.PermissionUnknown, MessageArguments.Of(("code", permission.Trim())));
        }

        return null;
    }
}
