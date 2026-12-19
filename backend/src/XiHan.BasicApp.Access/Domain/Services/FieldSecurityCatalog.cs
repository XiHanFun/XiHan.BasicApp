// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 字段安全的实体目录（单例）
/// </summary>
/// <remarks>
/// 汇总各包登记的 <see cref="FieldSecurityCatalogSection"/>，按实体码排序；两个包登记同一实体码即装配失败
/// </remarks>
public sealed class FieldSecurityCatalog
{
    private readonly Dictionary<string, FieldSecurityEntityDescriptor> _byCode;

    /// <summary>
    /// 由各包的登记构造
    /// </summary>
    /// <param name="sections">各包登记的实体</param>
    public FieldSecurityCatalog(IEnumerable<FieldSecurityCatalogSection> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);
        _byCode = new Dictionary<string, FieldSecurityEntityDescriptor>(StringComparer.Ordinal);
        foreach (var entity in sections.SelectMany(static s => s.Entities))
        {
            // 两个包登记了同一个实体码，认不出该按哪份算，装配时就报错
            if (!_byCode.TryAdd(entity.Code, entity))
            {
                throw new InvalidOperationException($"Field security entity '{entity.Code}' is registered twice.");
            }
        }

        Entities = _byCode.Values.OrderBy(static e => e.Code, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// 全部实体（按实体码排序）
    /// </summary>
    public IReadOnlyList<FieldSecurityEntityDescriptor> Entities { get; }

    /// <summary>
    /// 按实体码找实体
    /// </summary>
    /// <param name="code">实体码</param>
    /// <returns>找到的实体；没登记即为空</returns>
    public FieldSecurityEntityDescriptor? Find(string code) => _byCode.GetValueOrDefault(code);
}
