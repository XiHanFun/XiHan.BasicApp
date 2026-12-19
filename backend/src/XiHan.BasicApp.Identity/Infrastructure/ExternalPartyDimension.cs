// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Notification;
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
        var found = await SearchPartiesAsync(parties, ExternalPartyService.OwnerOf(context), query.Keyword, query.Keys, query.Limit, context.CancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<DataScopeDimensionOption>>([.. found.Select(static p => new DataScopeDimensionOption(p.Key, p.Label))]);
    }

    /// <inheritdoc />
    public ValueTask<Maybe<IReadOnlySet<string>>> RestrictAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ValueTask.FromResult(ExternalAccounts.PartyOf(context.GetSecurity()).TryGetValue(out var party)
            ? Maybe.Some<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal) { party.ToString("D") })
            : Maybe.None<IReadOnlySet<string>>());
    }

    /// <summary>
    /// 按关键字或键查一侧的主体
    /// </summary>
    /// <param name="parties">主体仓储</param>
    /// <param name="owner">主体所属的一侧</param>
    /// <param name="keyword">关键字，匹配编码或名称；为空即不筛</param>
    /// <param name="keys">要回显的键；给了即只按它查</param>
    /// <param name="limit">条数上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>键（主键 <c>D</c> 格式）与显示名「名称 (编码)」</returns>
    internal static async Task<IReadOnlyList<(string Key, string Label)>> SearchPartiesAsync(IRepository<SysExternalParty, Guid> parties, string owner, string? keyword, IReadOnlyList<string>? keys, int limit, CancellationToken cancellationToken)
    {
        Specification<SysExternalParty> spec;
        // 给了键是回显已选的，不看关键字，写得不对的键跳过；没给键再按关键字搜
        if (keys is { Count: > 0 })
        {
            var ids = keys.Select(static k => Guid.TryParse(k, out var id) ? id : (Guid?)null).OfType<Guid>().ToList();
            spec = new Specification<SysExternalParty>(p => p.OwnerTenantId == owner && ids.Contains(p.Id));
        }
        else if (keyword is { Length: > 0 } term)
        {
            spec = new Specification<SysExternalParty>(p => p.OwnerTenantId == owner && (p.Code.Contains(term) || p.Name.Contains(term)));
        }
        else
        {
            spec = new Specification<SysExternalParty>(p => p.OwnerTenantId == owner);
        }

        var rows = await parties.ListAsync(EntityQuery.All<SysExternalParty>().Where(spec).Page(0, limit), cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(static p => (p.Id.ToString("D"), $"{p.Name} ({p.Code})"))];
    }
}

/// <summary>
/// 外部主体作为 Telegram 群绑定的主体类型
/// </summary>
/// <remarks>
/// 类型与数据范围维度同一编码 <see cref="ExternalAccounts.PartyDimension"/>，键是主体主键：给外部主体建的群绑定后，命令处理器拿到的就是这个主体
/// </remarks>
/// <param name="parties">主体仓储</param>
public sealed class ExternalPartyTelegramOwner(IRepository<SysExternalParty, Guid> parties) : ITelegramBindingOwner
{
    /// <inheritdoc />
    public string Kind => ExternalAccounts.PartyDimension;

    /// <inheritdoc />
    public string LabelKey => IdentityMessages.ExternalPartyDimensionLabel;

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<TelegramBindingOwnerOption>>> SearchAsync(TelegramBindingOwnerQuery query, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        var found = await ExternalPartyDimension.SearchPartiesAsync(parties, ExternalPartyService.OwnerOf(context), query.Keyword, query.Keys, query.Limit, context.CancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<TelegramBindingOwnerOption>>([.. found.Select(static p => new TelegramBindingOwnerOption(p.Key, p.Label))]);
    }
}
