// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;
using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 运行期登记一大批两侧都能生效的权限
/// </summary>
/// <remarks>
/// 代替装上许多插件的环境：缺省的条数超过一次查询最多取的行数，读库漏翻页的地方会露出来
/// </remarks>
/// <param name="count">登记几个权限</param>
public sealed class BulkPermissions(int count = 1200) : IRuntimePermissionSource
{
    /// <inheritdoc />
    public IReadOnlyList<PermissionCatalogSection> Sections { get; } =
    [
        new("bulk", [.. Enumerable.Range(0, count).Select(static i => new PermissionDescriptor($"bulk.items-{i:D4}.read", $"Bulk {i}", PermissionScope.Both))]),
    ];

    /// <summary>
    /// 登记的全部权限码，按权限码排序
    /// </summary>
    public IReadOnlyList<string> Codes => [.. Sections[0].Permissions.Select(static p => p.Code)];

    /// <inheritdoc />
    public IChangeToken GetChangeToken() => NullChangeToken.Singleton;
}
