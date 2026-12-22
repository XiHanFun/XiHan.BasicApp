// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Settings;

/// <summary>
/// 清理作业的保留天数：从系统参数读
/// </summary>
/// <remarks>
/// 参数没建或值为空用缺省天数；填了必须是 1 到 <see cref="Max"/> 的整数，填错即失败：按错误的保留期删掉的补不回来
/// </remarks>
public static class RetentionDays
{
    /// <summary>
    /// 保留天数的上限（十年）
    /// </summary>
    public const int Max = 3650;

    /// <summary>
    /// 读取保留天数
    /// </summary>
    /// <param name="reader">参数读取；没装 Settings 即为空，用缺省天数</param>
    /// <param name="key">参数键</param>
    /// <param name="fallback">缺省天数</param>
    /// <param name="invalid">按填错的值给出错误</param>
    /// <param name="context">调用上下文</param>
    /// <returns>保留天数；参数读不出或值不合法为失败</returns>
    public static async ValueTask<Result<int>> ReadAsync(IConfigValueReader? reader, string key, int fallback, Func<string, Error> invalid, InvocationContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(invalid);
        ArgumentNullException.ThrowIfNull(context);
        if (reader is null)
        {
            return fallback;
        }

        var configured = await reader.GetAsync(key, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        // 参数没建，或值与缺省值都为空
        if (!value.TryGetValue(out var text))
        {
            return fallback;
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) && days is >= 1 and <= Max
            ? days
            : invalid(text);
    }
}
