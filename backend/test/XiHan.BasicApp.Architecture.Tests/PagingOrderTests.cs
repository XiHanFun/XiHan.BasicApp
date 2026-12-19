// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.RegularExpressions;
using XiHan.BasicApp.Architecture.Tests.Model;

namespace XiHan.BasicApp.Architecture.Tests;

/// <summary>
/// 检查分页取数都按主键兜底排序
/// </summary>
/// <remarks>
/// 排序列的值相同时数据库不保证先后，翻页会重复或漏行：列表用 <c>ToStablePageAsync</c> 取页；
/// 联表投影等用不上它的，在同一条语句里自己按主键排。代码生成的模板也查
/// </remarks>
public sealed partial class PagingOrderTests
{
    private static readonly string[] _scanned = ["src", "samples"];

    private static readonly string[] _extensions = [".cs", ".sbn"];

    [Fact]
    public void PagedQueries_BreakTiesByPrimaryKey()
    {
        var failures = new List<string>();
        foreach (var file in SourceFiles())
        {
            var text = File.ReadAllText(file);
            foreach (Match call in PageCall().Matches(text))
            {
                // 从上一条语句的结尾取到调用处，就是这条语句里排序的部分
                var start = text.LastIndexOfAny([';', '{', '}'], call.Index) + 1;
                if (!KeyOrder().IsMatch(text[start..call.Index]))
                {
                    var line = text.AsSpan(0, call.Index).Count('\n') + 1;
                    failures.Add($"{Path.GetRelativePath(Packages.Root, file)}:{line}");
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} 处分页没有按主键兜底，改用 ToStablePageAsync：\n" + string.Join('\n', failures));
    }

    private static IEnumerable<string> SourceFiles()
    {
        var separator = Path.DirectorySeparatorChar;
        return _scanned
            .Select(static folder => Path.Combine(Packages.Root, folder))
            .SelectMany(static folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            .Where(path => _extensions.Contains(Path.GetExtension(path), StringComparer.Ordinal)
                && !path.Contains($"{separator}bin{separator}", StringComparison.Ordinal)
                && !path.Contains($"{separator}obj{separator}", StringComparison.Ordinal));
    }

    /// <summary>
    /// SqlSugar 按页取数的调用
    /// </summary>
    [GeneratedRegex(@"\.To(PageList|OffsetPage)(Async)?\(")]
    private static partial Regex PageCall();

    /// <summary>
    /// 按主键排序的写法
    /// </summary>
    [GeneratedRegex(@"\.OrderBy\((static )?(\w+|\(\w+(, \w+)*\)) => \w+\.Id\b|\.OrderBy\(IdOrder<")]
    private static partial Regex KeyOrder();
}
