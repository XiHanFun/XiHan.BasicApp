// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Settings;

/// <summary>
/// 读字典的项（Settings 包实现）
/// </summary>
/// <remarks>
/// 各包经 <see cref="DictCatalogServiceCollectionExtensions.AddDictCatalog"/> 登记的内建字典都在平台侧，租户不能建同码字典，代码里按编码依赖的字典只读平台那一本
/// 由使用者挑字典的地方（表单的选项来源）按一侧来读：本侧自己的，加上平台的
/// 与 <c>dicts.options</c> 同一份缓存，字典与字典项写入即失效；停用的项照常给出并标为停用
/// 同层的包不互相引用，要按字典核对编码或取附加值的包注入这个接口；没装 Settings 时容器里没有它
/// </remarks>
public interface IDictItemReader
{
    /// <summary>
    /// 按编码取平台字典的项
    /// </summary>
    /// <param name="code">字典编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>深度优先展平的项；平台没有这本字典或字典停用时为空</returns>
    Task<IReadOnlyList<DictItemValue>> PlatformItemsAsync(string code, CancellationToken cancellationToken);

    /// <summary>
    /// 一侧能用的字典
    /// </summary>
    /// <param name="side">一侧：平台或租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本侧与平台启用的字典，按排序号与编码排</returns>
    Task<IReadOnlyList<DictSummary>> DictsAsync(string side, CancellationToken cancellationToken);

    /// <summary>
    /// 按编码取一侧能用的字典
    /// </summary>
    /// <remarks>
    /// 停用的字典也给出全部的项，已经按它选过的值才念得出名称
    /// </remarks>
    /// <param name="side">一侧：平台或租户 ID</param>
    /// <param name="code">字典编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本侧的字典，没有再取平台的，都没有时为空</returns>
    Task<DictContent?> FindAsync(string side, string code, CancellationToken cancellationToken);
}

/// <summary>
/// 一本字典
/// </summary>
/// <param name="Code">字典编码</param>
/// <param name="Name">名称</param>
public sealed record DictSummary(string Code, string Name);

/// <summary>
/// 一本字典的状态与项
/// </summary>
/// <param name="Disabled">字典是否停用</param>
/// <param name="Items">深度优先展平的项，含停用的</param>
public sealed record DictContent(bool Disabled, IReadOnlyList<DictItemValue> Items);

/// <summary>
/// 一个字典项
/// </summary>
/// <param name="Code">项编码，业务数据按它存</param>
/// <param name="Name">显示名</param>
/// <param name="Value">附加值</param>
/// <param name="ParentCode">上级项编码；顶层为 <c>null</c></param>
/// <param name="IsDefault">是否为缺省项</param>
/// <param name="Disabled">是否停用</param>
public sealed record DictItemValue(string Code, string Name, string? Value, string? ParentCode, bool IsDefault, bool Disabled);
