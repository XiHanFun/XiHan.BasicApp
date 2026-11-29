// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Architecture.Tests.Model;

namespace XiHan.BasicApp.Architecture.Tests;

/// <summary>
/// 检查包间只向下依赖、同层不引用
/// </summary>
/// <remarks>
/// 方案 D2：包间只能向下依赖、同层不引用；跨层协作经 Contracts 的接口与消息主题
/// </remarks>
public sealed class TierDependencyTests
{
    [Fact]
    public void EverySourceProject_IsADeclaredPackageTheHostReferences()
    {
        var unknown = Packages.Projects.Keys.Where(static name => !Packages.Ranks.ContainsKey(name)).ToList();
        Assert.True(unknown.Count == 0, "Projects that are not packages the Host references (declare [assembly: AppPackage(name, rank)] in <name>Feature.cs and UseFeature it in BasicAppHost): " + string.Join(", ", unknown));
    }

    [Fact]
    public void EveryPackage_IsASourceProject()
    {
        var outside = Packages.All.Where(static p => !Packages.Projects.ContainsKey(p.Name)).Select(static p => $"{p.Name} ({p.Namespace})").ToList();
        Assert.True(outside.Count == 0, "Packages without a project named after their assembly under src/: " + string.Join(", ", outside));
    }

    [Fact]
    public void Packages_OnlyDependDownwards_AndNeverSideways()
    {
        var violations = new List<string>();
        foreach (var (package, path) in Packages.Projects)
        {
            var rank = Packages.Ranks[package];
            foreach (var referenced in Packages.PackageReferencesOf(path))
            {
                if (!Packages.Ranks.TryGetValue(referenced, out var referencedRank))
                {
                    violations.Add($"{package} -> {referenced}: unknown package");
                }
                else if (referencedRank >= rank)
                {
                    violations.Add($"{package} (rank {rank}) -> {referenced} (rank {referencedRank}): dependencies must point to a strictly lower rank");
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Host_IsTheOnlyProjectUsingTheWebSdk()
    {
        foreach (var (package, path) in Packages.Projects)
        {
            var isWeb = File.ReadAllText(path).Contains("Microsoft.NET.Sdk.Web", StringComparison.Ordinal);
            Assert.True(isWeb == string.Equals(package, "Host", StringComparison.Ordinal), $"{package}: only the Host uses Microsoft.NET.Sdk.Web; capability packages are class libraries");
        }
    }
}
