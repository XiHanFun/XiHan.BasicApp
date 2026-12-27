// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Runtime.CompilerServices;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.MultiTenancy;

/// <summary>
/// 失败结果背后抛出的异常
/// </summary>
/// <remarks>
/// 管道把抛出的异常换成一句通用的「未处理的异常」，后台作业拿着它说不清原因；这里在进程内另记下是哪个异常
/// 按错误对象本身对应，错误回收时一起释放；它不在错误里，不会随响应发给接口调用方
/// </remarks>
internal static class ThrownErrors
{
    private static readonly ConditionalWeakTable<Error, Exception> _thrown = [];

    /// <summary>
    /// 记下一个错误是由哪个异常变来的
    /// </summary>
    /// <param name="error">管道返回的错误</param>
    /// <param name="exception">抛出的异常</param>
    public static void Note(Error error, Exception exception) => _thrown.AddOrUpdate(error, exception);

    /// <summary>
    /// 找出一个错误背后的异常
    /// </summary>
    /// <param name="error">错误</param>
    /// <returns>异常；不是由异常变来的为 <see langword="null"/></returns>
    public static Exception? Find(Error error) => _thrown.TryGetValue(error, out var exception) ? exception : null;
}
