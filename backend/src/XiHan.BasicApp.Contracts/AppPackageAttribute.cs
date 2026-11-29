// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts;

/// <summary>
/// 声明程序集是本应用的一个包
/// </summary>
/// <remarks>
/// 写在包的 <c>&lt;名称&gt;Feature.cs</c>（Contracts 写在 <c>AppInfo.cs</c>、宿主写在 <c>BasicAppHost.cs</c>）；架构测试从宿主引用到的程序集里收集它，不另设集中的层级表
/// 包只能引用秩更小的包，秩相同即同层、互不引用（<see cref="AppPackageRanks"/>）。根命名空间与程序集同名，包前缀不限：二开的包可以叫 <c>Acme.Crm</c>
/// </remarks>
/// <param name="name">包名：程序集名去掉前缀的部分，包里的 <c>&lt;名称&gt;Feature</c>、<c>&lt;名称&gt;Permissions</c>、<c>&lt;名称&gt;Errors</c> 与 <c>&lt;名称&gt;Messages</c> 按它取</param>
/// <param name="rank">秩</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
public sealed class AppPackageAttribute(string name, int rank) : Attribute
{
    /// <summary>
    /// 包名
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// 秩
    /// </summary>
    public int Rank { get; } = rank;

    /// <summary>
    /// 是否不按能力包的目录结构约束
    /// </summary>
    /// <remarks>
    /// Tier 0 基座与宿主为真：它们没有 <c>Operations</c>、<c>Domain</c> 这套能力包目录
    /// </remarks>
    public bool StructureExempt { get; init; }
}
