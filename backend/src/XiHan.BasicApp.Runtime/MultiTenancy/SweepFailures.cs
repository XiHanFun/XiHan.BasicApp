// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.MultiTenancy;

/// <summary>
/// 一次遍历里没处理成功的各处
/// </summary>
/// <remarks>
/// 作业逐处处理，一处失败记在这里接着做下一处，最后交给 <see cref="TenantSides.OutcomeAsync"/> 写成作业的失败原因
/// </remarks>
public sealed class SweepFailures
{
    /// <summary>
    /// 一处的原因最多留多少个字符，数据库的报错可能带着整条语句
    /// </summary>
    private const int MaxReasonLength = 300;

    private readonly List<SweepFailure> _items = [];

    /// <summary>
    /// 失败的处数
    /// </summary>
    public int Count => _items.Count;

    /// <summary>
    /// 失败的各处，先失败的在前
    /// </summary>
    internal IReadOnlyList<SweepFailure> Items => _items;

    /// <summary>
    /// 记一处以失败结果返回的
    /// </summary>
    /// <param name="side">哪一侧，平台为 <c>platform</c></param>
    /// <param name="error">失败的错误</param>
    public void Add(string side, Error error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(side);
        ArgumentNullException.ThrowIfNull(error);
        // 由异常变来的错误只有一句通用的话，写原来的异常；其余写错误码与它的说明
        _items.Add(new SweepFailure(side, null, ThrownErrors.Find(error) is { } exception ? ReasonOf(exception) : Compact(error.ToString())));
    }

    /// <summary>
    /// 记一处抛出异常的
    /// </summary>
    /// <param name="side">哪一侧，平台为 <c>platform</c></param>
    /// <param name="exception">抛出的异常</param>
    public void Add(string side, Exception exception) => Add(side, null, exception);

    /// <summary>
    /// 记一侧里某一部分抛出异常的
    /// </summary>
    /// <param name="side">哪一侧，平台为 <c>platform</c></param>
    /// <param name="part">这一侧的哪一部分，如表名；不用细分为空</param>
    /// <param name="exception">抛出的异常</param>
    public void Add(string side, string? part, Exception exception)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(side);
        ArgumentNullException.ThrowIfNull(exception);
        _items.Add(new SweepFailure(side, part, ReasonOf(exception)));
    }

    /// <summary>
    /// 异常写成一句原因
    /// </summary>
    /// <param name="exception">异常</param>
    /// <returns>异常类型与消息</returns>
    private static string ReasonOf(Exception exception) => Compact($"{exception.GetType().Name}: {exception.Message}");

    /// <summary>
    /// 压成一行并截到上限
    /// </summary>
    /// <param name="text">原文</param>
    /// <returns>连续的空白与换行并成一个空格，超长的截断并以省略号结尾</returns>
    private static string Compact(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= MaxReasonLength ? line : Texts.Clip(line, MaxReasonLength - 1) + '…';
    }
}

/// <summary>
/// 没处理成功的一处
/// </summary>
/// <param name="Side">哪一侧，平台为 <c>platform</c></param>
/// <param name="Part">这一侧的哪一部分，不用细分为空</param>
/// <param name="Reason">原因，一行</param>
internal sealed record SweepFailure(string Side, string? Part, string Reason);
