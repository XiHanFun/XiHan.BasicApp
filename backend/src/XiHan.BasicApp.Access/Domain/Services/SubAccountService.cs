// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Operations.SubAccounts;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 主账号管理子账号
/// </summary>
/// <remarks>
/// 外部主体从登录令牌里取，请求里不收：主账号只动得了自己主体下、除自己以外的账号，别的一律按不存在回答
/// 建账号、重置与停用走 Identity 的 <see cref="UserAdministrationService"/>，与用户管理是同一份规则
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="securities">账号安全仓储</param>
/// <param name="parties">外部主体目录</param>
/// <param name="administration">替别人管理账号</param>
/// <param name="accounts">账号域服务</param>
/// <param name="allowLists">登录 IP 白名单</param>
/// <param name="permissions">给子账号勾权限</param>
/// <param name="dataScopes">用户级数据范围</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时间源（事件的发生时间）</param>
public sealed class SubAccountService(
    IRepository<SysUser, Guid> users,
    IRepository<SysUserSecurity, Guid> securities,
    IExternalPartyDirectory parties,
    UserAdministrationService administration,
    UserAccountService accounts,
    LoginIpAllowListService allowLists,
    SubAccountPermissionService permissions,
    UserDataScopeService dataScopes,
    IIdGenerator<Guid> ids,
    TimeProvider clock)
{
    /// <summary>
    /// 当前主账号的外部主体
    /// </summary>
    /// <remarks>
    /// 权限判定已经只放行主账号，这里再核对一次：之后动哪些账号全看这个主体
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>外部主体；调用方不是主账号为 <c>ACCESS_DENIED_013</c></returns>
    public async Task<Result<ExternalPartyInfo>> PartyAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var security = context.GetSecurity();
        return ExternalAccounts.PartyOf(security).TryGetValue(out var partyId)
            && await parties.FindAsync(partyId, context.CancellationToken).ConfigureAwait(false) is { IsActive: true } party
            && SubAccountLimits.IsMaster(security, party)
                ? party
                : Error.Denied(AccessErrors.SubAccountMasterOnly, AccessMessages.SubAccountMasterOnly);
    }

    /// <summary>
    /// 取一个子账号与它的权限
    /// </summary>
    /// <param name="id">子账号的用户 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>子账号；不是本主体下的按不存在回答</returns>
    public async Task<Result<SubAccountDetailResponse>> GetAsync(Guid id, InvocationContext context)
    {
        var located = await LocateAsync(id, context).ConfigureAwait(false);
        if (!located.TryGetValue(out var target))
        {
            return located.Error!;
        }

        var grantable = await permissions.GrantableAsync(target.Party, context).ConfigureAwait(false);
        if (!grantable.TryGetValue(out var range))
        {
            return grantable.Error!;
        }

        var viewed = await permissions.ViewAsync(target.User.Id, target.Party.OwnerTenantId, range, context.CancellationToken).ConfigureAwait(false);
        if (!viewed.TryGetValue(out var view))
        {
            return viewed.Error!;
        }

        var account = await ResponseOfAsync(target.User, context).ConfigureAwait(false);
        return account.Map(found => new SubAccountDetailResponse(found, view.Granted, view.Inherited, view.Denied));
    }

    /// <summary>
    /// 新建子账号
    /// </summary>
    /// <remarks>
    /// 建账号、设初始密码与登录 IP 白名单、收窄数据范围、授予权限在同一个事务里，哪一步不成就整个不成立
    /// </remarks>
    /// <param name="request">请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>新子账号；到了上限、登录名被占用、密码不合策略或勾了给不了的权限为失败</returns>
    public async Task<Result<SubAccountResponse>> CreateAsync(CreateSubAccountRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        var located = await PartyAsync(context).ConfigureAwait(false);
        if (!located.TryGetValue(out var party))
        {
            return located.Error!;
        }

        var room = await EnsureRoomAsync(party, context).ConfigureAwait(false);
        if (room.IsFailure)
        {
            return room.Error!;
        }

        // 能勾的范围要在写库之前取：主账号的授予读的是已提交的数据
        var grantable = await permissions.GrantableAsync(party, context).ConfigureAwait(false);
        if (!grantable.TryGetValue(out var range))
        {
            return grantable.Error!;
        }

        // 一建就挂在主体下：外部账号的收窄从第一次登录起就有
        var user = new SysUser
        {
            Id = ids.NewId(),
            UserName = request.UserName.Trim(),
            DisplayName = request.DisplayName.Trim(),
            HomeTenantId = party.OwnerTenantId,
            ExternalPartyId = party.Id,
            Status = UserStatus.Active,
            Remark = Texts.Trimmed(request.Remark),
        };
        var created = await administration.CreateAsync(user, request.Password, context).ConfigureAwait(false);
        if (!created.TryGetValue(out var security))
        {
            return created.Error!;
        }

        // 刚建的账号没有会话，名单写上就行
        var allowList = await SaveAllowListAsync(security, request.LoginIpAllowList, context).ConfigureAwait(false);
        if (allowList.IsFailure)
        {
            return allowList.Error!;
        }

        // 子账号固定只看本人：写成用户级设置，之后挂上角色也不放宽；平台一侧没有用户级数据范围
        if (!TenantIds.IsPlatform(party.OwnerTenantId))
        {
            var scoped = await dataScopes.SetAsync(party.OwnerTenantId, user.Id, DataScope.SelfOnly, [], context.CancellationToken).ConfigureAwait(false);
            if (scoped.IsFailure)
            {
                return scoped.Error!;
            }
        }

        var granted = await permissions.GrantInitialAsync(user, request.Permissions, range, context).ConfigureAwait(false);
        return granted.IsFailure ? granted.Error! : SubAccountResponse.From(user, security);
    }

    /// <summary>
    /// 修改子账号的姓名、备注、权限与登录 IP 白名单
    /// </summary>
    /// <param name="request">请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>改后的子账号；勾了给不了的权限、名单写法不对或不是本主体下的账号为失败</returns>
    public async Task<Result<SubAccountResponse>> UpdateAsync(UpdateSubAccountRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        var located = await LocateAsync(request.Id, context).ConfigureAwait(false);
        if (!located.TryGetValue(out var target))
        {
            return located.Error!;
        }

        var grantable = await permissions.GrantableAsync(target.Party, context).ConfigureAwait(false);
        if (!grantable.TryGetValue(out var range))
        {
            return grantable.Error!;
        }

        // 权限先写：它要读子账号现在的授予，读的是已提交的数据
        var user = target.User;
        var saved = await permissions.SaveAsync(user, request.Permissions, range, context).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            return saved.Error!;
        }

        user.DisplayName = request.DisplayName.Trim();
        user.Remark = Texts.Trimmed(request.Remark);
        var updated = await users.UpdateAsync(user, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        var securityResult = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        if (!securityResult.TryGetValue(out var security))
        {
            return securityResult.Error!;
        }

        // 名单变了立即生效：登录地址不在新名单里的会话当场下线
        var allowList = await SaveAllowListAsync(security, request.LoginIpAllowList, context).ConfigureAwait(false);
        if (!allowList.TryGetValue(out var changed))
        {
            return allowList.Error!;
        }

        if (changed)
        {
            var enforced = await allowLists.EnforceAsync(security, context).ConfigureAwait(false);
            if (enforced.IsFailure)
            {
                return enforced.Error!;
            }
        }

        return SubAccountResponse.From(user, security);
    }

    /// <summary>
    /// 启用或停用子账号
    /// </summary>
    /// <remarks>
    /// 停用即下线全部会话、取消可信设备并通知本人。管理员锁定的两样都不行：先停用再启用就等于替管理员解了锁
    /// </remarks>
    /// <param name="id">子账号的用户 ID</param>
    /// <param name="isEnabled">启用为真，停用为假</param>
    /// <param name="context">调用上下文</param>
    /// <returns>改后的子账号；本来就是这个状态的直接成功，被锁定的为 <c>ACCESS_CONFLICT_023</c></returns>
    public async Task<Result<SubAccountResponse>> SetStatusAsync(Guid id, bool isEnabled, InvocationContext context)
    {
        var located = await LocateAsync(id, context).ConfigureAwait(false);
        if (!located.TryGetValue(out var target))
        {
            return located.Error!;
        }

        var user = target.User;
        if (user.Status == UserStatus.Locked)
        {
            return Error.Conflict(AccessErrors.SubAccountLocked, AccessMessages.SubAccountLocked, MessageArguments.Of(("name", user.UserName)));
        }

        if (isEnabled && user.Status == UserStatus.Disabled)
        {
            // 停用 → 正常
            user.ChangeStatus(UserStatus.Active, clock.GetUtcNow());
            var enabled = await users.UpdateAsync(user, context.CancellationToken).ConfigureAwait(false);
            if (enabled.IsFailure)
            {
                return enabled.Error!;
            }
        }
        else if (!isEnabled && user.Status == UserStatus.Active)
        {
            // 正常 → 停用
            var disabled = Single(await administration.DisableAsync([user], context).ConfigureAwait(false));
            if (disabled.IsFailure)
            {
                return disabled.Error!;
            }
        }

        return await ResponseOfAsync(user, context).ConfigureAwait(false);
    }

    /// <summary>
    /// 重置子账号的密码
    /// </summary>
    /// <param name="id">子账号的用户 ID</param>
    /// <param name="newPassword">新密码</param>
    /// <param name="context">调用上下文</param>
    /// <returns>子账号；密码不合策略或不是本主体下的账号为失败</returns>
    public async Task<Result<SubAccountResponse>> ResetPasswordAsync(Guid id, string newPassword, InvocationContext context)
    {
        var located = await LocateAsync(id, context).ConfigureAwait(false);
        if (!located.TryGetValue(out var target))
        {
            return located.Error!;
        }

        var reset = await administration.ResetPasswordAsync(target.User, newPassword, context).ConfigureAwait(false);
        return reset.IsFailure ? reset.Error! : await ResponseOfAsync(target.User, context).ConfigureAwait(false);
    }

    /// <summary>
    /// 重置子账号的双因素
    /// </summary>
    /// <param name="id">子账号的用户 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>子账号；不是本主体下的账号为失败</returns>
    public async Task<Result<SubAccountResponse>> ResetTwoFactorAsync(Guid id, InvocationContext context)
    {
        var located = await LocateAsync(id, context).ConfigureAwait(false);
        if (!located.TryGetValue(out var target))
        {
            return located.Error!;
        }

        var reset = Single(await administration.ResetTwoFactorAsync([target.User], context).ConfigureAwait(false));
        return reset.IsFailure ? reset.Error! : await ResponseOfAsync(target.User, context).ConfigureAwait(false);
    }

    /// <summary>
    /// 找到本主体下的一个子账号
    /// </summary>
    /// <param name="id">子账号的用户 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>主体与账号；不存在、是主账号自己或挂在别的主体下，都是 <c>ACCESS_NOTFOUND_015</c></returns>
    private async Task<Result<(ExternalPartyInfo Party, SysUser User)>> LocateAsync(Guid id, InvocationContext context)
    {
        var located = await PartyAsync(context).ConfigureAwait(false);
        if (!located.TryGetValue(out var party))
        {
            return located.Error!;
        }

        return (await users.FindAsync(id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user) && user.ExternalPartyId == party.Id && user.Id != party.MasterUserId
            ? (party, user)
            : Error.NotFound(AccessErrors.SubAccountNotFound, AccessMessages.SubAccountNotFound, MessageArguments.Of(("id", id)));
    }

    /// <summary>
    /// 核对主体还能不能再开一个子账号
    /// </summary>
    /// <param name="party">外部主体</param>
    /// <param name="context">调用上下文</param>
    /// <returns>到了上限为 <c>ACCESS_CONFLICT_021</c>，参数写错为 <c>ACCESS_VALIDATION_067</c></returns>
    private async Task<Result> EnsureRoomAsync(ExternalPartyInfo party, InvocationContext context)
    {
        var configured = await SubAccountSettings.ReadAsync(context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var settings))
        {
            return configured.Error!;
        }

        // 停用的也占名额，主账号自己不占
        var partyId = party.Id;
        var masterId = party.MasterUserId;
        var count = await users.CountAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.ExternalPartyId == partyId && u.Id != masterId)), context.CancellationToken).ConfigureAwait(false);
        return count < settings.MaxPerParty
            ? Result.Success()
            : Error.Conflict(AccessErrors.SubAccountLimitReached, AccessMessages.SubAccountLimitReached, MessageArguments.Of(("max", settings.MaxPerParty)));
    }

    /// <summary>
    /// 把登录 IP 白名单存到账号安全上
    /// </summary>
    /// <param name="security">子账号的账号安全</param>
    /// <param name="ipAllowList">各条，为空即不限</param>
    /// <param name="context">调用上下文</param>
    /// <returns>名单有没有变；写法不对、条数超过或写入失败为失败</returns>
    private async Task<Result<bool>> SaveAllowListAsync(SysUserSecurity security, IReadOnlyList<string>? ipAllowList, InvocationContext context)
    {
        var applied = LoginIpAllowListService.Apply(security, ipAllowList, context);
        if (!applied.TryGetValue(out var changed) || !changed)
        {
            return applied;
        }

        var updated = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : applied;
    }

    /// <summary>
    /// 组装子账号的回答
    /// </summary>
    /// <param name="user">子账号</param>
    /// <param name="context">调用上下文</param>
    /// <returns>子账号；账号安全读不到为失败</returns>
    private async Task<Result<SubAccountResponse>> ResponseOfAsync(SysUser user, InvocationContext context)
    {
        var security = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        return security.Map(found => SubAccountResponse.From(user, found));
    }

    /// <summary>
    /// 把只有一项的逐项结果并成一个
    /// </summary>
    /// <param name="outcomes">一项的批量结果</param>
    /// <returns>整体失败或这一项失败为失败</returns>
    private static Result Single(Result<IReadOnlyList<Result>> outcomes)
        => outcomes.TryGetValue(out var items) ? items[0] : outcomes.Error!;
}
