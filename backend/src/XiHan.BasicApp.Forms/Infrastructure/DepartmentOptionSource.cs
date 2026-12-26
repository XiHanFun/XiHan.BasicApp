// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.Organization;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Infrastructure;

/// <summary>
/// 选项是本租户的部门（<c>departments</c>）
/// </summary>
/// <remarks>
/// 单据里存部门编码，与流程条件、审批人规则一致。停用的部门不能再选，已经选过的照样给出名称；平台一侧没有组织，不提供这种来源
/// </remarks>
/// <param name="organization">组织目录</param>
public sealed class DepartmentOptionSource(IOrganizationDirectory organization) : IFormOptionSource
{
    /// <inheritdoc />
    public string Kind => "departments";

    /// <inheritdoc />
    public Task<IReadOnlyList<FormOptionSourceInfo>> SourcesAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Task.FromResult<IReadOnlyList<FormOptionSourceInfo>>(TenantIds.IsPlatform(SideRows.SideOf(context)) ? [] : [new(Kind, FormsMessages.OptionSourceDepartments.L())]);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FormOption>> ListAsync(string argument, string? keyword, InvocationContext context)
        => OptionTree.Search((await OptionsAsync(context).ConfigureAwait(false)).Where(static o => !o.Disabled), keyword);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FormOption>> FindAsync(string argument, IReadOnlyCollection<string> values, InvocationContext context)
        => OptionTree.Pick(await OptionsAsync(context).ConfigureAwait(false), values);

    /// <summary>
    /// 本租户的全部部门
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>选项，含停用的</returns>
    private async Task<IReadOnlyList<FormOption>> OptionsAsync(InvocationContext context)
    {
        var departments = await organization.DepartmentsAsync(context).ConfigureAwait(false);
        // 组织目录按 ID 记上级，单据按编码存，换成编码
        var codes = departments.ToDictionary(static d => d.Id, static d => d.Code);
        return OptionTree.WithPaths(departments
            .Select(d => new FormOption(d.Code, d.Name, d.ParentId is { } parent && codes.TryGetValue(parent, out var code) ? code : null, Disabled: !d.IsActive))
            .ToList());
    }
}
