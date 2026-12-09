// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Reporting;

/// <summary>
/// 报表模块登记的授权策略名
/// </summary>
/// <remarks>
/// 两条策略都是「持有其一即可」，由 <c>Infrastructure/AnyPermissionPolicy</c> 实现；数据集自己要的权限码在操作里另行核对
/// </remarks>
public static class ReportingPolicies
{
    /// <summary>
    /// 读数据集目录：持有报表的读取、新建、修改或查看其一
    /// </summary>
    public const string DatasetCatalog = "reporting.dataset-catalog";

    /// <summary>
    /// 取数：持有报表的查看、新建或修改其一（设计器预览与查看页都要取数）
    /// </summary>
    public const string DatasetQuery = "reporting.dataset-query";
}
