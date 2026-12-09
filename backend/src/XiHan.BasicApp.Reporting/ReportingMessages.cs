// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Reporting;

/// <summary>
/// 报表模块的消息键
/// </summary>
/// <remarks>
/// 各区域文案在 <c>Localization/&lt;区域&gt;.json</c>。操作说明用约定键 <c>&lt;操作 ID&gt;.description</c>（资源段的 <c>-</c> 换成 <c>_</c>）
/// </remarks>
public static class ReportingMessages
{
    /// <summary>
    /// 消息目录名
    /// </summary>
    public const string CatalogName = "basicapp.reporting";

    /// <summary>
    /// 操作 <c>reports.list</c> 的说明
    /// </summary>
    public const string ListReportsDescription = "reports.list.description";

    /// <summary>
    /// 操作 <c>reports.get</c> 的说明
    /// </summary>
    public const string GetReportDescription = "reports.get.description";

    /// <summary>
    /// 操作 <c>reports.create</c> 的说明
    /// </summary>
    public const string CreateReportDescription = "reports.create.description";

    /// <summary>
    /// 操作 <c>reports.update</c> 的说明
    /// </summary>
    public const string UpdateReportDescription = "reports.update.description";

    /// <summary>
    /// 操作 <c>reports.publish</c> 的说明
    /// </summary>
    public const string PublishReportDescription = "reports.publish.description";

    /// <summary>
    /// 操作 <c>reports.list-versions</c> 的说明
    /// </summary>
    public const string ListReportVersionsDescription = "reports.list_versions.description";

    /// <summary>
    /// 操作 <c>reports.restore-version</c> 的说明
    /// </summary>
    public const string RestoreReportVersionDescription = "reports.restore_version.description";

    /// <summary>
    /// 操作 <c>reports.set-status</c> 的说明
    /// </summary>
    public const string SetReportStatusDescription = "reports.set_status.description";

    /// <summary>
    /// 操作 <c>reports.delete</c> 的说明
    /// </summary>
    public const string DeleteReportsDescription = "reports.delete.description";

    /// <summary>
    /// 操作 <c>reports.browse</c> 的说明
    /// </summary>
    public const string BrowseReportsDescription = "reports.browse.description";

    /// <summary>
    /// 操作 <c>reports.resolve</c> 的说明
    /// </summary>
    public const string ResolveReportDescription = "reports.resolve.description";

    /// <summary>
    /// 操作 <c>report-datasets.list</c> 的说明
    /// </summary>
    public const string ListReportDatasetsDescription = "report_datasets.list.description";

    /// <summary>
    /// 操作 <c>report-datasets.query</c> 的说明
    /// </summary>
    public const string QueryReportDatasetDescription = "report_datasets.query.description";

    /// <summary>
    /// 操作 <c>report-dataset-rows.list</c> 的说明
    /// </summary>
    public const string ListReportDatasetRowsDescription = "report_dataset_rows.list.description";

    /// <summary>
    /// 报表不存在
    /// </summary>
    public const string ReportNotFound = "reporting.report.not_found";

    /// <summary>
    /// 解析不到可查看的报表
    /// </summary>
    public const string NoUsableReport = "reporting.report.no_usable";

    /// <summary>
    /// 本侧已有同编码的报表
    /// </summary>
    public const string ReportCodeTaken = "reporting.report.code_taken";

    /// <summary>
    /// 报表仍在启用
    /// </summary>
    public const string ReportEnabled = "reporting.report.enabled";

    /// <summary>
    /// 草稿与最新版本相同
    /// </summary>
    public const string NothingToPublish = "reporting.report.nothing_to_publish";

    /// <summary>
    /// 缺少全局管理权限
    /// </summary>
    public const string GlobalManageRequired = "reporting.report.global_manage_required";

    /// <summary>
    /// 全局报表没有向租户开放
    /// </summary>
    public const string GlobalNotOpen = "reporting.report.global_not_open";

    /// <summary>
    /// 报表版本不存在
    /// </summary>
    public const string VersionNotFound = "reporting.version.not_found";

    /// <summary>
    /// 报表定义不是合法的 JSON
    /// </summary>
    public const string ReportJsonSyntax = "reporting.report_json.syntax";

    /// <summary>
    /// 报表定义的根不是对象
    /// </summary>
    public const string ReportJsonRoot = "reporting.report_json.root";

    /// <summary>
    /// 报表定义的格式版本不受支持
    /// </summary>
    public const string ReportJsonSchemaVersion = "reporting.report_json.schema_version";

    /// <summary>
    /// 报表定义没有 id
    /// </summary>
    public const string ReportJsonId = "reporting.report_json.id";

    /// <summary>
    /// 报表主体不是四种之一
    /// </summary>
    public const string ReportJsonBody = "reporting.report_json.body";

    /// <summary>
    /// 报表定义的 datasets 不是数组
    /// </summary>
    public const string ReportJsonDatasets = "reporting.report_json.datasets";

    /// <summary>
    /// 某个数据集不是带 id 的对象
    /// </summary>
    public const string ReportJsonDataset = "reporting.report_json.dataset";

    /// <summary>
    /// 同一数据集出现两次
    /// </summary>
    public const string ReportJsonDatasetDuplicate = "reporting.report_json.dataset_duplicate";

    /// <summary>
    /// 数据集的字段写法不对
    /// </summary>
    public const string ReportJsonFields = "reporting.report_json.fields";

    /// <summary>
    /// 数据集的参数写法不对
    /// </summary>
    public const string ReportJsonParameters = "reporting.report_json.parameters";

    /// <summary>
    /// 报表用到的数据集没有登记
    /// </summary>
    public const string DatasetUnknown = "reporting.dataset.unknown";

    /// <summary>
    /// 报表用到的数据集不在报表这一侧提供
    /// </summary>
    public const string DatasetNotOffered = "reporting.dataset.not_offered";

    /// <summary>
    /// 开放给租户的报表用了只在平台一侧的数据集
    /// </summary>
    public const string DatasetNotForTenants = "reporting.dataset.not_for_tenants";

    /// <summary>
    /// 字段不在数据集的登记里
    /// </summary>
    public const string FieldUnknown = "reporting.dataset.field_unknown";

    /// <summary>
    /// 字段类型与登记的不一致
    /// </summary>
    public const string FieldTypeMismatch = "reporting.dataset.field_type_mismatch";

    /// <summary>
    /// 参数不在数据集的登记里
    /// </summary>
    public const string ParameterNotDeclared = "reporting.dataset.parameter_not_declared";

    /// <summary>
    /// 参数类型或多选与登记的不一致
    /// </summary>
    public const string ParameterTypeMismatch = "reporting.dataset.parameter_type_mismatch";

    /// <summary>
    /// 取数的数据集没有登记
    /// </summary>
    public const string DatasetNotFound = "reporting.dataset.not_found";

    /// <summary>
    /// 数据集不在调用方这一侧提供
    /// </summary>
    public const string DatasetNotOnSide = "reporting.dataset.not_on_side";

    /// <summary>
    /// 缺少数据集要求的权限
    /// </summary>
    public const string DatasetPermissionMissing = "reporting.dataset.permission_missing";

    /// <summary>
    /// 取数超过行数上限
    /// </summary>
    public const string TooManyRows = "reporting.dataset.too_many_rows";

    /// <summary>
    /// 取数传了数据集没有的参数
    /// </summary>
    public const string ParameterUnknown = "reporting.parameter.unknown";

    /// <summary>
    /// 缺少必填参数
    /// </summary>
    public const string ParameterRequired = "reporting.parameter.required";

    /// <summary>
    /// 参数取值不合格
    /// </summary>
    public const string ParameterValueInvalid = "reporting.parameter.value_invalid";

    /// <summary>
    /// 参数同名的字段对调用方受保护
    /// </summary>
    public const string ParameterProtected = "reporting.parameter.protected";

    /// <summary>
    /// 起始日期晚于结束日期
    /// </summary>
    public const string TimeRangeReversed = "reporting.parameter.time_range_reversed";

    /// <summary>
    /// 时间区间超过最大跨度
    /// </summary>
    public const string TimeRangeTooLong = "reporting.parameter.time_range_too_long";

    /// <summary>
    /// 分类不存在或已停用
    /// </summary>
    public const string CategoryInvalid = "reporting.category.invalid";

    /// <summary>
    /// 平台一侧不能用租户作用域
    /// </summary>
    public const string ScopeInvalid = "reporting.scope.invalid";

    /// <summary>
    /// 不支持的筛选
    /// </summary>
    public const string FilterUnsupported = "reporting.query.filter_unsupported";

    /// <summary>
    /// 不支持的排序
    /// </summary>
    public const string SortUnsupported = "reporting.query.sort_unsupported";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(ReportingMessages)));

    /// <summary>
    /// 本模块的消息目录（嵌入的 10 种区域文件）
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
