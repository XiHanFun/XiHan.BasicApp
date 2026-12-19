// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Plugins.Protocol.V1;

namespace CrmPlugin;

/// <summary>
/// 随握手交给宿主的消息目录
/// </summary>
/// <remarks>
/// 宿主按它翻译插件的失败、权限码的显示名与接口文档的标题；接口文档的分组名与资源标签名缺了宿主不加载插件。源语言 en-US 必须有
/// </remarks>
internal static class CrmCatalog
{
    /// <summary>
    /// 目录名
    /// </summary>
    public const string Name = "crm";

    /// <summary>
    /// 英文模板
    /// </summary>
    private static readonly Dictionary<string, string> _english = new(StringComparer.Ordinal)
    {
        ["crm.customer.name_required"] = "The customer name is required.",
        ["crm.customer.not_found"] = "Customer '{id}' was not found.",
        ["crm.discount.percent_out_of_range"] = "The discount must be between 1% and {max}%.",
        ["crm.discount.submitter_unknown"] = "The submitter is unknown: the host did not pass the caller of this call.",
        ["crm.discount.not_found"] = "Discount request '{id}' was not found.",
        ["crm_customers.list.title"] = "List customers",
        ["crm_customers.create.title"] = "Create a customer",
        ["crm_customers.update.title"] = "Update a customer",
        ["crm_customers.delete.title"] = "Delete a customer",
        ["crm_customers.recent.title"] = "Recent customers",
        ["crm_activities.list.title"] = "List activities",
        ["crm_discounts.list.title"] = "List discount requests",
        ["crm_discounts.create.title"] = "Submit a discount request",
        ["crm_discounts.approval_data.title"] = "Discount request for an approval",
        ["crm_discounts.approval_outcome.title"] = "Write back the approval outcome",
        ["crm_discounts.approval_aborted.title"] = "Write back an aborted approval",
        ["crm.widgets.recent.title"] = "Recent customers",
        ["crm.widgets.recent.description"] = "The latest customers of the current tenant, from the sample CRM plugin.",
        ["openapi.groups.crm.name"] = "CRM",
        ["openapi.groups.crm.description"] = "Customers of the sample CRM plugin, kept per tenant.",
        ["openapi.tags.crm_customers.name"] = "Customers",
        ["openapi.tags.crm_customers.description"] = "Customers of the current tenant.",
        ["openapi.tags.crm_activities.name"] = "Activities",
        ["openapi.tags.crm_activities.description"] = "What happened around the customers of the current tenant, such as users created in the host.",
        ["openapi.tags.crm_discounts.name"] = "Discount requests",
        ["openapi.tags.crm_discounts.description"] = "Discount requests of the current tenant, approved through the approvals of the host.",
        ["permissions.crm.crm_customers.read.name"] = "Read customers",
        ["permissions.crm.crm_customers.read.description"] = "View the customers of the current tenant.",
        ["permissions.crm.crm_customers.create.name"] = "Create customers",
        ["permissions.crm.crm_customers.create.description"] = "Add customers to the current tenant.",
        ["permissions.crm.crm_customers.update.name"] = "Update customers",
        ["permissions.crm.crm_customers.update.description"] = "Change the name and email of customers in the current tenant.",
        ["permissions.crm.crm_customers.delete.name"] = "Delete customers",
        ["permissions.crm.crm_customers.delete.description"] = "Remove customers from the current tenant.",
        ["permissions.crm.crm_discounts.read.name"] = "Read discount requests",
        ["permissions.crm.crm_discounts.read.description"] = "View the discount requests of the current tenant.",
        ["permissions.crm.crm_discounts.create.name"] = "Submit discount requests",
        ["permissions.crm.crm_discounts.create.description"] = "Submit discount requests for approval.",
    };

    /// <summary>
    /// 简体中文模板
    /// </summary>
    private static readonly Dictionary<string, string> _chinese = new(StringComparer.Ordinal)
    {
        ["crm.customer.name_required"] = "客户名称不能为空。",
        ["crm.customer.not_found"] = "客户 '{id}' 不存在。",
        ["crm.discount.percent_out_of_range"] = "折扣要在 1% 到 {max}% 之间。",
        ["crm.discount.submitter_unknown"] = "不知道提交人：宿主没有交来这次调用的调用方。",
        ["crm.discount.not_found"] = "折扣申请 '{id}' 不存在。",
        ["crm_customers.list.title"] = "列出客户",
        ["crm_customers.create.title"] = "新建客户",
        ["crm_customers.update.title"] = "修改客户",
        ["crm_customers.delete.title"] = "删除客户",
        ["crm_customers.recent.title"] = "最近的客户",
        ["crm_activities.list.title"] = "列出动态",
        ["crm_discounts.list.title"] = "列出折扣申请",
        ["crm_discounts.create.title"] = "提交折扣申请",
        ["crm_discounts.approval_data.title"] = "审批用的折扣申请",
        ["crm_discounts.approval_outcome.title"] = "回写审批结论",
        ["crm_discounts.approval_aborted.title"] = "回写审批中止",
        ["crm.widgets.recent.title"] = "最近的客户",
        ["crm.widgets.recent.description"] = "当前租户最后加进来的客户，来自示例客户管理插件。",
        ["openapi.groups.crm.name"] = "客户管理",
        ["openapi.groups.crm.description"] = "示例客户管理插件的客户，按租户分开。",
        ["openapi.tags.crm_customers.name"] = "客户",
        ["openapi.tags.crm_customers.description"] = "当前租户的客户。",
        ["openapi.tags.crm_activities.name"] = "动态",
        ["openapi.tags.crm_activities.description"] = "当前租户客户管理的动态，如宿主里建了用户。",
        ["openapi.tags.crm_discounts.name"] = "折扣申请",
        ["openapi.tags.crm_discounts.description"] = "当前租户的折扣申请，经宿主的审批流审批。",
        ["permissions.crm.crm_customers.read.name"] = "查看客户",
        ["permissions.crm.crm_customers.read.description"] = "查看当前租户的客户。",
        ["permissions.crm.crm_customers.create.name"] = "新建客户",
        ["permissions.crm.crm_customers.create.description"] = "给当前租户添加客户。",
        ["permissions.crm.crm_customers.update.name"] = "修改客户",
        ["permissions.crm.crm_customers.update.description"] = "修改当前租户客户的名称与邮箱。",
        ["permissions.crm.crm_customers.delete.name"] = "删除客户",
        ["permissions.crm.crm_customers.delete.description"] = "从当前租户删除客户。",
        ["permissions.crm.crm_discounts.read.name"] = "查看折扣申请",
        ["permissions.crm.crm_discounts.read.description"] = "查看当前租户的折扣申请。",
        ["permissions.crm.crm_discounts.create.name"] = "提交折扣申请",
        ["permissions.crm.crm_discounts.create.description"] = "提交折扣申请等待审批。",
    };

    /// <summary>
    /// 建出目录
    /// </summary>
    public static MessageCatalog Create()
    {
        var catalog = new MessageCatalog { Name = Name };
        catalog.Locales.Add(Locale("en-US", _english));
        catalog.Locales.Add(Locale("zh-CN", _chinese));
        return catalog;
    }

    /// <summary>
    /// 一种区域的模板
    /// </summary>
    /// <param name="locale">区域，如 <c>zh-CN</c></param>
    /// <param name="templates">消息键到模板</param>
    /// <returns>这个区域的全部模板</returns>
    private static LocaleTemplates Locale(string locale, Dictionary<string, string> templates)
    {
        var result = new LocaleTemplates { Locale = locale };
        result.Templates.Add(templates);
        return result;
    }
}
