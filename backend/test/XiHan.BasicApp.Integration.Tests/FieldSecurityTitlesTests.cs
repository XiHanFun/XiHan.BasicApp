// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime.Persistence;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 字段安全登记的实体与字段在前端都有译名
/// </summary>
/// <remarks>
/// 找不到译名时字段安全页面直接显示实体码与字段名。找的规则与前端 <c>use-field-security.ts</c> 的 <c>fieldTitleKey</c> 相同，两边一起改
/// 只核对 en-US：10 个区域的键集一致由前端的 <c>i18n:check</c> 守护。宿主缺省打开全部可选模块，取到的就是全部登记
/// </remarks>
public sealed partial class FieldSecurityTitlesTests : IDisposable
{
    /// <summary>
    /// 通用字段词表的文案键前缀
    /// </summary>
    private const string CommonFields = "access.field_security.common_fields.";

    private readonly SqliteDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task EveryRegisteredEntityAndField_HasATitleInTheFrontendLocales()
    {
        var keys = LocaleKeys(Path.Combine(PageViewsTests.RepositoryRoot(), "frontend"));
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, DatabaseProviders.Sqlite);
        var entities = server.Services.GetRequiredService<FieldSecurityCatalog>().Entities;
        Assert.True(entities.Count >= 48, $"Expected the entities of every package, found {entities.Count}.");

        var problems = new List<string>();
        foreach (var entity in entities)
        {
            if (!keys.Contains(entity.TitleKey))
            {
                problems.Add($"{entity.Code}: no text for '{entity.TitleKey}'.");
            }

            problems.AddRange(entity.Fields.Where(f => !HasTitle(f, entity, keys)).Select(f => $"{entity.Code}.{f.Name}: no text for '{f.TitleKey}'; add it to the locales or point Title(\"{f.Name}\", …) at an existing key."));
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>
    /// 字段有没有译名
    /// </summary>
    /// <remarks>
    /// 登记的键、实体所在页面的同名键（可带列、详情、表单前缀）与通用字段词表，有一处找得到就算有
    /// </remarks>
    private static bool HasTitle(FieldSecurityFieldDescriptor field, FieldSecurityEntityDescriptor entity, HashSet<string> keys)
    {
        var snake = UpperCase().Replace(field.Name, static m => "_" + m.Value.ToLowerInvariant());
        if (keys.Contains(field.TitleKey) || keys.Contains(CommonFields + snake))
        {
            return true;
        }

        var page = string.Join('.', entity.TitleKey.Split('.').Take(2)) + ".";
        string[] tails = [snake, "col_" + snake, "detail_" + snake, "form_" + snake];
        return keys.Any(k => k.StartsWith(page, StringComparison.Ordinal) && tails.Contains(k[(k.LastIndexOf('.') + 1)..], StringComparer.Ordinal));
    }

    /// <summary>
    /// 前端 en-US 的全部文案键：壳层与各能力包
    /// </summary>
    private static HashSet<string> LocaleKeys(string frontend)
    {
        var modules = Directory.EnumerateDirectories(Path.Combine(frontend, "src", "modules")).Select(static m => Path.Combine(m, "locales", "en-US.ts"));
        var keys = modules.Prepend(Path.Combine(frontend, "packages", "locales", "langs", "en-US.ts")).Where(File.Exists).SelectMany(ReadKeys).ToHashSet(StringComparer.Ordinal);
        Assert.True(keys.Count >= 1000, $"Expected the texts of every module, found {keys.Count}; the locale files may have changed their layout.");
        return keys;
    }

    /// <summary>
    /// 读一份语言文件的点分键
    /// </summary>
    /// <remarks>
    /// 文件是嵌套的字面量对象，一行一个键：以 <c>{</c> 结尾的进一层，单独的 <c>}</c> 退一层，其余带冒号的是文案
    /// </remarks>
    private static IEnumerable<string> ReadKeys(string path)
    {
        var parents = new Stack<string>();
        foreach (var line in File.ReadLines(path))
        {
            if (LocaleEntry().Match(line) is { Success: true } entry)
            {
                var key = entry.Groups["key"].Value;
                var full = parents.TryPeek(out var parent) ? $"{parent}.{key}" : key;
                if (entry.Groups["open"].Success)
                {
                    parents.Push(full);
                }
                else
                {
                    yield return full;
                }
            }
            else if (line.Trim() is "}" or "}," && parents.Count > 0)
            {
                parents.Pop();
            }
        }
    }

    [GeneratedRegex("[A-Z]")]
    private static partial Regex UpperCase();

    [GeneratedRegex(@"^\s+(?:'(?<key>[^']+)'|(?<key>\w+)):\s*(?<open>\{\s*$)?")]
    private static partial Regex LocaleEntry();
}
