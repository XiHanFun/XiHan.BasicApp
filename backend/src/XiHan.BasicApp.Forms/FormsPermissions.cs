// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Forms;

/// <summary>
/// 表单模块的权限码
/// </summary>
/// <remarks>
/// 模板的读、建、改（改草稿、发布、启停）、删；两侧都有，各自维护自己一侧的模板。填表与看单据不要这里的权限，由用表单的一方（流程）判定
/// </remarks>
public static class FormsPermissions
{
    /// <summary>
    /// 查看表单模板
    /// </summary>
    public const string TemplatesRead = "forms.form-templates.read";

    /// <summary>
    /// 新建表单模板
    /// </summary>
    public const string TemplatesCreate = "forms.form-templates.create";

    /// <summary>
    /// 修改表单模板（改草稿、发布、启停）
    /// </summary>
    public const string TemplatesUpdate = "forms.form-templates.update";

    /// <summary>
    /// 删除表单模板
    /// </summary>
    public const string TemplatesDelete = "forms.form-templates.delete";

    /// <summary>
    /// 全部权限描述
    /// </summary>
    public static IReadOnlyList<PermissionDescriptor> All { get; } =
    [
        new(TemplatesRead, "Read form templates", PermissionScope.Both, description: "View the form templates of the caller's side, their drafts and published versions."),
        new(TemplatesCreate, "Create form templates", PermissionScope.Both, audited: true, description: "Create form templates on the caller's side."),
        new(TemplatesUpdate, "Update form templates", PermissionScope.Both, audited: true, description: "Edit drafts, publish new versions, enable and disable form templates."),
        new(TemplatesDelete, "Delete form templates", PermissionScope.Both, audited: true, description: "Delete disabled form templates."),
    ];
}
