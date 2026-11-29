// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Auditing;

/// <summary>
/// 出站调用日志的写入面
/// </summary>
/// <remarks>
/// 由 Auditing 实现（单例），进分表日志的有界队列、后台批量落库：不阻塞调用、不加入调用的事务，满了丢弃并计数
/// 没装 Auditing 时没有实现，出站调用日志处理器原样放行
/// </remarks>
public interface IOutboundCallLog
{
    /// <summary>
    /// 登记一次出站调用
    /// </summary>
    /// <remarks>
    /// 调用方取自 <paramref name="invocation"/>：侧是它的租户、用户与会话取认证后的主体、trace-id 取它的；不在调用里即平台一侧，trace-id 取当前 <c>Activity</c> 的
    /// </remarks>
    /// <param name="entry">这次调用</param>
    /// <param name="invocation">发起时所在的调用；不在调用里为空</param>
    void Record(OutboundCall entry, InvocationContext? invocation);
}
