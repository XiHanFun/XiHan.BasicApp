// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Forms;

/// <summary>
/// 表单模块的消息键
/// </summary>
/// <remarks>
/// 各区域文案在 <c>Localization/&lt;区域&gt;.json</c>。操作说明用约定键 <c>&lt;操作 ID&gt;.description</c>（资源段的 <c>-</c> 换成 <c>_</c>）
/// </remarks>
public static class FormsMessages
{
    /// <summary>
    /// 消息目录名
    /// </summary>
    public const string CatalogName = "basicapp.forms";

    /// <summary>
    /// 操作 <c>form-templates.list</c> 的说明
    /// </summary>
    public const string ListFormTemplatesDescription = "form_templates.list.description";

    /// <summary>
    /// 操作 <c>form-templates.get</c> 的说明
    /// </summary>
    public const string GetFormTemplateDescription = "form_templates.get.description";

    /// <summary>
    /// 操作 <c>form-templates.create</c> 的说明
    /// </summary>
    public const string CreateFormTemplateDescription = "form_templates.create.description";

    /// <summary>
    /// 操作 <c>form-templates.update</c> 的说明
    /// </summary>
    public const string UpdateFormTemplateDescription = "form_templates.update.description";

    /// <summary>
    /// 操作 <c>form-templates.publish</c> 的说明
    /// </summary>
    public const string PublishFormTemplateDescription = "form_templates.publish.description";

    /// <summary>
    /// 操作 <c>form-templates.set-status</c> 的说明
    /// </summary>
    public const string SetFormTemplateStatusDescription = "form_templates.set_status.description";

    /// <summary>
    /// 操作 <c>form-templates.delete</c> 的说明
    /// </summary>
    public const string DeleteFormTemplatesDescription = "form_templates.delete.description";

    /// <summary>
    /// 操作 <c>form-templates.list-versions</c> 的说明
    /// </summary>
    public const string ListFormTemplateVersionsDescription = "form_templates.list_versions.description";

    /// <summary>
    /// 操作 <c>form-templates.get-version</c> 的说明
    /// </summary>
    public const string GetFormTemplateVersionDescription = "form_templates.get_version.description";

    /// <summary>
    /// 操作 <c>form-templates.list-option-sources</c> 的说明
    /// </summary>
    public const string ListFormOptionSourcesDescription = "form_templates.list_option_sources.description";

    /// <summary>
    /// 操作 <c>form-options.list</c> 的说明
    /// </summary>
    public const string ListFormOptionsDescription = "form_options.list.description";

    /// <summary>
    /// 模板不存在
    /// </summary>
    public const string TemplateNotFound = "forms.template.not_found";

    /// <summary>
    /// 模板没有这个版本
    /// </summary>
    public const string VersionNotFound = "forms.template.version_not_found";

    /// <summary>
    /// 按编码取不到可用的已发布版本
    /// </summary>
    public const string TemplateUnavailable = "forms.template.unavailable";

    /// <summary>
    /// 本侧已有同编码的模板
    /// </summary>
    public const string TemplateCodeTaken = "forms.template.code_taken";

    /// <summary>
    /// 模板仍在启用
    /// </summary>
    public const string TemplateEnabled = "forms.template.enabled";

    /// <summary>
    /// 草稿与最新版本相同
    /// </summary>
    public const string NothingToPublish = "forms.template.nothing_to_publish";

    /// <summary>
    /// 模板在读取之后被改过
    /// </summary>
    public const string StaleTemplate = "forms.template.stale";

    /// <summary>
    /// 流程实例没有单据
    /// </summary>
    public const string RecordNotFound = "forms.record.not_found";

    /// <summary>
    /// 单据在读取之后被改过
    /// </summary>
    public const string RecordStale = "forms.record.stale";

    /// <summary>
    /// 表单文档不是合法的 JSON
    /// </summary>
    public const string SchemaSyntax = "forms.schema.syntax";

    /// <summary>
    /// 表单文档的根不是对象
    /// </summary>
    public const string SchemaRoot = "forms.schema.root";

    /// <summary>
    /// 表单文档的格式版本不受支持
    /// </summary>
    public const string SchemaVersion = "forms.schema.schema_version";

    /// <summary>
    /// 表单文档没有 children 数组
    /// </summary>
    public const string SchemaChildren = "forms.schema.children";

    /// <summary>
    /// 表单文档嵌套过深
    /// </summary>
    public const string SchemaTooDeep = "forms.schema.too_deep";

    /// <summary>
    /// 节点类型不受支持
    /// </summary>
    public const string SchemaNodeType = "forms.schema.node_type";

    /// <summary>
    /// 字段的数据键不合文法
    /// </summary>
    public const string SchemaKeyInvalid = "forms.schema.key_invalid";

    /// <summary>
    /// 数据键在同一作用域里重复
    /// </summary>
    public const string SchemaKeyDuplicate = "forms.schema.key_duplicate";

    /// <summary>
    /// 容器没有合法的区域
    /// </summary>
    public const string SchemaRegions = "forms.schema.regions";

    /// <summary>
    /// 发布的表单没有字段
    /// </summary>
    public const string SchemaNoFields = "forms.schema.no_fields";

    /// <summary>
    /// 提交了模板里没有的字段
    /// </summary>
    public const string FieldUnknown = "forms.field.unknown";

    /// <summary>
    /// 提交了不可写的字段
    /// </summary>
    public const string FieldNotWritable = "forms.field.not_writable";

    /// <summary>
    /// 必填字段没有填
    /// </summary>
    public const string FieldRequired = "forms.field.required";

    /// <summary>
    /// 必须勾选的字段没有勾选
    /// </summary>
    public const string FieldAccepted = "forms.field.accepted";

    /// <summary>
    /// 值的类型与字段不符
    /// </summary>
    public const string FieldType = "forms.field.type";

    /// <summary>
    /// 值不在字段的选项里
    /// </summary>
    public const string FieldOption = "forms.field.option";

    /// <summary>
    /// 长度或条数超出范围
    /// </summary>
    public const string FieldLength = "forms.field.length";

    /// <summary>
    /// 数值超出范围
    /// </summary>
    public const string FieldRange = "forms.field.range";

    /// <summary>
    /// 值不合格式
    /// </summary>
    public const string FieldPattern = "forms.field.pattern";

    /// <summary>
    /// 附件超过字段的个数上限
    /// </summary>
    public const string FieldFiles = "forms.field.files";

    /// <summary>
    /// 规则带了作者写的提示
    /// </summary>
    public const string FieldCustom = "forms.field.custom";

    /// <summary>
    /// 字段不收这种类型的附件
    /// </summary>
    public const string AttachmentType = "forms.attachment.type";

    /// <summary>
    /// 提交的附件不可用
    /// </summary>
    public const string AttachmentUnavailable = "forms.attachment.unavailable";

    /// <summary>
    /// 单据里没有这个附件
    /// </summary>
    public const string AttachmentNotFound = "forms.attachment.not_found";

    /// <summary>
    /// 没有这种选项来源
    /// </summary>
    public const string OptionSourceUnknown = "forms.option_source.unknown";

    /// <summary>
    /// 字段的选项来源不存在或已停用
    /// </summary>
    public const string OptionSourceUnavailable = "forms.option_source.unavailable";

    /// <summary>
    /// 选项来源「用户」的显示名
    /// </summary>
    public const string OptionSourceUsers = "forms.option_source.users";

    /// <summary>
    /// 选项来源「部门」的显示名
    /// </summary>
    public const string OptionSourceDepartments = "forms.option_source.departments";

    /// <summary>
    /// 选项来源里字典一组的显示名
    /// </summary>
    public const string OptionSourceDicts = "forms.option_source.dicts";

    /// <summary>
    /// 不支持的筛选
    /// </summary>
    public const string FilterUnsupported = "forms.query.filter_unsupported";

    /// <summary>
    /// 不支持的排序
    /// </summary>
    public const string SortUnsupported = "forms.query.sort_unsupported";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(FormsMessages)));

    /// <summary>
    /// 本模块的消息目录（嵌入的 10 种区域文件）
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
