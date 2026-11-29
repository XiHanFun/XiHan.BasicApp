// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Reflection;
using System.Xml.Linq;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Host;

namespace XiHan.BasicApp.Architecture.Tests.Model;

/// <summary>
/// 本应用的一个包
/// </summary>
/// <param name="Name">包名（<see cref="AppPackageAttribute.Name"/>）</param>
/// <param name="Rank">秩</param>
/// <param name="StructureExempt">是否不按能力包的目录结构约束</param>
/// <param name="Assembly">程序集，名称即根命名空间</param>
public sealed record Package(string Name, int Rank, bool StructureExempt, Assembly Assembly)
{
    /// <summary>
    /// 根命名空间
    /// </summary>
    public string Namespace => Assembly.GetName().Name!;
}

/// <summary>
/// 包目录与层级
/// </summary>
/// <remarks>
/// 方案 D2：只能向下依赖、同层之间不引用。包在程序集特性 <see cref="AppPackageAttribute"/> 里声明自己的名称与秩，
/// 这里从宿主引用到的程序集里收集，二开加包不改这个文件；宿主要 <c>UseFeature</c> 一个包，就一定引用了它
/// </remarks>
public static class Packages
{
    /// <summary>
    /// 宿主引用到的全部包，按名称排序
    /// </summary>
    public static IReadOnlyList<Package> All { get; } = Discover();

    /// <summary>
    /// 包名到包的映射
    /// </summary>
    public static IReadOnlyDictionary<string, Package> ByName { get; } = All.ToDictionary(static p => p.Name, StringComparer.Ordinal);

    /// <summary>
    /// 包名（去前缀）到秩的映射
    /// </summary>
    /// <remarks>
    /// 引用只能指向秩更小的包
    /// </remarks>
    public static IReadOnlyDictionary<string, int> Ranks { get; } = All.ToDictionary(static p => p.Name, static p => p.Rank, StringComparer.Ordinal);

    /// <summary>
    /// 不按能力包的目录结构约束的包
    /// </summary>
    public static IReadOnlySet<string> StructureExempt { get; } = All.Where(static p => p.StructureExempt).Select(static p => p.Name).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// 能力包顶层目录白名单（方案 5.3）
    /// </summary>
    public static IReadOnlySet<string> CapabilityDirectories { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "Domain", "Operations", "Queries", "Handlers", "Middleware", "Jobs", "Infrastructure", "Seeds", "Schema", "Localization",
    };

    /// <summary>
    /// 全部包的程序集
    /// </summary>
    public static IReadOnlyList<Assembly> Assemblies { get; } = [.. All.Select(static p => p.Assembly)];

    /// <summary>
    /// backend 目录（含 XiHan.BasicApp.slnx）
    /// </summary>
    public static string Root { get; } = Locate();

    public static string SourceRoot => Path.Combine(Root, "src");

    /// <summary>
    /// src 下全部工程：包名 → 工程文件路径
    /// </summary>
    /// <remarks>
    /// 工程文件名即程序集名；没有声明 <see cref="AppPackageAttribute"/>、或宿主没引用到的工程以工程文件名作键，由 <c>TierDependencyTests</c> 报出来
    /// </remarks>
    public static IReadOnlyDictionary<string, string> Projects { get; } = Directory
        .EnumerateFiles(SourceRoot, "*.csproj", SearchOption.AllDirectories)
        .ToDictionary(static p => ShortName(Path.GetFileNameWithoutExtension(p)), static p => p, StringComparer.Ordinal);

    /// <summary>
    /// 程序集名对应的包名
    /// </summary>
    /// <remarks>
    /// 不是已知包的程序集原样返回
    /// </remarks>
    public static string ShortName(string assemblyOrProjectName)
    {
        ArgumentNullException.ThrowIfNull(assemblyOrProjectName);
        return All.FirstOrDefault(p => string.Equals(p.Namespace, assemblyOrProjectName, StringComparison.Ordinal))?.Name ?? assemblyOrProjectName;
    }

    /// <summary>
    /// 包的根命名空间
    /// </summary>
    public static string NamespaceOf(string package) => ByName[package].Namespace;

    /// <summary>
    /// 包里按约定命名的类型
    /// </summary>
    /// <remarks>
    /// 类型全名是 <c>&lt;根命名空间&gt;.&lt;包名&gt;&lt;后缀&gt;</c>，如 <c>XiHan.BasicApp.Identity.IdentityErrors</c>；包未知或没有这个类型时为空
    /// </remarks>
    public static Type? TypeOf(string package, string suffix)
        => ByName.TryGetValue(package, out var known) ? known.Assembly.GetType($"{known.Namespace}.{package}{suffix}") : null;

    /// <summary>
    /// 工程文件里对 src 下其他工程的 ProjectReference（包名）
    /// </summary>
    public static IReadOnlyList<string> PackageReferencesOf(string projectPath)
    {
        var projects = Projects.Values.Select(static p => Path.GetFileNameWithoutExtension(p)).ToHashSet(StringComparer.Ordinal);
        var document = XDocument.Load(projectPath);
        return document.Descendants("ProjectReference")
            .Select(static e => e.Attribute("Include")?.Value ?? string.Empty)
            .Select(static include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')))
            .Where(projects.Contains)
            .Select(ShortName)
            .ToList();
    }

    /// <summary>
    /// 从宿主出发，沿着程序集引用收集声明了 <see cref="AppPackageAttribute"/> 的程序集
    /// </summary>
    /// <remarks>
    /// 只沿着包往下走：包引用的框架与系统程序集只看一眼有没有声明，不再展开
    /// </remarks>
    private static List<Package> Discover()
    {
        var found = new Dictionary<string, Package>(StringComparer.Ordinal);
        var pending = new Queue<Assembly>([typeof(BasicAppHost).Assembly]);
        var seen = new HashSet<string>(StringComparer.Ordinal) { typeof(BasicAppHost).Assembly.GetName().Name! };
        while (pending.TryDequeue(out var assembly))
        {
            var declaration = assembly.GetCustomAttribute<AppPackageAttribute>();
            if (declaration is null)
            {
                continue;
            }

            var package = new Package(declaration.Name, declaration.Rank, declaration.StructureExempt, assembly);
            if (!found.TryAdd(package.Name, package))
            {
                throw new InvalidOperationException($"Package name '{package.Name}' is declared by both {found[package.Name].Namespace} and {package.Namespace}.");
            }

            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                if (seen.Add(reference.Name!))
                {
                    pending.Enqueue(Assembly.Load(reference));
                }
            }
        }

        return [.. found.Values.OrderBy(static p => p.Name, StringComparer.Ordinal)];
    }

    private static string Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "XiHan.BasicApp.slnx")) && Directory.Exists(Path.Combine(directory.FullName, "props")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Cannot locate the backend directory from " + AppContext.BaseDirectory);
    }
}
