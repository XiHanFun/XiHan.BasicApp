// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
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
/// <param name="categories">外部主体的类别</param>
public sealed class ExternalPartyService(IRepository<SysExternalParty, Guid> parties, IRepository<SysUser, Guid> users, UserAccountService accounts, ExternalCategories categories)
{
    /// <summary>
    /// 吊销会话时记的原因
    /// </summary>
    public const string RevokeReason = "external-party-changed";

    /// <summary>
    /// 当前调用所在的一侧
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>租户主体是本租户，平台主体是 <c>platform</c></returns>
    public static string OwnerOf(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.GetSecurity().Tenant?.Id ?? TenantIds.Platform;
    }

    /// <summary>
    /// 类别能否选给主体
    /// </summary>
    /// <remarks>
    /// 要在类别字典里且没停用；修改时沿用原来的类别不核对，类别停用后主体照常能改别的字段
    /// </remarks>
    /// <param name="category">要选的类别</param>
    /// <param name="current">主体原来的类别，新建时为 <see langword="null"/></param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>能选为成功，不在字典里或已停用是 <see cref="IdentityErrors.ExternalCategoryUnknown"/></returns>
    public async Task<Result> CheckCategoryAsync(string category, string? current, CancellationToken cancellationToken)
    {
        // 没换类别就不核对，哪怕它后来停用了
        if (string.Equals(category, current, StringComparison.Ordinal))
        {
            return Result.Success();
        }

        return await categories.FindAsync(category, cancellationToken).ConfigureAwait(false) is { Disabled: false }
            ? Result.Success()
            : Error.Validation(IdentityErrors.ExternalCategoryUnknown, IdentityMessages.ExternalCategoryUnknown, MessageArguments.Of(("category", category)));
    }

    /// <summary>
    /// 本侧的一个主体
    /// </summary>
    /// <param name="id">主体</param>
    /// <param name="owner">调用所在的一侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>主体，不存在或属于别的一侧时为空</returns>
    public async Task<Maybe<SysExternalParty>> FindAsync(Guid id, string owner, CancellationToken cancellationToken)
        => (await parties.FindAsync(id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var party) && string.Equals(party.OwnerTenantId, owner, StringComparison.Ordinal)
            ? Maybe.Some(party)
            : Maybe.None<SysExternalParty>();

    /// <summary>
    /// 主体不存在的错误
    /// </summary>
    /// <param name="id">主体</param>
    /// <returns>错误</returns>
    public static Error NotFound(Guid id) => Error.NotFound(IdentityErrors.ExternalPartyNotFound, IdentityMessages.ExternalPartyNotFound, MessageArguments.Of(("id", id)));

    /// <summary>
    /// 主体下的账号
    /// </summary>
    /// <param name="partyId">主体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>账号，一个也没有为空列表</returns>
    public ValueTask<IReadOnlyList<SysUser>> AccountsAsync(Guid partyId, CancellationToken cancellationToken)
        => users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.ExternalPartyId == partyId)), cancellationToken);

    /// <summary>
    /// 往主体挂入账号
    /// </summary>
    /// <remarks>
    /// 逐项判定；主体还没有主账号时第一个挂入的成为主账号
    /// </remarks>
    /// <param name="party">主体，主账号可能在这里定下</param>
    /// <param name="userIds">要挂入的用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>逐项结果，主体没保存成即整个失败</returns>
    public async Task<Result<BatchResult>> AttachAsync(SysExternalParty party, IReadOnlyList<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(party);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var userId in userIds.Distinct())
        {
            // 别侧注册的账号当作不存在
            if (!(await users.FindAsync(userId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var user) || !string.Equals(user.HomeTenantId, party.OwnerTenantId, StringComparison.Ordinal))
            {
                failed.Add(new BatchFailure(userId, IdentityErrors.UserNotFound, IdentityMessages.UserNotFound.L(("id", userId))));
                continue;
            }

            // 已经在这个主体下：算成功，不再吊销一次会话
            if (user.ExternalPartyId == party.Id)
            {
                succeeded.Add(userId);
                continue;
            }

            // 系统账号不能变成外部账号；挂在别的主体下的要先移出来
            if (user.IsSystemAccount || user.ExternalPartyId is not null)
            {
                failed.Add(new BatchFailure(userId, IdentityErrors.ExternalAccountUnavailable, IdentityMessages.ExternalAccountUnavailable.L(("userName", user.UserName))));
                continue;
            }

            // 挂入即换了账号种类，会话随之吊销，要重新登录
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

        // 主账号可能在上面定下，最后一起保存
        var saved = await parties.UpdateAsync(party, cancellationToken).ConfigureAwait(false);
        return saved.IsFailure ? saved.Error! : new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 从主体移出账号
    /// </summary>
    /// <remarks>
    /// 移出的账号回到员工；移出主账号即主体暂时没有主账号
    /// </remarks>
    /// <param name="party">主体，移出的是主账号时清掉它的主账号</param>
    /// <param name="userIds">要移出的用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>逐项结果，主体没保存成即整个失败</returns>
    public async Task<Result<BatchResult>> DetachAsync(SysExternalParty party, IReadOnlyList<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(party);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var userId in userIds.Distinct())
        {
            // 只能移出挂在这个主体下的，别的当作不存在
            if (!(await users.FindAsync(userId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var user) || user.ExternalPartyId != party.Id)
            {
                failed.Add(new BatchFailure(userId, IdentityErrors.UserNotFound, IdentityMessages.UserNotFound.L(("id", userId))));
                continue;
            }

            // 移出即回到员工，会话随之吊销，要重新登录
            user.ExternalPartyId = null;
            var outcome = await ChangeAsync(user, cancellationToken).ConfigureAwait(false);
            if (outcome.IsFailure)
            {
                failed.Add(BatchFailure.From(userId, outcome.Error!));
                continue;
            }

            succeeded.Add(userId);
            // 移出的正好是主账号，先空着，等下一个挂入的补上
            if (party.MasterUserId == userId)
            {
                party.MasterUserId = null;
            }
        }

        var saved = await parties.UpdateAsync(party, cancellationToken).ConfigureAwait(false);
        return saved.IsFailure ? saved.Error! : new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 保存账号并吊销它的全部会话
    /// </summary>
    /// <remarks>
    /// 账号种类写在令牌里，重新登录后才换成新的
    /// </remarks>
    /// <param name="user">改过所属主体的账号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>保存或吊销失败就返回那个失败</returns>
    private async Task<Result> ChangeAsync(SysUser user, CancellationToken cancellationToken)
    {
        var updated = await users.UpdateAsync(user, cancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated : await accounts.RevokeSessionsAsync(user.Id, RevokeReason, cancellationToken).ConfigureAwait(false);
    }
}
