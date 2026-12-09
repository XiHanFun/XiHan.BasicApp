// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Forms.Operations.FormTemplates;

namespace XiHan.BasicApp.Forms;

/// <summary>
/// 表单模块登记的字段安全实体
/// </summary>
/// <remarks>
/// 一个实体（表单模板）：列表与详情的读取、新建的只读字段，规则由 Access 的字段安全中间件统一套用；字段按详情响应生成
/// </remarks>
public static class FormsFieldSecurity
{
    /// <summary>
    /// 登记本模块的实体与操作
    /// </summary>
    /// <param name="services">服务集合</param>
    public static void Register(IServiceCollection services)
        => services.AddFieldSecurity("forms", FormsJsonContext.Default, fields => fields
            .Entity<FormTemplateDetailResponse>("forms.form-templates", "forms.templates.title", "forms.templates.fields.")
                .Reads(ListFormTemplates.Id, GetFormTemplate.Id)
                .Creates(CreateFormTemplate.Id)
                .Keyword("templateCode", "templateName", "category", "description"));
}
