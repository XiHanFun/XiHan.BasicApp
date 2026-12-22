// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.BasicApp.Settings.Infrastructure;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Seeds;

/// <summary>
/// 按各包登记的 <see cref="ConfigCatalogSection"/> 写平台的内建参数
/// </summary>
/// <remarks>
/// 目录类种子：名称、分组、数据类型、缺省值、是否允许租户覆盖、是否加密与说明每次对齐，没变不写；值、状态与排序号只在首次写入，之后归运营
/// 加密与否变了即就地加密或解密现值；运营先手建了同键的平台参数即收为内建
/// 现有的值不符合登记的数据类型即 <c>SETTINGS_VALIDATION_002</c>（消息带参数键），不改它：值要由人改对
/// </remarks>
/// <param name="configs">参数仓储</param>
/// <param name="values">参数值规则</param>
/// <param name="sections">各包登记的内建参数</param>
/// <param name="ids">标识生成器</param>
/// <param name="entries">参数缓存</param>
public sealed class ConfigCatalogSeeder(IRepository<SysConfig, Guid> configs, ConfigValues values, IEnumerable<ConfigCatalogSection> sections, IIdGenerator<Guid> ids, ConfigEntries entries) : ISeeder
{
    /// <inheritdoc />
    public string Name => "settings.configs";

    /// <inheritdoc />
    public int Order => SeedOrders.PlatformData + 2;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        const string platform = TenantIds.Platform;
        foreach (var descriptor in sections.SelectMany(static s => s.Configs))
        {
            var key = descriptor.Key;
            // 登记本身写错了（缺省值不合数据类型），播种时就报出来
            if (!ConfigValues.Matches(descriptor.DataType, descriptor.DefaultValue))
            {
                return Mismatch($"{key} defaultValue", descriptor.DataType);
            }

            var found = await configs.ListAsync(EntityQuery.All<SysConfig>().Where(new Specification<SysConfig>(c => c.OwnerTenantId == platform && c.Key == key)).Page(0, 1), context.CancellationToken).ConfigureAwait(false);
            // 平台还没有这个键：建成内建参数，值留空，生效的是缺省值
            if (found.Count == 0)
            {
                var config = new SysConfig
                {
                    Id = ids.NewId(),
                    OwnerTenantId = platform,
                    Key = key,
                    Status = descriptor.IsEnabled ? SettingStatus.Active : SettingStatus.Disabled,
                    Order = descriptor.Order,
                    IsBuiltIn = true,
                    IsEncrypted = descriptor.IsEncrypted,
                };
                Align(config, descriptor);
                var added = await configs.AddAsync(config, context.CancellationToken).ConfigureAwait(false);
                if (added.IsFailure)
                {
                    return added.Error!;
                }

                await entries.InvalidateAsync(platform, key, context.CancellationToken).ConfigureAwait(false);
                continue;
            }

            // 已经有了，也可能是运营先手建的：值解不开或不合登记的类型就报错，不替人改值
            var existing = found[0];
            var plaintext = values.PlaintextOf(existing);
            if (!plaintext.TryGetValue(out var value))
            {
                return plaintext.Error!;
            }

            var text = value.TryGetValue(out var stored) ? stored : null;
            if (!ConfigValues.Matches(descriptor.DataType, text))
            {
                return Mismatch(key, descriptor.DataType);
            }

            // 与登记完全一致，不写库
            if (existing.IsBuiltIn && existing.IsEncrypted == descriptor.IsEncrypted && IsAligned(existing, descriptor))
            {
                continue;
            }

            // 收为内建；加密与否变了就地加密或解密现值，再对齐登记的字段
            existing.IsBuiltIn = true;
            if (existing.IsEncrypted != descriptor.IsEncrypted)
            {
                existing.Value = descriptor.IsEncrypted ? values.Protect(text) : text;
                existing.IsEncrypted = descriptor.IsEncrypted;
            }

            Align(existing, descriptor);
            var updated = await configs.UpdateAsync(existing, context.CancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                return updated.Error!;
            }

            await entries.InvalidateAsync(platform, key, context.CancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 值不符合数据类型的错误
    /// </summary>
    /// <param name="field">哪里不符：参数键，缺省值不符的后面带 <c>defaultValue</c></param>
    /// <param name="type">登记的数据类型</param>
    /// <returns><c>SETTINGS_VALIDATION_002</c></returns>
    private static Error Mismatch(string field, ConfigDataType type)
        => Error.Validation(SettingsErrors.ValueTypeMismatch, SettingsMessages.ValueTypeMismatch, MessageArguments.Of(("field", field), ("type", type.ToString())));

    /// <summary>
    /// 每次对齐的字段是否已与登记一致
    /// </summary>
    /// <remarks>
    /// 值、状态与排序号归运营，不参与比较
    /// </remarks>
    /// <param name="config">现有的参数</param>
    /// <param name="descriptor">登记的元数据</param>
    /// <returns>一致、不用写库为真</returns>
    private static bool IsAligned(SysConfig config, ConfigDescriptor descriptor)
        => config.Name == descriptor.Name
            && config.Group == descriptor.Group
            && config.DataType == descriptor.DataType
            && config.DefaultValue == descriptor.DefaultValue
            && config.AllowTenantOverride == descriptor.AllowTenantOverride
            && config.Description == descriptor.Description;

    /// <summary>
    /// 把登记的元数据写到参数上
    /// </summary>
    /// <param name="config">要写的参数</param>
    /// <param name="descriptor">登记的元数据</param>
    private static void Align(SysConfig config, ConfigDescriptor descriptor)
    {
        config.Name = descriptor.Name;
        config.Group = descriptor.Group;
        config.DataType = descriptor.DataType;
        config.DefaultValue = descriptor.DefaultValue;
        config.AllowTenantOverride = descriptor.AllowTenantOverride;
        config.Description = descriptor.Description;
    }
}
