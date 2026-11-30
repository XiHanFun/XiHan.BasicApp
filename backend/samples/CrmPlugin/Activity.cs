// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace CrmPlugin;

/// <summary>
/// 一条客户管理的动态
/// </summary>
/// <param name="Id">动态 ID（收到的事件的消息 ID）</param>
/// <param name="Kind">种类：现在只有 <c>user-joined</c>（宿主里建了一个用户）</param>
/// <param name="UserName">涉及的登录名</param>
/// <param name="DisplayName">涉及的显示名</param>
/// <param name="At">发生时间</param>
internal sealed record Activity(string Id, string Kind, string UserName, string DisplayName, DateTimeOffset At);
