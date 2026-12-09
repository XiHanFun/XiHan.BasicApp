// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Reporting;

/// <summary>
/// 报表模块的错误码
/// </summary>
/// <remarks>
/// 格式为 <c>REPORTING_&lt;KIND&gt;_&lt;NNN&gt;</c>。并发戳过期由框架仓储报（<c>PERSISTENCE_CONFLICT_*</c>）
/// </remarks>
public static class ReportingErrors
{
    /// <summary>
    /// 报表不存在或不属于当前一侧
    /// </summary>
    public const string ReportNotFound = "REPORTING_NOTFOUND_001";

    /// <summary>
    /// 按编码解析不到已发布且启用的报表
    /// </summary>
    public const string NoUsableReport = "REPORTING_NOTFOUND_002";

    /// <summary>
    /// 报表版本不存在
    /// </summary>
    public const string VersionNotFound = "REPORTING_NOTFOUND_003";

    /// <summary>
    /// 数据集没有登记
    /// </summary>
    public const string DatasetNotFound = "REPORTING_NOTFOUND_004";

    /// <summary>
    /// 本侧已有同编码的报表
    /// </summary>
    public const string ReportCodeTaken = "REPORTING_CONFLICT_001";

    /// <summary>
    /// 报表仍在启用，须先停用才能删除
    /// </summary>
    public const string ReportEnabled = "REPORTING_CONFLICT_002";

    /// <summary>
    /// 草稿与最新版本相同，没有可发布的改动
    /// </summary>
    public const string NothingToPublish = "REPORTING_CONFLICT_003";

    /// <summary>
    /// 列表不支持该筛选或排序
    /// </summary>
    public const string QueryUnsupported = "REPORTING_VALIDATION_001";

    /// <summary>
    /// 报表定义 JSON 不合格式
    /// </summary>
    public const string ReportJsonInvalid = "REPORTING_VALIDATION_002";

    /// <summary>
    /// 报表用到的数据集、字段或参数与登记的不一致
    /// </summary>
    public const string DatasetMismatch = "REPORTING_VALIDATION_003";

    /// <summary>
    /// 平台一侧不能用租户作用域
    /// </summary>
    public const string ScopeInvalid = "REPORTING_VALIDATION_004";

    /// <summary>
    /// 分类不存在或已停用
    /// </summary>
    public const string CategoryInvalid = "REPORTING_VALIDATION_005";

    /// <summary>
    /// 数据集参数缺少或取值不合格
    /// </summary>
    public const string ParameterInvalid = "REPORTING_VALIDATION_006";

    /// <summary>
    /// 取数超过行数上限
    /// </summary>
    public const string TooManyRows = "REPORTING_VALIDATION_007";

    /// <summary>
    /// 开放给租户的全局报表用了只在平台一侧的数据集
    /// </summary>
    public const string DatasetNotForTenants = "REPORTING_VALIDATION_008";

    /// <summary>
    /// 维护平台全局报表缺少全局管理权限
    /// </summary>
    public const string GlobalManageRequired = "REPORTING_DENIED_001";

    /// <summary>
    /// 全局报表没有向租户开放或已停用
    /// </summary>
    public const string GlobalNotOpen = "REPORTING_DENIED_002";

    /// <summary>
    /// 缺少数据集要求的权限
    /// </summary>
    public const string DatasetPermissionMissing = "REPORTING_DENIED_003";

    /// <summary>
    /// 数据集不在调用方这一侧提供
    /// </summary>
    public const string DatasetNotOnSide = "REPORTING_DENIED_004";

    /// <summary>
    /// 按调用方受保护的字段筛选
    /// </summary>
    public const string ParameterProtected = "REPORTING_DENIED_005";
}
