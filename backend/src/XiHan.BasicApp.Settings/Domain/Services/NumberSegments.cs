// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;

namespace XiHan.BasicApp.Settings.Domain.Services;

/// <summary>
/// 号段模式在进程内持有的号段
/// </summary>
/// <remarks>
/// 每条规则一段：<see cref="NumberSegment.Next"/> 到 <see cref="NumberSegment.End"/> 是从规则行取走、还没发出的号；同一规则在本进程里的发号由各自的门串行
/// 号段只在本进程有效：进程重启、周期翻转、规则行被往回重置（当前值小于号段末尾）或剩下的不够一次要的数量时作废，没发出的号跳过
/// </remarks>
public sealed class NumberSegments
{
    private readonly ConcurrentDictionary<Guid, NumberSegment> _segments = new();

    /// <summary>
    /// 一条规则的号段（没有即建一个空的）
    /// </summary>
    /// <param name="ruleId">规则主键</param>
    /// <returns>号段</returns>
    public NumberSegment For(Guid ruleId) => _segments.GetOrAdd(ruleId, static _ => new NumberSegment());

    /// <summary>
    /// 丢掉一条规则的号段
    /// </summary>
    /// <remarks>
    /// 规则改回严格连续时调：剩下的号跳过，之后再改回号段模式也不会接着发旧号段
    /// </remarks>
    /// <param name="ruleId">规则主键</param>
    public void Forget(Guid ruleId) => _segments.TryRemove(ruleId, out _);
}

/// <summary>
/// 一条规则在本进程里的号段
/// </summary>
public sealed class NumberSegment
{
    /// <summary>
    /// 本规则在本进程里发号的门
    /// </summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>
    /// 有没有取到过号段
    /// </summary>
    public bool HasRange { get; set; }

    /// <summary>
    /// 号段所属的周期序号
    /// </summary>
    public long PeriodOrdinal { get; set; }

    /// <summary>
    /// 号段所属的周期键
    /// </summary>
    public string PeriodKey { get; set; } = string.Empty;

    /// <summary>
    /// 下一个要发的号
    /// </summary>
    public long Next { get; set; }

    /// <summary>
    /// 号段末尾（含）
    /// </summary>
    public long End { get; set; }

    /// <summary>
    /// 还能一次发出 <paramref name="count"/> 个号
    /// </summary>
    /// <remarks>
    /// 同一周期、规则行的当前值没有退到号段末尾之下（没被往回重置）、剩下的够数
    /// </remarks>
    /// <param name="ordinal">当前周期序号</param>
    /// <param name="ruleOrdinal">规则行记的周期序号</param>
    /// <param name="ruleValue">规则行记的当前值</param>
    /// <param name="count">要的数量</param>
    /// <returns>能发为真</returns>
    public bool CanServe(long ordinal, long ruleOrdinal, long ruleValue, int count)
        => Covers(ordinal, count) && ruleOrdinal == ordinal && ruleValue >= End;

    /// <summary>
    /// 号段自己够不够发 <paramref name="count"/> 个号
    /// </summary>
    /// <remarks>
    /// 只看同一周期与剩下的数，不看规则行有没有被重置
    /// </remarks>
    /// <param name="ordinal">当前周期序号</param>
    /// <param name="count">要的数量</param>
    /// <returns>取到过、同一周期且够数为真</returns>
    public bool Covers(long ordinal, int count) => HasRange && PeriodOrdinal == ordinal && End - Next + 1 >= count;
}
