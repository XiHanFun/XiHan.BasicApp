// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Files.Seeds;

/// <summary>
/// 写入平台的缺省存储配置 <c>local-default</c>
/// </summary>
/// <remarks>
/// 本地目录、桶 <c>files</c>。只在从没写过时写入，之后由运营维护：改过的保持原样，删掉的不再长回来
/// </remarks>
/// <param name="service">配置服务</param>
public sealed class StorageConfigSeeder(StorageConfigService service) : ISeeder
{
    /// <summary>
    /// 缺省配置的编码
    /// </summary>
    public const string LocalDefault = "local-default";

    /// <inheritdoc />
    public string Name => "files.storage-configs";

    /// <inheritdoc />
    public int Order => SeedOrders.PlatformData + 1;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 写过就不再碰，已删除的也算：再建一条会抢走运营改设的缺省，上传随之换了地方
        if (await service.EverCreatedAsync(TenantIds.Platform, LocalDefault, context.CancellationToken).ConfigureAwait(false))
        {
            return Result.Success();
        }

        // 建成启用的缺省配置，全新部署即可上传；租户没有自己的缺省配置时也落在这里
        var definition = new StorageConfigDefinition(LocalDefault, "本地存储", StorageType.Local, Endpoint: null, Region: null, Bucket: "files", AccessKeyId: null, SecretAccessKey: null, Order: 10, Remark: null, ConditionalWrites: true);
        var created = await service.CreateAsync(TenantIds.Platform, definition, isDefault: true, StorageConfigStatus.Active, context.CancellationToken).ConfigureAwait(false);
        return created.IsFailure ? created.Error! : Result.Success();
    }
}
