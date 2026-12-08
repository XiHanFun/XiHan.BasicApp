// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Settings;

namespace XiHan.BasicApp.Settings.Infrastructure;

/// <summary>
/// 按编码读平台字典的项
/// </summary>
/// <param name="sets">字典项缓存</param>
public sealed class DictItemReader(DictOptionSets sets) : IDictItemReader
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DictItemValue>> PlatformItemsAsync(string code, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return await sets.ItemsOfAsync(TenantIds.Platform, code, cancellationToken).ConfigureAwait(false) ?? [];
    }
}
