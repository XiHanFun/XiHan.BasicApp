// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Reflection;

namespace XiHan.BasicApp.CodeGeneration.Domain.Generation;

/// <summary>
/// 一个枚举类型的事实
/// </summary>
/// <param name="ShortName">短名</param>
/// <param name="Namespace">命名空间</param>
/// <param name="Assembly">所在程序集名（生成的包要引用它）</param>
/// <param name="Members">成员名，按声明顺序</param>
public sealed record CodeGenEnumFacts(string ShortName, string Namespace, string Assembly, IReadOnlyList<string> Members)
{
    /// <summary>
    /// 第一个成员（表单的缺省值）
    /// </summary>
    public string DefaultMember => Members.Count > 0 ? Members[0] : string.Empty;

    /// <summary>
    /// 是否启停枚举
    /// </summary>
    /// <remarks>
    /// 有 <c>Active</c> 与 <c>Disabled</c> 两个成员
    /// </remarks>
    public bool IsActiveDisabled => Members.Contains("Active", StringComparer.Ordinal) && Members.Contains("Disabled", StringComparer.Ordinal);

    /// <summary>
    /// 是否由生成器在实体里产出（整数状态列没选枚举时）
    /// </summary>
    public bool IsGenerated { get; init; }
}

/// <summary>
/// 已装载的 XiHan 程序集里的公开枚举
/// </summary>
/// <remarks>
/// 列配置的枚举类型按全名或短名解析；短名重复时优先 <c>XiHan.BasicApp.</c> 下的，仍并列即只能按全名解析
/// </remarks>
public sealed class CodeGenEnumCatalog
{
    private const string AppPrefix = "XiHan.BasicApp.";

    private readonly Lazy<(IReadOnlyDictionary<string, CodeGenEnumFacts> ByFullName, IReadOnlyDictionary<string, CodeGenEnumFacts> ByShortName)> _index = new(Build);

    /// <summary>
    /// 按全名或短名解析
    /// </summary>
    /// <param name="enumTypeName">枚举类型名</param>
    /// <param name="facts">解析出的事实</param>
    /// <returns>是否解析成功</returns>
    public bool TryResolve(string? enumTypeName, out CodeGenEnumFacts facts)
    {
        facts = null!;
        if (string.IsNullOrWhiteSpace(enumTypeName))
        {
            return false;
        }

        // 先按全名找，再按短名找；索引第一次用到时才建
        var key = enumTypeName.Trim();
        var (byFullName, byShortName) = _index.Value;
        return byFullName.TryGetValue(key, out facts!) || byShortName.TryGetValue(key, out facts!);
    }

    /// <summary>
    /// 建出全名与短名两份索引
    /// </summary>
    /// <returns>全名索引与短名索引</returns>
    private static (IReadOnlyDictionary<string, CodeGenEnumFacts>, IReadOnlyDictionary<string, CodeGenEnumFacts>) Build()
    {
        var types = LoadAssemblies().SelectMany(LoadableEnums).Distinct().ToList();
        var byFullName = types.ToDictionary(static t => t.FullName!, Facts, StringComparer.Ordinal);
        var byShortName = new Dictionary<string, CodeGenEnumFacts>(StringComparer.Ordinal);
        // 短名只收不含糊的：重名时 BasicApp 下恰好一个才收，否则只能按全名解析
        foreach (var group in types.GroupBy(static t => t.Name, StringComparer.Ordinal))
        {
            var candidates = group.Count() == 1 ? group.ToList() : group.Where(static t => t.Namespace!.StartsWith(AppPrefix, StringComparison.Ordinal)).ToList();
            if (candidates.Count == 1)
            {
                byShortName[group.Key] = Facts(candidates[0]);
            }
        }

        return (byFullName, byShortName);
    }

    /// <summary>
    /// 枚举类型的事实
    /// </summary>
    /// <param name="type">枚举类型</param>
    /// <returns>事实</returns>
    private static CodeGenEnumFacts Facts(Type type)
        => new(type.Name, type.Namespace!, type.Assembly.GetName().Name!, Enum.GetNames(type));

    /// <summary>
    /// 程序集里装载得了的公开枚举
    /// </summary>
    /// <param name="assembly">程序集</param>
    /// <returns>枚举类型，不含嵌套在别的类型里的</returns>
    private static IEnumerable<Type> LoadableEnums(Assembly assembly)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        // 有的类型缺依赖装不进来，装得进来的照常用
        catch (ReflectionTypeLoadException exception)
        {
            types = exception.Types;
        }

        return types.Where(static t => t is { IsEnum: true, IsPublic: true, IsNested: false, FullName: not null, Namespace: not null }).Select(static t => t!);
    }

    /// <summary>
    /// 已装载的 XiHan 程序集，连同它们引用的
    /// </summary>
    /// <returns>程序集，每个名字只出现一次</returns>
    private static List<Assembly> LoadAssemblies()
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<Assembly>();
        // 从已装载的程序集出发，顺着引用往外找
        var pending = new Queue<Assembly>(AppDomain.CurrentDomain.GetAssemblies());
        while (pending.TryDequeue(out var assembly))
        {
            var name = assembly.GetName().Name;
            // 动态生成的、不是 XiHan 的与看过的跳过
            if (assembly.IsDynamic || name is null || !name.StartsWith("XiHan", StringComparison.Ordinal) || !visited.Add(name))
            {
                continue;
            }

            result.Add(assembly);
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                // 引用的程序集用到才装载，没看过的先装进来再看它的引用
                if (reference.Name is not null && reference.Name.StartsWith("XiHan", StringComparison.Ordinal) && !visited.Contains(reference.Name))
                {
                    try
                    {
                        pending.Enqueue(Assembly.Load(reference));
                    }
                    catch (FileNotFoundException)
                    {
                        // 没有部署的引用不算
                    }
                }
            }
        }

        return result;
    }
}
