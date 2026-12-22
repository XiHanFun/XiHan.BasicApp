// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;

namespace XiHan.BasicApp.Runtime.MultiTenancy;

/// <summary>
/// 取一份定义时先看哪一侧：租户先用自己的，没有再用平台开放的
/// </summary>
public static class OwnOrPlatform
{
    /// <summary>
    /// 按请求所在的一侧取出能用的那一份
    /// </summary>
    /// <remarks>
    /// 平台一侧只取平台自己的，不要求向租户开放
    /// </remarks>
    /// <typeparam name="T">定义的类型</typeparam>
    /// <param name="side">请求所在的一侧</param>
    /// <param name="own">租户一侧看不看自己的</param>
    /// <param name="platform">租户一侧看不看平台的</param>
    /// <param name="find">取某一侧的那一份，没有为空</param>
    /// <param name="isOpen">平台的那一份是否向租户开放</param>
    /// <returns>能用的那一份与它是不是租户自己的；没有为空</returns>
    public static async ValueTask<(T? Found, bool IsOwn)> FindAsync<T>(string side, bool own, bool platform, Func<string, ValueTask<T?>> find, Func<T, bool> isOpen)
        where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(side);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(isOpen);
        if (TenantIds.IsPlatform(side))
        {
            return (await find(TenantIds.Platform).ConfigureAwait(false), false);
        }

        // 自己有就用自己的，不再看平台的
        if (own && await find(side).ConfigureAwait(false) is { } mine)
        {
            return (mine, true);
        }

        // 平台的没开放，与没有同样处理
        return platform && await find(TenantIds.Platform).ConfigureAwait(false) is { } shared && isOpen(shared) ? (shared, false) : (null, false);
    }
}
