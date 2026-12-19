// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// <see cref="IExternalPartyDirectory"/> 的实现（单例）
/// </summary>
/// <remarks>
/// 每次都读主库，不缓存：停用主体或主账号立即生效
/// </remarks>
/// <param name="scopes">作用域工厂</param>
public sealed class ExternalPartyDirectory(IServiceScopeFactory scopes) : IExternalPartyDirectory
{
    /// <inheritdoc />
    public async ValueTask<ExternalPartyInfo?> FindAsync(Guid partyId, CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, (services, ct) => ReadAsync(services, partyId, ct), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 在给定的作用域里读一个外部主体
    /// </summary>
    /// <param name="services">给定作用域的服务</param>
    /// <param name="partyId">主体主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不存在为 <see langword="null"/></returns>
    public static async Task<ExternalPartyInfo?> ReadAsync(IServiceProvider services, Guid partyId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (!(await services.GetRequiredService<IRepository<SysExternalParty, Guid>>().FindAsync(partyId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var party))
        {
            return null;
        }

        // 没指定主账号算正常；指定了就要还在用、也还属于这个主体，否则算主账号停用
        var masterActive = true;
        if (party.MasterUserId is { } masterId)
        {
            var master = await services.GetRequiredService<IRepository<SysUser, Guid>>().FindAsync(masterId, cancellationToken).ConfigureAwait(false);
            masterActive = master.TryGetValue(out var user) && user.Status == UserStatus.Active && user.ExternalPartyId == party.Id;
        }

        return new ExternalPartyInfo(party.Id, party.OwnerTenantId, party.Category, party.Status == ExternalPartyStatus.Active, party.MasterUserId, masterActive);
    }
}
