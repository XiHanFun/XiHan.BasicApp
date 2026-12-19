// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Reporting.Domain.Services;

/// <summary>
/// 报表的两侧规则与写入校验
/// </summary>
/// <remarks>
/// 作用域收口：写只写调用方这一侧（平台一侧即全局报表，还要 <c>reporting.reports.global-manage</c>），别的一侧的报表当作不存在；
/// 分类非空即须是内建字典 <see cref="CategoryDict"/> 里启用的项（没装 Settings 时没有分类可选）
/// </remarks>
/// <param name="reports">报表仓储</param>
/// <param name="permissions">权限判定（全局管理）</param>
/// <param name="dictionaries">字典项读取（Settings 实现）</param>
public sealed class ReportService(IRepository<SysReport, Guid> reports, IPermissionChecker permissions, IEnumerable<IDictItemReader> dictionaries)
{
    /// <summary>
    /// 报表分类的内建字典编码
    /// </summary>
    public const string CategoryDict = "reporting.report-categories";

    /// <summary>
    /// 内建字典的元数据
    /// </summary>
    /// <remarks>
    /// 带四个内建项，运营在字典管理里增改、停用与排序；停用的项不能再选给报表，已归此类的报表照旧
    /// </remarks>
    public static DictDescriptor Categories { get; } = new(
        CategoryDict,
        "报表分类",
        "报表开发",
        "报表中心与数据大屏按它分组：项编码即分类编码，名称是显示名。停用的项不能再选给报表，已归此类的报表照旧",
        [
            new DictItemDescriptor("operations", "运营分析"),
            new DictItemDescriptor("security", "安全审计"),
            new DictItemDescriptor("workflow", "流程分析"),
            new DictItemDescriptor("general", "通用", IsDefault: true),
        ],
        Order: 100);

    /// <summary>
    /// 调用方所在的一侧
    /// </summary>
    /// <remarks>
    /// 租户主体是本租户，平台主体是 <c>platform</c>
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>侧</returns>
    public static string SideOf(InvocationContext context) => SideRows.SideOf(context);

    /// <summary>
    /// 是否为平台一侧
    /// </summary>
    /// <param name="side">侧</param>
    public static bool IsPlatform(string side) => string.Equals(side, TenantIds.Platform, StringComparison.Ordinal);

    /// <summary>
    /// 平台一侧写全局报表要有全局管理权限
    /// </summary>
    /// <remarks>
    /// 租户一侧直接通过；判定本身失败（授予存储不可达等）原样返回
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>能写为成功，缺权限 <c>REPORTING_DENIED_001</c></returns>
    public async ValueTask<Result> EnsureWritableAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 租户写的是自己的报表，操作自身的权限码已经够了；平台写的是全局报表，再查一个权限码
        if (!IsPlatform(SideOf(context)))
        {
            return Result.Success();
        }

        var held = await permissions.HasPermissionAsync(context.GetSecurity(), ReportingPermissions.ReportsGlobalManage, context.CancellationToken).ConfigureAwait(false);
        if (!held.TryGetValue(out var granted))
        {
            return held.Error!;
        }

        return granted ? Result.Success() : Error.Denied(ReportingErrors.GlobalManageRequired, ReportingMessages.GlobalManageRequired);
    }

    /// <summary>
    /// 按 ID 取这一侧自己的报表
    /// </summary>
    /// <param name="id">报表 ID</param>
    /// <param name="side">侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>找到的报表，别的一侧的或不存在即 <c>REPORTING_NOTFOUND_001</c></returns>
    public async ValueTask<Result<SysReport>> FindOwnedAsync(Guid id, string side, CancellationToken cancellationToken)
    {
        // 别的一侧的报表当作不存在，与查不到同样报
        if (!(await reports.FindAsync(id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var report) || !string.Equals(report.OwnerTenantId, side, StringComparison.Ordinal))
        {
            return NotFound(id);
        }

        return report;
    }

    /// <summary>
    /// 这一侧是否已有同编码的报表
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="code">报表编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async ValueTask<bool> CodeTakenAsync(string side, string code, CancellationToken cancellationToken)
        => await reports.CountAsync(EntityQuery.All<SysReport>().Where(new Specification<SysReport>(r => r.OwnerTenantId == side && r.ReportCode == code)), cancellationToken).ConfigureAwait(false) > 0;

    /// <summary>
    /// 规整并核对分类
    /// </summary>
    /// <param name="code">分类编码</param>
    /// <param name="current">报表现有的分类：沿用它时即使已停用也照旧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>空白即没有分类，不是启用的项即 <c>REPORTING_VALIDATION_005</c></returns>
    public async ValueTask<Result<Maybe<string>>> CategoryOfAsync(string? code, string? current, CancellationToken cancellationToken)
    {
        // 分类可以不选
        if (string.IsNullOrWhiteSpace(code))
        {
            return Maybe.None<string>();
        }

        var trimmed = code.Trim();
        // 没改分类就不核对：分类后来停用了，报表照样能保存
        if (string.Equals(trimmed, current, StringComparison.Ordinal))
        {
            return Maybe.Some(trimmed);
        }

        // 换了分类，新的须是字典里启用的项；没装 Settings 就没有字典，哪个分类都不成立
        var items = dictionaries.FirstOrDefault() is { } reader
            ? await reader.PlatformItemsAsync(CategoryDict, cancellationToken).ConfigureAwait(false)
            : [];
        return items.Any(i => !i.Disabled && string.Equals(i.Code, trimmed, StringComparison.Ordinal))
            ? Maybe.Some(trimmed)
            : Error.Validation(ReportingErrors.CategoryInvalid, ReportingMessages.CategoryInvalid, MessageArguments.Of(("category", trimmed)));
    }

    /// <summary>
    /// 报表不存在
    /// </summary>
    /// <param name="id">报表 ID</param>
    public static Error NotFound(Guid id) => Error.NotFound(ReportingErrors.ReportNotFound, ReportingMessages.ReportNotFound, MessageArguments.Of(("id", id)));

    /// <summary>
    /// 去掉首尾空白，空白即 <see langword="null"/>
    /// </summary>
    /// <param name="value">原值</param>
    public static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// 数据集编码清单拆成集合
    /// </summary>
    /// <param name="codes">逗号分隔的编码</param>
    public static IReadOnlyList<string> DatasetCodesOf(string? codes)
        => string.IsNullOrEmpty(codes) ? [] : codes.Split(',', StringSplitOptions.RemoveEmptyEntries);
}
