// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 判断账号是否被要求开启双因素
/// </summary>
/// <remarks>
/// 作用域服务。系统参数 <see cref="TwoFactorPolicy.ConfigKey"/> 的全员要求，或账号在这一侧生效的角色里有要求开启双因素的（<see cref="ITwoFactorRequirement"/>，Access 实现），有一个即算要求
/// </remarks>
/// <param name="accounts">账号域服务（取这一侧的角色）</param>
/// <param name="requirements">角色上的要求</param>
/// <param name="users">用户仓储（判断是否外部账号）</param>
/// <param name="parties">外部主体目录（取类别）</param>
public sealed class TwoFactorEnforcement(UserAccountService accounts, IEnumerable<ITwoFactorRequirement> requirements, IRepository<SysUser, Guid> users, IExternalPartyDirectory parties)
{
    private readonly ITwoFactorRequirement[] _requirements = [.. requirements];

    /// <summary>
    /// 账号在 <paramref name="tenantId"/> 一侧是否被要求开启双因素
    /// </summary>
    /// <param name="userId">用户 ID</param>
    /// <param name="tenantId">登录进入的租户，平台为 <see langword="null"/></param>
    /// <param name="roles">已经取到的这一侧的角色 ID；为空即现取</param>
    /// <param name="context">调用上下文</param>
    /// <returns>要求即为真；系统参数写得不对即失败</returns>
    public async ValueTask<Result<bool>> RequiredAsync(Guid userId, string? tenantId, IReadOnlyList<string>? roles, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var policy = await TwoFactorPolicy.ReadAsync(context).ConfigureAwait(false);
        if (!policy.TryGetValue(out var configured))
        {
            return policy.Error!;
        }

        // 全员要求：不用再看是谁
        if (configured.RequiredForAll)
        {
            return true;
        }

        // 参数对外部账号有要求：先认出他是不是外部账号，员工不受这一段约束
        if ((configured.RequiredForExternal || configured.RequiredCategories is { Count: > 0 })
            && (await users.FindAsync(userId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user)
            && user.ExternalPartyId is { } partyId)
        {
            if (configured.RequiredForExternal)
            {
                return true;
            }

            // 没要求全部外部账号，就看他所属主体的类别在不在名单里
            if (await parties.FindAsync(partyId, context.CancellationToken).ConfigureAwait(false) is { } party && configured.RequiredCategories!.Contains(party.Category, StringComparer.Ordinal))
            {
                return true;
            }
        }

        // 参数没要求到他，再看角色；没装 Access 就没有角色上的要求
        if (_requirements.Length == 0)
        {
            return false;
        }

        // 持有的角色里有一个要求开启就算要求
        var held = roles ?? await accounts.RolesOfAsync(userId, tenantId, context.CancellationToken).ConfigureAwait(false);
        foreach (var requirement in _requirements)
        {
            if (await requirement.RequiresAsync(held, context.CancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }
}
