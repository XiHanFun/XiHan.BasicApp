// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Identity.Queries;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 账号的登录 IP 白名单
/// </summary>
/// <remarks>
/// 名单按账号存在 <see cref="SysUserSecurity.LoginIpAllowList"/>，写法同开放接口的白名单（<see cref="ApiIpAllowList"/>），为空即不限
/// 登录与切换租户由 <see cref="LoginIpGuard"/> 核对，续签由 <c>auth.refresh</c> 核对，每次请求由 <see cref="SessionGate"/> 核对，都走这里的 <see cref="Check"/>
/// 配置 <see cref="IdentityOptions.LoginIpAllowListEnabled"/> 关掉时照常能改名单，只是不核对
/// </remarks>
/// <param name="sessions">会话仓储</param>
/// <param name="accounts">账号域服务（吊销会话）</param>
/// <param name="gate">会话门禁（名单缓存在它的判定里）</param>
/// <param name="options">身份配置</param>
/// <param name="clock">时间源</param>
public sealed class LoginIpAllowListService(IRepository<SysUserSession, Guid> sessions, UserAccountService accounts, SessionGate gate, IdentityOptions options, TimeProvider clock)
{
    /// <summary>
    /// 改名单时吊销会话记的原因
    /// </summary>
    public const string RevokeReason = "login-ip-allow-list";

    /// <summary>
    /// 账号设的名单
    /// </summary>
    /// <param name="security">账号安全</param>
    /// <returns>各条；没设为空列表</returns>
    public static IReadOnlyList<string> EntriesOf(SysUserSecurity? security) => ApiIpAllowList.Split(security?.LoginIpAllowList);

    /// <summary>
    /// 此刻要核对的名单
    /// </summary>
    /// <param name="security">账号安全</param>
    /// <param name="options">身份配置</param>
    /// <returns>各条；没设或运维关掉了核对为空列表</returns>
    public static IReadOnlyList<string> EffectiveOf(SysUserSecurity? security, IdentityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.LoginIpAllowListEnabled ? EntriesOf(security) : [];
    }

    /// <summary>
    /// 核对这次调用的来源地址
    /// </summary>
    /// <param name="entries">要核对的名单（<see cref="EffectiveOf"/>）</param>
    /// <param name="context">调用上下文</param>
    /// <returns>在名单里或没有名单为成功，否则 <c>IDENTITY_DENIED_030</c>（参数 <c>ip</c>）</returns>
    public static Result Check(IReadOnlyList<string> entries, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(context);
        var address = SessionClient.AddressOf(context);
        // 命令行、消息派发这类调用没有网络对端，不受名单约束；有对端却认不出地址的照样拒绝
        return entries.Count == 0 || !context.FindOrigin().HasValue || ApiIpAllowList.Allows(entries, address)
            ? Result.Success()
            : Error.Denied(IdentityErrors.LoginIpNotAllowed, IdentityMessages.LoginIpNotAllowed, MessageArguments.Of(("ip", address ?? "-")));
    }

    /// <summary>
    /// 规整一份名单
    /// </summary>
    /// <param name="ipAllowList">各条，为空即不限</param>
    /// <returns>去空去重后的各条；写法不对为 <c>IDENTITY_VALIDATION_013</c>，超过条数为 <c>IDENTITY_VALIDATION_014</c></returns>
    public static Result<IReadOnlyList<string>> Normalize(IReadOnlyList<string>? ipAllowList)
    {
        if (!ApiIpAllowList.TryNormalize(string.Join('\n', ipAllowList ?? []), out var entries, out var invalid))
        {
            return Error.Validation(IdentityErrors.ApiIpAllowListInvalid, IdentityMessages.ApiIpAllowListInvalid, MessageArguments.Of(("value", invalid)));
        }

        return entries.Count > ApiIpAllowList.MaxEntries
            ? Error.Validation(IdentityErrors.ApiIpAllowListTooLong, IdentityMessages.ApiIpAllowListTooLong, MessageArguments.Of(("max", ApiIpAllowList.MaxEntries)))
            : Result.Success(entries);
    }

    /// <summary>
    /// 把名单写到账号安全上
    /// </summary>
    /// <remarks>
    /// 不在这里保存，由调用方连同账号安全一起更新，存好之后名单有变的再调 <see cref="EnforceAsync"/>
    /// </remarks>
    /// <param name="security">账号安全，名单就地写上</param>
    /// <param name="ipAllowList">各条，为空即不限</param>
    /// <param name="context">调用上下文（是不是给自己设、当前地址）</param>
    /// <returns>名单有没有变；写法不对、条数超过，或给自己设时不含当前地址（<c>IDENTITY_VALIDATION_034</c>）为失败</returns>
    public static Result<bool> Apply(SysUserSecurity security, IReadOnlyList<string>? ipAllowList, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(security);
        ArgumentNullException.ThrowIfNull(context);
        var normalized = Normalize(ipAllowList);
        if (!normalized.TryGetValue(out var entries))
        {
            return normalized.Error!;
        }

        // 给自己设的名单要含当前地址，不然一保存自己就进不来。运维关掉了核对时也一样，免得重新打开时锁在外面
        if (Guid.TryParse(context.GetSecurity().Principal.Id, out var callerId) && callerId == security.UserId && Check(entries, context).IsFailure)
        {
            return Error.Validation(IdentityErrors.LoginIpCurrentExcluded, IdentityMessages.LoginIpCurrentExcluded, MessageArguments.Of(("ip", SessionClient.AddressOf(context) ?? "-")));
        }

        var value = entries.Count == 0 ? null : string.Join('\n', entries);
        var changed = !string.Equals(value, security.LoginIpAllowList, StringComparison.Ordinal);
        security.LoginIpAllowList = value;
        return changed;
    }

    /// <summary>
    /// 改过名单之后让它立即生效
    /// </summary>
    /// <remarks>
    /// 登录地址不在新名单里的会话当场下线，连同这个账号发起的模仿会话；别人模仿它开的会话看发起人的名单，不动
    /// 留下的会话清掉门禁缓存，里面还是旧名单
    /// </remarks>
    /// <param name="security">已保存的账号安全</param>
    /// <param name="context">调用上下文（当前会话）</param>
    /// <returns>哪个会话写入失败就返回那个失败</returns>
    public async Task<Result> EnforceAsync(SysUserSecurity security, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(security);
        ArgumentNullException.ThrowIfNull(context);
        var now = clock.GetUtcNow();
        var userId = security.UserId;
        var rows = await sessions.ListAsync(EntityQuery.All<SysUserSession>().Where(new Specification<SysUserSession>(s => ((s.UserId == userId && !s.ImpersonatorUserId.HasValue) || s.ImpersonatorUserId == userId) && !s.RevokedAt.HasValue && s.RefreshExpiresAt > now)), context.CancellationToken).ConfigureAwait(false);
        // 当前会话的登录地址可能是旧的，保存前已按当前地址核对过，留着
        var current = SessionQueries.CurrentSessionOf(context);
        var entries = EffectiveOf(security, options);
        var outside = rows.Where(s => s.Id != current && !ApiIpAllowList.Allows(entries, s.IpAddress)).ToList();
        if (outside.Count > 0)
        {
            var revoked = await accounts.RevokeAsync(outside, RevokeReason, IdentityMessages.LoginIpSessionRevoked.L(), context.CancellationToken).ConfigureAwait(false);
            if (revoked.IsFailure)
            {
                return revoked;
            }
        }

        foreach (var session in rows.Except(outside))
        {
            await gate.InvalidateAsync(session.Id, context.CancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }
}
