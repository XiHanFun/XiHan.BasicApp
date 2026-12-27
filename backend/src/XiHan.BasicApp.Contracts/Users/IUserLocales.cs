// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Users;

/// <summary>
/// 用户收消息用的语言
/// </summary>
/// <remarks>
/// 先看用户资料里填的语言；没填的用他同步到后端的界面语言（偏好快照 <c>global</c> 里的 <c>xihan_locale</c>，前端偏好同步缺省开着）。两样都没有的不返回
/// 发给用户的邮件、短信与站内提醒按它选文案，没有的由调用方回退。Identity 实现
/// </remarks>
public interface IUserLocales
{
    /// <summary>
    /// 取一组用户收消息用的语言
    /// </summary>
    /// <remarks>
    /// 只返回有语言的那些；界面语言是前端存的原样（如 <c>zh-CN</c>），调用方再与支持的区域协商
    /// </remarks>
    /// <param name="userIds">用户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户 ID 到语言</returns>
    Task<IReadOnlyDictionary<Guid, string>> PreferredAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
