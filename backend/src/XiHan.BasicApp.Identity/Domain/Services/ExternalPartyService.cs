// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 外部主体与它的账号
/// </summary>
/// <remarks>
/// 主体只在所属一侧可见；账号只能挂本侧注册的、不是系统账号、也没挂在别的主体下的用户
/// 挂入或移出都会吊销这个账号的会话：账号种类写在令牌里，换了种类要重新登录
/// </remarks>
/// <param name="parties">主体仓储</param>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号服务</param>
/// <param name="categories">登记了的类别</param>
public sealed class ExternalPartyService(IRepository<SysExternalParty, Guid> parties, IRepository<SysUser, Guid> users, UserAccountService accounts, IEnumerable<ExternalCategory> categories)
{
    /// <summary>
    /// 吊销会话时记的原因
    /// </summary>
    public const string RevokeReason = "external-party-changed";

    /// <summary>
    /// 登记了的类别：编码合法且不重复，按编码排序
    /// </summary>
    public IReadOnlyList<ExternalCategory> Categories { get; } = [.. categories
        .Where(static c => ExternalAccounts.IsValidCategory(c.Code))
        .GroupBy(static c => c.Code, StringComparer.Ordinal)
        .Where(static g => g.Count() == 1)
        .Select(static g => g.First())
        .OrderBy(static c => c.Code, StringComparer.Ordinal)];

    /// <summary>
    /// 当前调用所在的一侧
    /// </summary>
    public static string OwnerOf(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.GetSecurity().Tenant?.Id ?? TenantIds.Platform;
    }

    /// <summary>
    /// 类别是否登记过
    /// </summary>
    public Result CheckCategory(string category)
        => Categories.Any(c => string.Equals(c.Code, category, StringComparison.Ordinal))
            ? Result.Success()
            : Error.Validation(IdentityErrors.ExternalCategoryUnknown, IdentityMessages.ExternalCategoryUnknown, MessageArguments.Of(("category", category)));

    /// <summary>
    /// 本侧的一个主体
    /// </summary>
    public async Task<Maybe<SysExternalParty>> FindAsync(Guid id, string owner, CancellationToken cancellationToken)
        => (await parties.FindAsync(id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var party) && string.Equals(party.OwnerTenantId, owner, StringComparison.Ordinal)
            ? Maybe.Some(party)
            : Maybe.None<SysExternalParty>();

    /// <summary>
    /// 主体不存在的错误
    /// </summary>
    public static Error NotFound(Guid id) => Error.NotFound(IdentityErrors.ExternalPartyNotFound, IdentityMessages.ExternalPartyNotFound, MessageArguments.Of(("id", id)));

    /// <summary>
    /// 主体下的账号
    /// </summary>
    public ValueTask<IReadOnlyList<SysUser>> AccountsAsync(Guid partyId, CancellationToken cancellationToken)
        => users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.ExternalPartyId == partyId)), cancellationToken);

    /// <summary>
    /// 往主体挂入账号
    /// </summary>
    /// <remarks>
    /// 逐项判定；主体还没有主账号时第一个挂入的成为主账号
    /// </remarks>
    public async Task<Result<BatchResult>> AttachAsync(SysExternalParty party, IReadOnlyList<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(party);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var userId in userIds.Distinct())
        {
            if (!(await users.FindAsync(userId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var user) || !string.Equals(user.HomeTenantId, party.OwnerTenantId, StringComparison.Ordinal))
            {
                failed.Add(new BatchFailure(userId, IdentityErrors.UserNotFound, IdentityMessages.UserNotFound.L(("id", userId))));
                continue;
            }

            if (user.ExternalPartyId == party.Id)
            {
                succeeded.Add(userId);
                continue;
            }

            if (user.IsSystemAccount || user.ExternalPartyId is not null)
            {
                failed.Add(new BatchFailure(userId, IdentityErrors.ExternalAccountUnavailable, IdentityMessages.ExternalAccountUnavailable.L(("userName", user.UserName))));
                continue;
            }

            user.ExternalPartyId = party.Id;
            var outcome = await ChangeAsync(user, cancellationToken).ConfigureAwait(false);
            if (outcome.IsFailure)
            {
                failed.Add(BatchFailure.From(userId, outcome.Error!));
                continue;
            }

            succeeded.Add(userId);
            party.MasterUserId ??= userId;
        }

        var saved = await parties.UpdateAsync(party, cancellationToken).ConfigureAwait(false);
        return saved.IsFailure ? saved.Error! : new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 从主体移出账号
    /// </summary>
    /// <remarks>
    /// 移出的账号回到员工；移出主账号即主体暂时没有主账号
    /// </remarks>
    public async Task<Result<BatchResult>> DetachAsync(SysExternalParty party, IReadOnlyList<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(party);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var userId in userIds.Distinct())
        {
            if (!(await users.FindAsync(userId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var user) || user.ExternalPartyId != party.Id)
            {
                failed.Add(new BatchFailure(userId, IdentityErrors.UserNotFound, IdentityMessages.UserNotFound.L(("id", userId))));
                continue;
            }

            user.ExternalPartyId = null;
            var outcome = await ChangeAsync(user, cancellationToken).ConfigureAwait(false);
            if (outcome.IsFailure)
            {
                failed.Add(BatchFailure.From(userId, outcome.Error!));
                continue;
            }

            succeeded.Add(userId);
            if (party.MasterUserId == userId)
            {
                party.MasterUserId = null;
            }
        }

        var saved = await parties.UpdateAsync(party, cancellationToken).ConfigureAwait(false);
        return saved.IsFailure ? saved.Error! : new BatchResult(succeeded, failed);
    }

    private async Task<Result> ChangeAsync(SysUser user, CancellationToken cancellationToken)
    {
        var updated = await users.UpdateAsync(user, cancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated : await accounts.RevokeSessionsAsync(user.Id, RevokeReason, cancellationToken).ConfigureAwait(false);
    }
}
