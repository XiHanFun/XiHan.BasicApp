// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Realtime.Infrastructure;

/// <summary>
/// 连接所在的 SignalR 组
/// </summary>
/// <remarks>
/// 每条连接建立时加入自己的会话组、用户组、用户在当前侧的组与当前侧的组，推送按组发出（接背板后跨实例同样成立）
/// </remarks>
internal static class RealtimeGroups
{
    /// <summary>
    /// 一个会话的组
    /// </summary>
    /// <param name="sessionId">会话</param>
    /// <returns>组名</returns>
    public static string Session(Guid sessionId) => $"s:{sessionId:N}";

    /// <summary>
    /// 一个用户的组，不分侧
    /// </summary>
    /// <param name="userId">用户</param>
    /// <returns>组名</returns>
    public static string User(Guid userId) => $"u:{userId:N}";

    /// <summary>
    /// 一个用户在某一侧的组
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">用户</param>
    /// <returns>组名</returns>
    public static string UserIn(string side, Guid userId) => $"u:{side}:{userId:N}";

    /// <summary>
    /// 一侧全部连接的组
    /// </summary>
    /// <param name="side">侧</param>
    /// <returns>组名</returns>
    public static string Side(string side) => $"t:{side}";

    /// <summary>
    /// 一条连接所在的全部组
    /// </summary>
    /// <param name="sessionId">会话</param>
    /// <param name="userId">用户</param>
    /// <param name="side">侧</param>
    /// <returns>会话、用户、用户在这一侧、这一侧四个组</returns>
    public static string[] Of(Guid sessionId, Guid userId, string side) => [Session(sessionId), User(userId), UserIn(side, userId), Side(side)];
}
