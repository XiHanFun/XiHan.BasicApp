// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Pages;

namespace XiHan.BasicApp.Forms;

/// <summary>
/// 表单模块的页面登记
/// </summary>
public static class FormsPages
{
    /// <summary>
    /// 表单模板页
    /// </summary>
    public static PageDescriptor Templates { get; } = new("forms.templates", "/forms/templates", "forms.templates.title", "lucide:clipboard-list", 760, FormsPermissions.TemplatesRead, directory: MenuDirectories.WorkflowCenter);

    /// <summary>
    /// 全部顶层页面
    /// </summary>
    public static IReadOnlyList<PageDescriptor> All { get; } = [Templates];
}
