// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Forms;

/// <summary>
/// 表单模块的错误码
/// </summary>
/// <remarks>
/// 格式为 <c>FORMS_&lt;KIND&gt;_&lt;NNN&gt;</c>
/// </remarks>
public static class FormsErrors
{
    /// <summary>
    /// 模板不存在或不属于当前一侧
    /// </summary>
    public const string TemplateNotFound = "FORMS_NOTFOUND_001";

    /// <summary>
    /// 模板没有这个已发布版本
    /// </summary>
    /// <remarks>
    /// 按编码取时还包括模板不存在、已停用或从没发布过
    /// </remarks>
    public const string VersionNotFound = "FORMS_NOTFOUND_002";

    /// <summary>
    /// 流程实例没有单据
    /// </summary>
    public const string RecordNotFound = "FORMS_NOTFOUND_003";

    /// <summary>
    /// 单据里没有这个附件，或它在对查看人隐藏的字段里
    /// </summary>
    public const string AttachmentNotFound = "FORMS_NOTFOUND_004";

    /// <summary>
    /// 本侧已有同编码的模板
    /// </summary>
    public const string TemplateCodeTaken = "FORMS_CONFLICT_001";

    /// <summary>
    /// 模板仍在启用，须先停用才能删除
    /// </summary>
    public const string TemplateEnabled = "FORMS_CONFLICT_002";

    /// <summary>
    /// 草稿与最新的已发布版本相同，没有可发布的改动
    /// </summary>
    public const string NothingToPublish = "FORMS_CONFLICT_003";

    /// <summary>
    /// 并发戳过期：模板在读取之后被改过
    /// </summary>
    public const string StaleTemplate = "FORMS_CONFLICT_004";

    /// <summary>
    /// 单据在读取之后被改过
    /// </summary>
    /// <remarks>
    /// 两个办理人同时提交同一份单据，后到的一方刷新后重试
    /// </remarks>
    public const string StaleRecord = "FORMS_CONFLICT_005";

    /// <summary>
    /// 表单文档不合格式
    /// </summary>
    /// <remarks>
    /// 只做最小的结构校验：<c>schemaVersion</c> 为 1、<c>children</c> 是数组、节点有类型、数据键不空且在所在作用域里唯一
    /// </remarks>
    public const string SchemaInvalid = "FORMS_VALIDATION_001";

    /// <summary>
    /// 提交了模板里没有的字段
    /// </summary>
    public const string FieldUnknown = "FORMS_VALIDATION_002";

    /// <summary>
    /// 字段的值不合模板的规则
    /// </summary>
    /// <remarks>
    /// 值的类型、选项范围、附件的个数与类型，以及必填、必须勾选、长度、范围、正则规则；表达式规则与联动只在前端生效
    /// </remarks>
    public const string FieldInvalid = "FORMS_VALIDATION_003";

    /// <summary>
    /// 列表的筛选或排序字段不受支持
    /// </summary>
    public const string QueryUnsupported = "FORMS_VALIDATION_004";

    /// <summary>
    /// 提交的附件不可用
    /// </summary>
    /// <remarks>
    /// 上传后太久没提交已被清掉，或不是提交人自己经表单上传的
    /// </remarks>
    public const string AttachmentUnavailable = "FORMS_VALIDATION_005";

    /// <summary>
    /// 字段的选项来源用不了
    /// </summary>
    /// <remarks>
    /// 没有这种来源，或本侧没有这本字典、字典已停用；发布模板、提交数据与查选项时核对
    /// </remarks>
    public const string OptionSourceUnknown = "FORMS_VALIDATION_006";

    /// <summary>
    /// 提交了不可写的字段
    /// </summary>
    /// <remarks>
    /// 只读或隐藏的字段提交的值与当前值不同（模板里静态隐藏、禁用或只读的字段同样不可写）
    /// </remarks>
    public const string FieldNotWritable = "FORMS_DENIED_001";
}
