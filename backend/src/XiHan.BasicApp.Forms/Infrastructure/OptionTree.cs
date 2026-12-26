// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Forms;

namespace XiHan.BasicApp.Forms.Infrastructure;

/// <summary>
/// 一次取全、带上下级的选项
/// </summary>
/// <remarks>
/// 字典项与部门都是一次读全再在内存里挑，两种来源共用
/// </remarks>
internal static class OptionTree
{
    /// <summary>
    /// 给有上级的选项补上带上级的完整名称
    /// </summary>
    /// <remarks>
    /// 不成树的控件里同名的选项靠它区分，如两个分公司各有的「财务部」
    /// </remarks>
    /// <param name="options">全部选项，含停用的</param>
    /// <returns>补过完整名称的选项，顺序不变</returns>
    public static IReadOnlyList<FormOption> WithPaths(IReadOnlyList<FormOption> options)
    {
        var byValue = new Dictionary<string, FormOption>(StringComparer.Ordinal);
        foreach (var option in options)
        {
            byValue.TryAdd(option.Value, option);
        }

        return options.Select(option =>
        {
            // 一级级往上找，走过的不再走，数据里上级成环也停得下来
            var names = new List<string> { option.Label };
            var seen = new HashSet<string>(StringComparer.Ordinal) { option.Value };
            var parent = option.Parent;
            while (parent is not null && seen.Add(parent) && byValue.TryGetValue(parent, out var above))
            {
                names.Insert(0, above.Label);
                parent = above.Parent;
            }

            return names.Count == 1 ? option : option with { Path = string.Join(" / ", names) };
        }).ToList();
    }

    /// <summary>
    /// 按关键字挑选项
    /// </summary>
    /// <param name="options">选项</param>
    /// <param name="keyword">关键字，匹配完整名称或值，不分大小写；为空即不筛</param>
    /// <returns>匹配的选项</returns>
    public static IReadOnlyList<FormOption> Search(IEnumerable<FormOption> options, string? keyword)
    {
        var term = keyword?.Trim();
        return options
            .Where(o => string.IsNullOrEmpty(term) || (o.Path ?? o.Label).Contains(term, StringComparison.OrdinalIgnoreCase) || o.Value.Contains(term, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>
    /// 按值挑选项
    /// </summary>
    /// <param name="options">选项</param>
    /// <param name="values">要找的值</param>
    /// <returns>找到的选项，含停用的</returns>
    public static IReadOnlyList<FormOption> Pick(IReadOnlyList<FormOption> options, IReadOnlyCollection<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var wanted = values.ToHashSet(StringComparer.Ordinal);
        return options.Where(o => wanted.Contains(o.Value)).ToList();
    }
}
