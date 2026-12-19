// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Queries;

/// <summary>
/// 报表数据集：用户
/// </summary>
/// <remarks>
/// 经用户列表的查询取数，这一侧的范围与数据范围同用户管理页；按用户名排序，导出中心逐页取时行序稳定。字段安全套用户实体 <c>identity.users</c>；不给关键字参数，免得经它按受保护的字段筛选
/// </remarks>
/// <param name="users">用户查询</param>
public sealed class UserReportDataset(UserQueries users) : IReportDataset
{
    /// <summary>
    /// 数据集定义
    /// </summary>
    public static ReportDatasetDefinition Definition { get; } = new(
        "identity.users",
        "用户",
        PermissionScope.Both,
        [IdentityPermissions.UsersRead],
        [
            new("userName", ReportFieldTypes.Text, "用户名"),
            new("displayName", ReportFieldTypes.Text, "显示名"),
            new("realName", ReportFieldTypes.Text, "真实姓名"),
            new("email", ReportFieldTypes.Text, "邮箱"),
            new("phoneNumber", ReportFieldTypes.Text, "手机号"),
            new("gender", ReportFieldTypes.Text, "性别"),
            new("status", ReportFieldTypes.Text, "状态"),
            new("departmentName", ReportFieldTypes.Text, "主部门"),
            new("isExternalMember", ReportFieldTypes.Boolean, "外部成员"),
            new("isLocked", ReportFieldTypes.Boolean, "已锁定"),
            new("twoFactorEnabled", ReportFieldTypes.Boolean, "两步验证"),
            new("lastLoginAt", ReportFieldTypes.DateTime, "最后登录时间"),
            new("createdAt", ReportFieldTypes.DateTime, "创建时间"),
        ],
        [
            new("status", ReportFieldTypes.Text, "状态", Options: Enum.GetNames<UserStatus>()),
        ],
        FieldSecurityEntity: IdentityFieldSecurity.Users);

    /// <inheritdoc />
    public ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(query);
        // 给了状态参数才按它筛；固定按用户名排序，逐页取时行序稳定
        IReadOnlyList<PageFilter> filters = query.Text("status") is { } status ? [new PageFilter("status", "eq", status)] : [];
        return ReportDatasetRows.FromPagesAsync(
            query,
            IdentityJsonContext.Default.UserListItemResponse,
            page => users.ListAsync(new PageRequest { Page = page, Filters = filters, Sorts = [new PageSort("userName")] }, context));
    }
}
