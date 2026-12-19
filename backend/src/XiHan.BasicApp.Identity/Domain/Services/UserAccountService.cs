// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.Abstractions.UnitOfWork;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 账号域服务
/// </summary>
/// <remarks>
/// 作用域，用调用方的工作单元。按名找用户、取安全行、设密码（策略 + 历史 + 安全戳）、吊销会话。业务失败返回 <see cref="Result"/>
/// </remarks>
public sealed class UserAccountService
{
    private readonly IRepository<SysUser, Guid> _users;
    private readonly IRepository<SysUserSecurity, Guid> _securities;
    private readonly IRepository<SysUserSession, Guid> _sessions;
    private readonly IRepository<SysPasswordHistory, Guid> _histories;
    private readonly IIdGenerator<Guid> _ids;
    private readonly IdentityOptions _options;
    private readonly SessionGate _gate;
    private readonly TimeProvider _clock;
    private readonly IUserRoleResolver[] _roleResolvers;
    private readonly IRealtimePush? _push;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// 构造服务
    /// </summary>
    /// <param name="users">用户仓储</param>
    /// <param name="securities">账号安全仓储</param>
    /// <param name="sessions">会话仓储</param>
    /// <param name="histories">密码历史仓储</param>
    /// <param name="ids">标识生成器</param>
    /// <param name="options">身份配置</param>
    /// <param name="gate">会话门禁</param>
    /// <param name="clock">时间源</param>
    /// <param name="roleResolvers">用户角色的来源（Access 实现，没装即没有角色）</param>
    /// <param name="pushes">实时推送（Realtime 实现，没装即不推送）</param>
    /// <param name="unitOfWork">工作单元</param>
    public UserAccountService(
        IRepository<SysUser, Guid> users,
        IRepository<SysUserSecurity, Guid> securities,
        IRepository<SysUserSession, Guid> sessions,
        IRepository<SysPasswordHistory, Guid> histories,
        IIdGenerator<Guid> ids,
        IdentityOptions options,
        SessionGate gate,
        TimeProvider clock,
        IEnumerable<IUserRoleResolver> roleResolvers,
        IEnumerable<IRealtimePush> pushes,
        IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(roleResolvers);
        ArgumentNullException.ThrowIfNull(pushes);
        _roleResolvers = roleResolvers.ToArray();
        _push = pushes.FirstOrDefault();
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _securities = securities ?? throw new ArgumentNullException(nameof(securities));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _histories = histories ?? throw new ArgumentNullException(nameof(histories));
        _ids = ids ?? throw new ArgumentNullException(nameof(ids));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <summary>
    /// 按注册地租户与登录名找用户（不含已删除）
    /// </summary>
    /// <param name="homeTenantId">注册地租户</param>
    /// <param name="userName">登录名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>找到的用户；没有为无值</returns>
    public async Task<Maybe<SysUser>> FindByNameAsync(string homeTenantId, string userName, CancellationToken cancellationToken)
    {
        var rows = await _users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == homeTenantId && u.UserName == userName)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? Maybe.None<SysUser>() : Maybe.Some(rows[0]);
    }

    /// <summary>
    /// 一批登录名里在注册地租户已被占用的（不含已删除）
    /// </summary>
    /// <param name="homeTenantId">注册地租户</param>
    /// <param name="userNames">要核对的登录名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已被占用的登录名</returns>
    public async Task<IReadOnlySet<string>> TakenNamesAsync(string homeTenantId, IReadOnlyCollection<string> userNames, CancellationToken cancellationToken)
    {
        if (userNames.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var names = userNames.ToList();
        var rows = await _users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == homeTenantId && names.Contains(u.UserName))), cancellationToken).ConfigureAwait(false);
        return rows.Select(static u => u.UserName).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// 按注册地租户与联系方式找能用验证码登录的用户
    /// </summary>
    /// <remarks>
    /// 邮箱不分大小写；手机号要已验证。只取正常状态的，至多两个：调用方据此判断「恰好一个」
    /// </remarks>
    /// <param name="homeTenantId">注册地租户</param>
    /// <param name="channel">渠道</param>
    /// <param name="target">邮箱（已转小写）或手机号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>匹配的用户，至多两个</returns>
    public async Task<IReadOnlyList<SysUser>> FindByContactAsync(string homeTenantId, ContactChannel channel, string target, CancellationToken cancellationToken)
    {
        var active = UserStatus.Active;
        // 邮箱按小写比，不要求验证过；手机号只认已验证的
        var matches = channel == ContactChannel.Email
            ? new Specification<SysUser>(u => u.HomeTenantId == homeTenantId && u.Status == active && u.Email != null && SqlFunc.ToLower(u.Email) == target)
            : new Specification<SysUser>(u => u.HomeTenantId == homeTenantId && u.Status == active && u.PhoneVerified && u.PhoneNumber == target);
        // 多取一个就够调用方分清是恰好一个还是不止一个
        return await _users.ListAsync(EntityQuery.All<SysUser>().Where(matches).Page(0, 2), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 取用户的安全行
    /// </summary>
    /// <remarks>
    /// 没有即建一行空的（没有密码、不能登录）。只读调用里不建（框架拒绝只读工作单元里的写入）：
    /// 安全行在建用户、注册、种子与登录这些写入里建，只读调用读到缺行按缺省值给出一行不落库的
    /// </remarks>
    /// <param name="userId">用户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>安全行；新建时写入失败返回那个失败</returns>
    public async Task<Result<SysUserSecurity>> SecurityOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await _securities.ListAsync(EntityQuery.All<SysUserSecurity>().Where(new Specification<SysUserSecurity>(s => s.UserId == userId)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        if (rows.Count > 0)
        {
            return rows[0];
        }

        var security = new SysUserSecurity { Id = _ids.NewId(), UserId = userId, SecurityStamp = NewStamp() };
        // 只读调用里不能写库，给出这一行但不保存
        if (_unitOfWork.Options.IsReadOnly)
        {
            return security;
        }

        var added = await _securities.AddAsync(security, cancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : security;
    }

    /// <summary>
    /// 设置密码
    /// </summary>
    /// <remarks>
    /// 按系统参数的密码设置校验复杂度、与最近 N 个历史密码比对、写散列与安全戳、追加历史；<paramref name="mustChange"/> 为真时要求下次登录改密
    /// </remarks>
    /// <param name="security">账号安全</param>
    /// <param name="password">新密码</param>
    /// <param name="mustChange">是否要求下次登录改密</param>
    /// <param name="context">调用上下文</param>
    /// <param name="beforeWrite">校验都通过、第一次写入之前要做的事（如另起一次调用的跨侧通知）</param>
    /// <returns>密码不合策略、最近用过或写入失败时返回失败</returns>
    public async Task<Result> SetPasswordAsync(SysUserSecurity security, string password, bool mustChange, InvocationContext context, Func<Task>? beforeWrite = null)
    {
        ArgumentNullException.ThrowIfNull(security);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var configured = await PasswordSettings.ReadAsync(context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var settings))
        {
            return configured.Error!;
        }

        // 先过复杂度，再比历史
        var policy = PasswordPolicy.Validate(password, settings);
        if (policy.IsFailure)
        {
            return policy;
        }

        // 开了历史比对：最近几个密码和当前密码都不能再用
        if (settings.HistoryDepth > 0)
        {
            var recent = await _histories.ListAsync(
                EntityQuery.All<SysPasswordHistory>().Where(new Specification<SysPasswordHistory>(h => h.UserId == security.UserId)).OrderBy(static h => h.CreatedAt, descending: true).Page(0, settings.HistoryDepth),
                cancellationToken).ConfigureAwait(false);
            if (recent.Any(h => PasswordHasher.Verify(password, h.PasswordHash)) || PasswordHasher.Verify(password, security.PasswordHash))
            {
                return Error.Validation(IdentityErrors.PasswordReused, IdentityMessages.PasswordReused, MessageArguments.Of(("depth", settings.HistoryDepth)));
            }
        }

        // 校验都过了、还没写库，调用方要赶在写入之前做的事在这里做
        if (beforeWrite is not null)
        {
            await beforeWrite().ConfigureAwait(false);
        }

        // 换上新安全戳，其他会话与可信设备随之失效；失败计数与锁定一并清掉
        security.PasswordHash = PasswordHasher.Hash(password);
        security.PasswordChangedAt = _clock.GetUtcNow();
        security.SecurityStamp = NewStamp();
        security.MustChangePassword = mustChange;
        security.FailedAccessCount = 0;
        security.LockoutEndAt = null;
        var updated = await _securities.UpdateAsync(security, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated;
        }

        // 新密码记进历史，下次改密时参与比对
        return await _histories.AddAsync(new SysPasswordHistory { Id = _ids.NewId(), UserId = security.UserId, PasswordHash = security.PasswordHash }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 给一批刚建的用户设同一个初始密码
    /// </summary>
    /// <remarks>
    /// 建安全行并追加密码历史，调用方先用 <see cref="PasswordPolicy.CheckAsync"/> 过策略。散列只算一次、各行共用：同一个密码分别加盐，破解出一个也就知道了其余的，
    /// 分开算只会让导入慢上百倍（每次散列 60 万轮）
    /// </remarks>
    /// <param name="userIds">刚建的用户</param>
    /// <param name="password">初始密码（明文）</param>
    /// <param name="mustChange">是否要求下次登录改密</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一行写入失败就返回那个失败</returns>
    public async Task<Result> AddInitialPasswordsAsync(IReadOnlyList<Guid> userIds, string password, bool mustChange, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var hash = PasswordHasher.Hash(password);
        var now = _clock.GetUtcNow();
        var securities = userIds.Select(id => new SysUserSecurity { Id = _ids.NewId(), UserId = id, SecurityStamp = NewStamp(), PasswordHash = hash, PasswordChangedAt = now, MustChangePassword = mustChange }).ToList();
        foreach (var outcome in await _securities.AddRangeAsync(securities, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        // 初始密码也进历史，改密时照样参与比对
        var histories = userIds.Select(id => new SysPasswordHistory { Id = _ids.NewId(), UserId = id, PasswordHash = hash }).ToList();
        foreach (var outcome in await _histories.AddRangeAsync(histories, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 吊销用户的有效会话
    /// </summary>
    /// <remarks>
    /// 用于改密、重置、锁定、删除时。经 <see cref="RevokeAsync"/> 让门禁缓存失效并在提交后通知这些会话的客户端；<paramref name="except"/> 指定要保留的会话（本人改密时保留当前会话）
    /// </remarks>
    /// <param name="userId">用户 ID</param>
    /// <param name="reason">吊销原因（落库）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="except">要保留的会话；为空即全部吊销</param>
    /// <returns>写入失败返回失败；没有有效会话也算成功</returns>
    public async Task<Result> RevokeSessionsAsync(Guid userId, string reason, CancellationToken cancellationToken, Guid? except = null)
    {
        // 可空值类型的判空写 HasValue：SqlSugar 会把 `s.RevokedAt == null` 译成永假的 `revoked_at = null`；框架 bb663929（ADR-0035）起适配层已把 == null 改写成 HasValue，这里按改写后的形态直接写
        var active = await _sessions.ListAsync(EntityQuery.All<SysUserSession>().Where(new Specification<SysUserSession>(s => s.UserId == userId && !s.RevokedAt.HasValue)), cancellationToken).ConfigureAwait(false);
        if (except is { } keep)
        {
            active = active.Where(s => s.Id != keep).ToList();
        }

        return active.Count == 0 ? Result.Success() : await RevokeAsync(active, reason, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 安全戳换新之后结束旧会话
    /// </summary>
    /// <remarks>
    /// 戳对不上的会话门禁与续签本就不认，这里再经 <see cref="RevokeSessionsAsync"/> 吊销它们（记原因、推送下线），会话列表与之一致；
    /// <paramref name="keep"/> 是本人当前会话：改记新戳、照常可用。调用方先把新戳写进安全行
    /// </remarks>
    /// <param name="security">已换新戳的账号安全</param>
    /// <param name="reason">吊销原因（落库）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="keep">要保留的会话</param>
    /// <returns>写入失败返回失败</returns>
    public async Task<Result> EndStaleSessionsAsync(SysUserSecurity security, string reason, CancellationToken cancellationToken, Guid? keep = null)
    {
        ArgumentNullException.ThrowIfNull(security);
        // 先给要保留的会话换上新戳，不然它也会被门禁当成失效
        if (keep is { } id && (await _sessions.FindAsync(id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var current) && current.UserId == security.UserId)
        {
            current.SecurityStamp = security.SecurityStamp;
            var updated = await _sessions.UpdateAsync(current, cancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                return updated;
            }
        }

        return await RevokeSessionsAsync(security.UserId, reason, cancellationToken, keep).ConfigureAwait(false);
    }

    /// <summary>
    /// 账号此刻登录着的设备会话
    /// </summary>
    /// <remarks>
    /// 没吊销、没过期的会话，跨所有侧；模仿会话不算设备
    /// </remarks>
    /// <param name="userId">用户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>有效的设备会话，不分先后</returns>
    public async Task<IReadOnlyList<SysUserSession>> DevicesOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        return await _sessions.ListAsync(EntityQuery.All<SysUserSession>().Where(new Specification<SysUserSession>(s => s.UserId == userId && !s.RevokedAt.HasValue && !s.ImpersonatorUserId.HasValue && s.RefreshExpiresAt > now)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 新登录按登录策略要挤掉的会话
    /// </summary>
    /// <remarks>
    /// 不允许多端只留新会话，限了设备数就留新会话和最近的几个
    /// </remarks>
    /// <param name="security">账号安全</param>
    /// <param name="devices">新会话写入之前账号登录着的设备会话（<see cref="DevicesOfAsync"/>）</param>
    /// <returns>要吊销的会话；不限台数或没超过为空</returns>
    public static IReadOnlyList<SysUserSession> SurplusOf(SysUserSecurity security, IReadOnlyList<SysUserSession> devices)
    {
        ArgumentNullException.ThrowIfNull(security);
        ArgumentNullException.ThrowIfNull(devices);
        // 上限为 0 即不限；新会话自己占一个名额，旧会话按登录时间从近到远留下其余名额
        var limit = security.DenyMultiLogin ? 1 : security.MaxLoginDevices;
        return limit <= 0 ? [] : devices.OrderByDescending(static s => s.IssuedAt).Skip(limit - 1).ToList();
    }

    /// <summary>
    /// 按登录策略吊销挤掉的会话
    /// </summary>
    /// <remarks>
    /// 新会话写入之后调用；被挤掉的端收到 <see cref="RealtimeMethods.ForceLogout"/>，不带说明（客户端的缺省文案即「已在其他设备登录」）
    /// </remarks>
    /// <param name="surplus">要挤掉的会话（<see cref="SurplusOf"/>）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入失败返回失败；没有要挤掉的也算成功</returns>
    public async Task<Result> EnforceLoginPolicyAsync(IReadOnlyList<SysUserSession> surplus, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(surplus);
        return surplus.Count == 0 ? Result.Success() : await RevokeAsync(surplus, "login-policy", null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 吊销一批有效会话
    /// </summary>
    /// <remarks>
    /// 记吊销时间与原因、让门禁缓存失效；调用提交之后经实时连接推送 <see cref="RealtimeMethods.ForceLogout"/> 并断开这些会话的连接
    /// </remarks>
    /// <param name="sessions">要吊销的会话（调用方已核对过有效与可见）</param>
    /// <param name="reason">吊销原因（<c>revoked</c>、<c>locked</c> 等，落库）</param>
    /// <param name="message">给被下线用户看的说明；为空即客户端的缺省文案</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪个会话写入失败就返回那个失败</returns>
    public async Task<Result> RevokeAsync(IReadOnlyList<SysUserSession> sessions, string reason, string? message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var now = _clock.GetUtcNow();
        foreach (var session in sessions)
        {
            session.RevokedAt = now;
            session.RevokeReason = reason;
        }

        foreach (var outcome in await _sessions.UpdateRangeAsync(sessions, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        // 门禁缓存着旧判定，不让它失效，被吊销的令牌还能再用一会儿
        foreach (var session in sessions)
        {
            await _gate.InvalidateAsync(session.Id, cancellationToken).ConfigureAwait(false);
        }

        // 先推下线通知再断开连接，反过来对方就收不到了；没装实时推送则跳过
        if (_push is not null)
        {
            var ids = sessions.Select(static s => s.Id).ToList();
            await _push.SendAsync(RealtimeHubs.Notification, RealtimeAudience.Sessions(ids), RealtimeMethods.ForceLogout, new ForceLogoutPayload(message, ids), IdentityJsonContext.Default.ForceLogoutPayload, cancellationToken).ConfigureAwait(false);
            await _push.DisconnectAsync(ids, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 取用户在某个租户侧的角色 ID
    /// </summary>
    /// <remarks>
    /// 租户侧为 <see langword="null"/> 即平台。角色 ID 进入访问令牌的 <c>role</c> 声明；由 Access 包的 <see cref="IUserRoleResolver"/> 提供，没有实现即空
    /// </remarks>
    /// <param name="userId">用户 ID</param>
    /// <param name="tenantId">租户侧；平台为 <see langword="null"/></param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>去重后的角色 ID</returns>
    public async Task<IReadOnlyList<string>> RolesOfAsync(Guid userId, string? tenantId, CancellationToken cancellationToken)
    {
        // 没装 Access 就没有角色
        if (_roleResolvers.Length == 0)
        {
            return [];
        }

        var roles = new List<string>();
        foreach (var resolver in _roleResolvers)
        {
            roles.AddRange(await resolver.ResolveAsync(userId, tenantId, cancellationToken).ConfigureAwait(false));
        }

        return roles.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// 新安全戳
    /// </summary>
    /// <returns>随机串，每次都不同</returns>
    public static string NewStamp() => Guid.NewGuid().ToString("N");
}
