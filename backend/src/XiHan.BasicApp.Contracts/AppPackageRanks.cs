// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts;

/// <summary>
/// 包的秩
/// </summary>
/// <remarks>
/// 方案 D2：只能向下依赖、同层之间不引用。Tier 0 与 Tier 1 的链按箭头逐个递增，Tier 2 与 Tier 3 各自同秩（层内互不引用）
/// 二开的包按它依赖到哪一层取值：只依赖 Contracts 与 Runtime 的业务包取 <see cref="Module"/>
/// </remarks>
public static class AppPackageRanks
{
    /// <summary>
    /// Tier 0：Contracts
    /// </summary>
    public const int Contracts = 0;

    /// <summary>
    /// Tier 0：Runtime
    /// </summary>
    public const int Runtime = 1;

    /// <summary>
    /// Tier 1：Identity
    /// </summary>
    public const int Identity = 10;

    /// <summary>
    /// Tier 1：Tenancy
    /// </summary>
    public const int Tenancy = 11;

    /// <summary>
    /// Tier 1：Organization
    /// </summary>
    public const int Organization = 12;

    /// <summary>
    /// Tier 1：Access
    /// </summary>
    public const int Access = 13;

    /// <summary>
    /// Tier 2：平台能力
    /// </summary>
    public const int Platform = 20;

    /// <summary>
    /// Tier 3：可选模块
    /// </summary>
    /// <remarks>
    /// 秩不小于它的包清单是 Preview（<c>StabilityTests</c>）
    /// </remarks>
    public const int Module = 30;

    /// <summary>
    /// 宿主
    /// </summary>
    public const int Host = 100;
}
