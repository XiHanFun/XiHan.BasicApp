// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Reporting.Domain.Services;

/// <summary>
/// 报表数据集的注册表
/// </summary>
/// <remarks>
/// 单例：构造时收下各包经 <see cref="ReportDatasetServiceCollectionExtensions.AddReportDataset{TDataset}"/> 投进来的全部登记，按 <see cref="ReportDatasetRules"/> 逐个校验，
/// 再核对权限码都已登记、作用侧覆盖本数据集（数据集两侧都有时权限码也要两侧都有），字段安全实体已登记；不合法或编码重复即抛出（Feature 把构造登记为启动核对）
/// </remarks>
public sealed class ReportDatasetRegistry
{
    private readonly SortedDictionary<string, ReportDatasetRegistration> _datasets = new(StringComparer.Ordinal);

    /// <summary>
    /// 收下全部登记并校验
    /// </summary>
    /// <param name="registrations">各包的登记</param>
    /// <param name="permissions">已登记的权限码</param>
    /// <param name="fieldSecurity">已登记的字段安全实体</param>
    /// <exception cref="ArgumentException">定义不合法、权限码没登记或作用侧不覆盖、字段安全实体没登记</exception>
    /// <exception cref="InvalidOperationException">编码重复</exception>
    public ReportDatasetRegistry(IEnumerable<ReportDatasetRegistration> registrations, RegisteredPermissions permissions, IEnumerable<FieldSecurityCatalogSection> fieldSecurity)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentNullException.ThrowIfNull(fieldSecurity);
        var entities = fieldSecurity.SelectMany(static s => s.Entities).Select(static e => e.Code).ToHashSet(StringComparer.Ordinal);
        // 逐个校验后收下，有一个不合规就抛出、让启动失败
        foreach (var registration in registrations)
        {
            Register(registration, permissions, entities);
        }
    }

    /// <summary>
    /// 全部数据集，按编码排序
    /// </summary>
    public IReadOnlyList<ReportDatasetDefinition> All => [.. _datasets.Values.Select(static r => r.Definition)];

    /// <summary>
    /// 按编码查找数据集
    /// </summary>
    /// <param name="code">数据集编码</param>
    /// <returns>没登记为 <see langword="null"/></returns>
    public ReportDatasetRegistration? Find(string? code)
        => string.IsNullOrWhiteSpace(code) ? null : _datasets.GetValueOrDefault(code.Trim());

    /// <summary>
    /// 数据集在某一侧是否提供
    /// </summary>
    /// <param name="definition">数据集定义</param>
    /// <param name="platform">是否为平台一侧</param>
    public static bool IsOffered(ReportDatasetDefinition definition, bool platform)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Scope == PermissionScope.Both || definition.Scope == (platform ? PermissionScope.Platform : PermissionScope.Tenant);
    }

    /// <summary>
    /// 校验并收下一个登记
    /// </summary>
    /// <param name="registration">数据集的登记</param>
    /// <param name="permissions">已登记的权限码</param>
    /// <param name="entities">已登记的字段安全实体编码</param>
    private void Register(ReportDatasetRegistration registration, RegisteredPermissions permissions, HashSet<string> entities)
    {
        ArgumentNullException.ThrowIfNull(registration);
        var definition = registration.Definition;
        // 依次核对定义本身、实现类型、权限码与字段安全实体，写错的都在启动时拦下
        if (ReportDatasetRules.Problem(definition) is { } problem)
        {
            throw new ArgumentException(problem, nameof(registration));
        }

        if (!typeof(IReportDataset).IsAssignableFrom(registration.Implementation))
        {
            throw new ArgumentException($"Report dataset '{definition.Code}' is implemented by '{registration.Implementation}', which is not an {nameof(IReportDataset)}.", nameof(registration));
        }

        foreach (var code in definition.Permissions)
        {
            var permission = permissions.Find(code)
                ?? throw new ArgumentException($"Report dataset '{definition.Code}' requires permission '{code}', which is not registered.", nameof(registration));
            // 数据集在哪一侧提供，权限码就要在哪一侧有，否则那一侧谁也取不了
            if (permission.Scope != PermissionScope.Both && permission.Scope != definition.Scope)
            {
                throw new ArgumentException($"Report dataset '{definition.Code}' is offered on {definition.Scope}, but permission '{code}' only exists on {permission.Scope}.", nameof(registration));
            }
        }

        if (definition.FieldSecurityEntity is { } entity && !entities.Contains(entity))
        {
            throw new ArgumentException($"Report dataset '{definition.Code}' applies field security entity '{entity}', which is not registered.", nameof(registration));
        }

        // 同一编码登记了两次，后来的不能静默覆盖已有的
        if (!_datasets.TryAdd(definition.Code, registration))
        {
            throw new InvalidOperationException($"Report dataset '{definition.Code}' is registered more than once.");
        }
    }
}
