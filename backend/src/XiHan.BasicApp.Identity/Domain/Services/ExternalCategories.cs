// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Settings;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 外部主体的类别
/// </summary>
/// <remarks>
/// 类别是平台内建字典 <see cref="ExternalAccounts.CategoryDict"/> 的项，运营在字典管理里增改、停用与排序，主体按项编码引用
/// 本包只登记字典不登记项：业务包要依赖某个类别时，由运营建同编码的项
/// 停用的项不能再选给主体，已归此类的主体照旧、首页也照旧；字典停用或没装 Settings 时没有类别
/// </remarks>
/// <param name="readers">字典项读取（Settings 实现）</param>
public sealed class ExternalCategories(IEnumerable<IDictItemReader> readers)
{
    /// <summary>
    /// 内建字典的元数据
    /// </summary>
    public static DictDescriptor Dict { get; } = new(
        ExternalAccounts.CategoryDict,
        "外部主体类别",
        "身份认证",
        "外部主体的类别：项编码即类别编码，名称是显示名，附加值是这类外部账号登录后的首页路由（留空用缺省首页）。停用的项不能再选给主体，已归此类的主体照旧",
        [],
        Order: 100);

    /// <summary>
    /// 全部类别
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按字典里的次序，停用的也在内</returns>
    public async Task<IReadOnlyList<DictItemValue>> ListAsync(CancellationToken cancellationToken)
        => readers.FirstOrDefault() is { } reader
            ? await reader.PlatformItemsAsync(ExternalAccounts.CategoryDict, cancellationToken).ConfigureAwait(false)
            : [];

    /// <summary>
    /// 一个类别
    /// </summary>
    /// <param name="code">类别编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>字典里没有这个编码即 <see langword="null"/></returns>
    public async Task<DictItemValue?> FindAsync(string code, CancellationToken cancellationToken)
        => (await ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(i => string.Equals(i.Code, code, StringComparison.Ordinal));

    /// <summary>
    /// 一个类别的首页
    /// </summary>
    /// <param name="code">类别编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>没有这个类别或没填首页即 <see langword="null"/></returns>
    public async Task<string?> HomePathAsync(string code, CancellationToken cancellationToken)
        => await FindAsync(code, cancellationToken).ConfigureAwait(false) is { } category ? HomePathOf(category) : null;

    /// <summary>
    /// 类别的首页
    /// </summary>
    /// <param name="category">类别，首页写在字典项的附加值里</param>
    /// <returns>附加值为空即 <see langword="null"/></returns>
    public static string? HomePathOf(DictItemValue category)
    {
        ArgumentNullException.ThrowIfNull(category);
        return string.IsNullOrWhiteSpace(category.Value) ? null : category.Value.Trim();
    }
}
