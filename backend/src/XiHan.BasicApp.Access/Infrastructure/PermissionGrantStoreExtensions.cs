// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 授予存储的整批读取
/// </summary>
public static class PermissionGrantStoreExtensions
{
    /// <summary>
    /// 逐页读完一个主体的全部权限码
    /// </summary>
    /// <remarks>
    /// 一次查询至多取 <see cref="PermissionGrantQuery.MaxTake"/> 条，权限的条数随插件增长、没有上限，只取一页会漏掉后面的
    /// </remarks>
    /// <param name="store">授予存储</param>
    /// <param name="subject">角色或用户</param>
    /// <param name="tenant">只取哪个租户列的授予</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>权限码，去重并按码排列；任一页读失败即整次失败</returns>
    public static async Task<Result<IReadOnlyList<string>>> ListPermissionsAsync(this IPermissionGrantAdministration store, GrantSubject subject, GrantTenantFilter tenant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(tenant);
        var permissions = new SortedSet<string>(StringComparer.Ordinal);
        for (var skip = 0; ; skip += PermissionGrantQuery.MaxTake)
        {
            var listed = await store.ListAsync(new PermissionGrantQuery { Subject = subject, Tenant = tenant, Skip = skip, Take = PermissionGrantQuery.MaxTake }, cancellationToken).ConfigureAwait(false);
            if (!listed.TryGetValue(out var page))
            {
                return listed.Error!;
            }

            permissions.UnionWith(page.Items.Select(static g => g.Permission));
            // 不足一页就是最后一页
            if (page.Items.Count < PermissionGrantQuery.MaxTake)
            {
                return permissions.ToList();
            }
        }
    }
}
