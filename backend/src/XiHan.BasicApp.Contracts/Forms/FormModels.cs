// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;

namespace XiHan.BasicApp.Contracts.Forms;

/// <summary>
/// 表单模板的一个已发布版本
/// </summary>
/// <param name="Id">模板 ID</param>
/// <param name="Code">模板编码</param>
/// <param name="Name">模板名称</param>
/// <param name="Category">分类</param>
/// <param name="Version">版本</param>
/// <param name="Schema">表单设计器的文档（JSON 文本）</param>
/// <param name="Fields">顶层的数据字段</param>
public sealed record FormTemplateInfo(Guid Id, string Code, string Name, string? Category, int Version, string Schema, IReadOnlyList<FormFieldInfo> Fields);

/// <summary>
/// 表单模板最新的已发布版本的摘要
/// </summary>
/// <param name="Id">模板 ID</param>
/// <param name="Code">模板编码</param>
/// <param name="Name">模板名称</param>
/// <param name="Category">分类</param>
/// <param name="Version">最新的已发布版本</param>
/// <param name="Fields">顶层的数据字段</param>
public sealed record FormTemplateSummary(Guid Id, string Code, string Name, string? Category, int Version, IReadOnlyList<FormFieldInfo> Fields);

/// <summary>
/// 表单的一个顶层数据字段
/// </summary>
/// <remarks>
/// 放在栅格、标签页等布局容器里的字段也算顶层；子表单与子表整体是一个字段，行里的字段随它
/// </remarks>
/// <param name="Key">数据键</param>
/// <param name="Kind">种类（如 <c>text</c>、<c>subtable</c>）</param>
/// <param name="Label">标签（没写时是数据键）</param>
/// <param name="IsList">是否为子表单或子表（值是行的列表）</param>
public sealed record FormFieldInfo(string Key, string Kind, string Label, bool IsList);

/// <summary>
/// 字段对办理人的权限
/// </summary>
public enum FormFieldAccess
{
    /// <summary>
    /// 可写
    /// </summary>
    Write = 1,

    /// <summary>
    /// 只读
    /// </summary>
    Read = 2,

    /// <summary>
    /// 隐藏：不给值
    /// </summary>
    Hidden = 3,
}

/// <summary>
/// 一个节点上的字段权限
/// </summary>
/// <param name="Default">没单独配的字段的权限</param>
/// <param name="Fields">按数据键单独配的权限</param>
public sealed record FormAccess(FormFieldAccess Default, IReadOnlyDictionary<string, FormFieldAccess> Fields)
{
    /// <summary>
    /// 全部只读
    /// </summary>
    public static FormAccess ReadOnly { get; } = new(FormFieldAccess.Read, new Dictionary<string, FormFieldAccess>());

    /// <summary>
    /// 一个字段的权限
    /// </summary>
    /// <param name="key">数据键</param>
    /// <returns>权限</returns>
    public FormFieldAccess Of(string key) => Fields.TryGetValue(key, out var access) ? access : Default;

    /// <summary>
    /// 去掉隐藏字段后的数据
    /// </summary>
    /// <param name="data">整份数据</param>
    /// <returns>办理人能看的数据（新对象）</returns>
    public JsonObject Visible(JsonObject data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var visible = new JsonObject();
        // 隐藏的键连同值都不带出去，没单独配的按缺省权限算。值要复制一份：一个 JSON 节点只能挂在一个父对象上
        foreach (var (key, value) in data)
        {
            if (Of(key) != FormFieldAccess.Hidden)
            {
                visible[key] = value?.DeepClone();
            }
        }

        return visible;
    }
}

/// <summary>
/// 往文件字段上传的一个附件
/// </summary>
/// <param name="Field">字段的数据键；在子表单或子表里的从外到内用点连起来，如 <c>items.receipt</c></param>
/// <param name="Content">内容</param>
/// <param name="FileName">原始文件名</param>
/// <param name="ContentType">上传方给的内容类型，没有为空</param>
public sealed record FormAttachmentUpload(string Field, Stream Content, string FileName, string? ContentType);

/// <summary>
/// 要建的单据
/// </summary>
/// <param name="InstanceId">流程实例</param>
/// <param name="DefinitionName">流程定义名</param>
/// <param name="Template">所用的模板版本</param>
/// <param name="Title">标题</param>
/// <param name="Data">整份数据</param>
/// <param name="SubmitterId">提交人</param>
public sealed record FormRecordDraft(Guid InstanceId, string DefinitionName, FormTemplateInfo Template, string Title, JsonObject Data, Guid SubmitterId);

/// <summary>
/// 一张单据
/// </summary>
/// <param name="Id">单据 ID</param>
/// <param name="TemplateId">模板 ID</param>
/// <param name="TemplateCode">模板编码</param>
/// <param name="TemplateName">模板名称</param>
/// <param name="TemplateVersion">所用的模板版本</param>
/// <param name="Schema">那个版本的表单设计器文档（JSON 文本）</param>
/// <param name="Title">标题</param>
/// <param name="Data">整份数据</param>
/// <param name="SubmittedAt">提交时间</param>
public sealed record FormRecordInfo(Guid Id, Guid TemplateId, string TemplateCode, string TemplateName, int TemplateVersion, string Schema, string Title, JsonObject Data, DateTimeOffset SubmittedAt);
