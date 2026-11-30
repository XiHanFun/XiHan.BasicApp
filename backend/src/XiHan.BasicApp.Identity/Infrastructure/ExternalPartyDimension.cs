// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 外部主体的数据范围维度
/// </summary>
/// <remarks>
/// 编码 <see cref="ExternalAccounts.PartyDimension"/>，键是主体主键（<c>D</c> 格式）。外部账号一律只看自己主体的行（<see cref="RestrictAsync"/>）；
/// 员工默认不受限，管理员可以给角色或用户挑几个主体。业务包把实体上「所属外部主体」那一列登记到这个维度即生效
/// </remarks>
/// <param name="parties">主体仓储</param>
public sealed class ExternalPartyDimension(IRepository<SysExternalParty, Guid> parties) : IDataScopeDimension
{
    /// <inheritdoc />
    public string Code => ExternalAccounts.PartyDimension;

    /// <inheritdoc />
    public string LabelKey => IdentityMessages.ExternalPartyDimensionLabel;

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<DataScopeDimensionOption>>> SearchAsync(DataScopeDimensionQuery query, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        var owner = ExternalPartyService.OwnerOf(context);
        Specification<SysExternalParty> spec;
        if (query.Keys is { Count: > 0 } keys)
        {
            var ids = keys.Select(static k => Guid.TryParse(k, out var id) ? id : (Guid?)null).OfType<Guid>().ToList();
            spec = new Specification<SysExternalParty>(p => p.OwnerTenantId == owner && ids.Contains(p.Id));
        }
        else if (query.Keyword is { Length: > 0 } keyword)
        {
            spec = new Specification<SysExternalParty>(p => p.OwnerTenantId == owner && (p.Code.Contains(keyword) || p.Name.Contains(keyword)));
        }
        else
        {
            spec = new Specification<SysExternalParty>(p => p.OwnerTenantId == owner);
        }

        var rows = await parties.ListAsync(EntityQuery.All<SysExternalParty>().Where(spec).Page(0, query.Limit), context.CancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<DataScopeDimensionOption>>([.. rows.Select(static p => new DataScopeDimensionOption(p.Id.ToString("D"), $"{p.Name} ({p.Code})"))]);
    }

    /// <inheritdoc />
    public ValueTask<Maybe<IReadOnlySet<string>>> RestrictAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ValueTask.FromResult(ExternalAccounts.PartyOf(context.GetSecurity()).TryGetValue(out var party)
            ? Maybe.Some<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal) { party.ToString("D") })
            : Maybe.None<IReadOnlySet<string>>());
    }
}
