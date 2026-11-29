// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Security;

/// <summary>
/// 判断用户的角色是否要求开启双因素
/// </summary>
/// <remarks>
/// 由 Access 包按角色上的「要求开启双因素」实现，Identity 在登录、强制改密之后与本人关闭双因素时消费；没有实现即角色不提要求（只剩系统参数 <c>identity.two-factor</c> 的全员要求）
/// </remarks>
public interface ITwoFactorRequirement
{
    /// <summary>
    /// <paramref name="roleIds"/> 里有没有要求开启双因素的角色
    /// </summary>
    /// <param name="roleIds">用户在登录进入的那一侧生效的角色 ID（<see cref="IUserRoleResolver"/> 给出的）</param>
    /// <param name="cancellationToken">取消令牌</param>
    ValueTask<bool> RequiresAsync(IReadOnlyList<string> roleIds, CancellationToken cancellationToken);
}
