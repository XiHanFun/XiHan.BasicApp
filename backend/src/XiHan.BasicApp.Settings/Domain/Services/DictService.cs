// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Domain.Services;

/// <summary>
/// 字典与字典项的规则
/// </summary>
/// <remarks>
/// 编码占用（字典不覆盖）、项的树（同字典、无环、深度优先展平）、缺省项唯一、元数据是 JSON
/// </remarks>
/// <param name="dicts">字典仓储</param>
/// <param name="items">字典项仓储</param>
public sealed class DictService(IRepository<SysDict, Guid> dicts, IRepository<SysDictItem, Guid> items)
{
    /// <summary>
    /// 编码是否已被占用
    /// </summary>
    /// <remarks>
    /// 平台建字典查全库，租户建字典查平台与本租户（字典不覆盖，平台与租户之间也不能同码）
    /// </remarks>
    /// <param name="code">字典编码</param>
    /// <param name="owner">要建字典的一侧：平台或租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已被占用为真</returns>
    public async Task<bool> IsCodeTakenAsync(string code, string owner, CancellationToken cancellationToken)
    {
        const string platform = TenantIds.Platform;
        var specification = SettingsScope.IsPlatform(owner)
            ? new Specification<SysDict>(d => d.Code == code)
            : new Specification<SysDict>(d => d.Code == code && (d.OwnerTenantId == owner || d.OwnerTenantId == platform));
        return await dicts.CountAsync(EntityQuery.All<SysDict>().Where(specification), cancellationToken).ConfigureAwait(false) > 0;
    }

    /// <summary>
    /// 在这一侧可见的字典里按编码找
    /// </summary>
    /// <param name="code">字典编码</param>
    /// <param name="owner">查看的一侧：平台或租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>找到的字典；这一侧看不见即无值</returns>
    public async Task<Maybe<SysDict>> FindVisibleByCodeAsync(string code, string owner, CancellationToken cancellationToken)
    {
        const string platform = TenantIds.Platform;
        var rows = await dicts.ListAsync(
            EntityQuery.All<SysDict>().Where(new Specification<SysDict>(d => d.Code == code && (d.OwnerTenantId == owner || d.OwnerTenantId == platform))),
            cancellationToken).ConfigureAwait(false);
        // 平台与本租户之间不会同码，最多一条
        return rows.Count == 0 ? Maybe.None<SysDict>() : Maybe.Some(rows[0]);
    }

    /// <summary>
    /// 字典的编码
    /// </summary>
    /// <param name="dictId">字典主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>字典不存在即 <c>null</c></returns>
    public async Task<string?> CodeOfAsync(Guid dictId, CancellationToken cancellationToken)
        => (await dicts.FindAsync(dictId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var dict) ? dict.Code : null;

    /// <summary>
    /// 在这一侧可见的字典里按主键找
    /// </summary>
    /// <param name="id">字典主键</param>
    /// <param name="owner">查看的一侧：平台或租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>找到的字典；不存在或这一侧看不见即无值</returns>
    public async Task<Maybe<SysDict>> FindVisibleAsync(Guid id, string owner, CancellationToken cancellationToken)
    {
        var found = await dicts.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var dict) && SettingsScope.IsVisible(dict, owner) ? Maybe.Some(dict) : Maybe.None<SysDict>();
    }

    /// <summary>
    /// 字典的全部项（按主键排序）
    /// </summary>
    /// <remarks>
    /// 编码唯一、无环与缺省项唯一都要看全部项，不能截断：一次查询最多取 <see cref="EntityQuery.DefaultMaxTake"/> 条，
    /// 按主键排序逐页取到不足一页为止
    /// </remarks>
    /// <param name="dictId">字典主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>全部字典项，含停用的</returns>
    public async Task<IReadOnlyList<SysDictItem>> ItemsOfAsync(Guid dictId, CancellationToken cancellationToken)
    {
        var specification = new Specification<SysDictItem>(i => i.DictId == dictId);
        var all = new List<SysDictItem>();
        while (true)
        {
            var page = await items.ListAsync(
                EntityQuery.All<SysDictItem>().Where(specification).OrderBy(static i => i.Id).Page(all.Count, EntityQuery.DefaultMaxTake),
                cancellationToken).ConfigureAwait(false);
            all.AddRange(page);
            // 不足一页，后面没有了
            if (page.Count < EntityQuery.DefaultMaxTake)
            {
                return all;
            }
        }
    }

    /// <summary>
    /// 深度优先展平字典项
    /// </summary>
    /// <remarks>
    /// 同级按排序号、再按编码；上级缺失的项当顶层
    /// </remarks>
    /// <param name="all">一本字典的全部项</param>
    /// <returns>（项, 层级）列表</returns>
    public static IReadOnlyList<(SysDictItem Item, int Depth)> Flatten(IReadOnlyList<SysDictItem> all)
    {
        ArgumentNullException.ThrowIfNull(all);
        var ids = all.Select(static i => i.Id).ToHashSet();
        // 下级按上级分组并排好序；没有上级、或上级不在这批项里的都当顶层
        var children = all
            .Where(i => i.ParentId.HasValue && ids.Contains(i.ParentId.Value))
            .GroupBy(static i => i.ParentId!.Value)
            .ToDictionary(static g => g.Key, static g => g.OrderBy(static i => i.Order).ThenBy(static i => i.Code, StringComparer.Ordinal).ToList());
        var roots = all
            .Where(i => !i.ParentId.HasValue || !ids.Contains(i.ParentId.Value))
            .OrderBy(static i => i.Order)
            .ThenBy(static i => i.Code, StringComparer.Ordinal);
        var result = new List<(SysDictItem, int)>(all.Count);
        // 用栈做深度优先：后进先出，所以同一级倒着压入，弹出来才是排好的先后
        var stack = new Stack<(SysDictItem Item, int Depth)>();
        foreach (var root in roots.Reverse())
        {
            stack.Push((root, 0));
        }

        while (stack.Count > 0)
        {
            var (item, depth) = stack.Pop();
            result.Add((item, depth));
            if (children.TryGetValue(item.Id, out var list))
            {
                for (var index = list.Count - 1; index >= 0; index--)
                {
                    stack.Push((list[index], depth + 1));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// 一项的层级（顶层为 0）
    /// </summary>
    /// <param name="item">要看的项</param>
    /// <param name="all">所在字典的全部项</param>
    /// <returns>往上数到顶层的层数</returns>
    public static int DepthOf(SysDictItem item, IReadOnlyList<SysDictItem> all)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(all);
        var byId = all.ToDictionary(static i => i.Id);
        var depth = 0;
        var current = item;
        // 顺着上级往上数，最多数到总项数：数据里有环也停得下来
        while (current.ParentId is { } parentId && byId.TryGetValue(parentId, out var parent) && depth < all.Count)
        {
            depth++;
            current = parent;
        }

        return depth;
    }

    /// <summary>
    /// 校验字典项的上级
    /// </summary>
    /// <remarks>
    /// 上级在同一字典里，不是自己，也不是自己的下级（<paramref name="itemId"/> 为空即新建，只查存在）
    /// </remarks>
    /// <param name="parentId">上级项的主键，为空即放在顶层</param>
    /// <param name="itemId">要改的项，为空即新建</param>
    /// <param name="all">所在字典的全部项</param>
    /// <returns>上级可用即成功，否则 <c>SETTINGS_VALIDATION_004</c></returns>
    public static Result CheckParent(Guid? parentId, Guid? itemId, IReadOnlyList<SysDictItem> all)
    {
        ArgumentNullException.ThrowIfNull(all);
        // 放在顶层，没有上级要核对
        if (parentId is not { } candidate)
        {
            return Result.Success();
        }

        var byId = all.ToDictionary(static i => i.Id);
        if (!byId.ContainsKey(candidate))
        {
            return Error.Validation(SettingsErrors.DictItemParentInvalid, SettingsMessages.DictItemParentInvalid);
        }

        // 从候选上级往上走，碰到自己就成环
        var steps = 0;
        Guid? cursor = candidate;
        while (cursor is { } current && steps <= all.Count)
        {
            if (itemId == current)
            {
                return Error.Validation(SettingsErrors.DictItemParentInvalid, SettingsMessages.DictItemParentInvalid);
            }

            cursor = byId.TryGetValue(current, out var node) ? node.ParentId : null;
            steps++;
        }

        return Result.Success();
    }

    /// <summary>
    /// 元数据为空或是 JSON
    /// </summary>
    /// <param name="metadata">元数据文本</param>
    /// <returns>为空或解析得了即成功，否则 <c>SETTINGS_VALIDATION_003</c></returns>
    public static Result CheckMetadata(string? metadata)
    {
        if (string.IsNullOrWhiteSpace(metadata))
        {
            return Result.Success();
        }

        try
        {
            // 只看能不能解析，不限定是对象
            using var document = JsonDocument.Parse(metadata);
            return Result.Success();
        }
        catch (JsonException)
        {
            return Error.Validation(SettingsErrors.MetadataNotJson, SettingsMessages.MetadataNotJson);
        }
    }

    /// <summary>
    /// 把字典里除 <paramref name="keep"/> 之外的缺省项都取消
    /// </summary>
    /// <param name="dictId">字典主键</param>
    /// <param name="keep">保留为缺省的那一项</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>有一项写入失败就返回那个失败</returns>
    public async Task<Result> ClearOtherDefaultsAsync(Guid dictId, Guid keep, CancellationToken cancellationToken)
    {
        var others = await items.ListAsync(EntityQuery.All<SysDictItem>().Where(new Specification<SysDictItem>(i => i.DictId == dictId && i.IsDefault && i.Id != keep)), cancellationToken).ConfigureAwait(false);
        foreach (var other in others)
        {
            other.IsDefault = false;
            var updated = await items.UpdateAsync(other, cancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                return updated;
            }
        }

        return Result.Success();
    }
}
