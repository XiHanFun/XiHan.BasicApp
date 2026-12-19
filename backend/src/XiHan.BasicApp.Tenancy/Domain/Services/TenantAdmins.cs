// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Domain.Services;

/// <summary>
/// 租户的管理员
/// </summary>
/// <remarks>
/// 所有者加上租户侧这些角色（缺省内建的 <see cref="AdminRoleCode"/>）此刻有效的成员。角色在 Access，经 Contracts 的 <see cref="IRoleMemberDirectory"/> 按调用所在的一侧取，所以要在该租户的调用里解析
/// 到期提醒与平台群发「只发管理员」用同一个定义；账号是否正常由投递时再筛
/// </remarks>
/// <param name="members">角色成员（Access 实现）</param>
public sealed class TenantAdmins(IEnumerable<IRoleMemberDirectory> members)
{
    /// <summary>
    /// 租户内建管理员角色的编码
    /// </summary>
    public const string AdminRoleCode = "admin";

    /// <summary>
    /// 解析管理员
    /// </summary>
    /// <param name="context">该租户的调用上下文</param>
    /// <param name="ownerId">所有者；没有为 <see langword="null"/></param>
    /// <param name="roleCodes">角色编码</param>
    /// <returns>用户 ID，所有者在前、去重</returns>
    public async Task<IReadOnlyList<Guid>> ResolveAsync(InvocationContext context, Guid? ownerId, IReadOnlyCollection<string> roleCodes)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(roleCodes);
        var admins = new List<Guid>();
        // 所有者排在最前，不看他有没有管理员角色
        if (ownerId is { } owner && owner != Guid.Empty)
        {
            admins.Add(owner);
        }

        // 再加上这些角色的成员；没装 Access 就没有实现，只剩所有者
        if (roleCodes.Count > 0)
        {
            foreach (var directory in members)
            {
                admins.AddRange(await directory.MembersAsync(context, roleCodes).ConfigureAwait(false));
            }
        }

        // 所有者通常也有管理员角色，去掉重复的
        return [.. admins.Distinct()];
    }
}
