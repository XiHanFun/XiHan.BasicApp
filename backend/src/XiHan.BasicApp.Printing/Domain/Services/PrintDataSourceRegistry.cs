// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Printing;

namespace XiHan.BasicApp.Printing.Domain.Services;

/// <summary>
/// 打印数据源的注册表
/// </summary>
/// <remarks>
/// 单例：构造时收下各包经 <see cref="PrintDataSourceServiceCollectionExtensions.AddPrintDataSource"/> 投进来的全部登记并按 <see cref="PrintDataSourceRules"/> 逐个校验，
/// 编码重复或字段契约不合法即抛出（Feature 把构造登记为启动核对，应用在启动阶段就失败）
/// 运行期贡献的数据源（<see cref="IRuntimePrintDataSources"/>，如插件的）每次列出与查找时合进来，它们安装时已按同一套规则核对过，编码与启动时登记的重了以启动时的为准
/// 设计器经 <c>print-data-sources.list</c> 读目录，模板写入时据此校验数据源编码；解析时不查（前端打印时数据源没登记即报错）
/// </remarks>
public sealed class PrintDataSourceRegistry
{
    private readonly SortedDictionary<string, PrintDataSourceDefinition> _sources = new(StringComparer.Ordinal);

    private readonly IReadOnlyList<IRuntimePrintDataSources> _runtime;

    /// <summary>
    /// 收下全部登记并校验
    /// </summary>
    /// <param name="registrations">各包的登记</param>
    /// <param name="runtime">运行期贡献数据源的来源</param>
    /// <exception cref="ArgumentException">编码、样例或字段契约不合法</exception>
    /// <exception cref="InvalidOperationException">编码重复（后登记的不能静默覆盖已有的字段契约）</exception>
    public PrintDataSourceRegistry(IEnumerable<PrintDataSourceRegistration> registrations, IEnumerable<IRuntimePrintDataSources> runtime)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        ArgumentNullException.ThrowIfNull(runtime);
        _runtime = [.. runtime];
        // 逐个校验后收下，有一个不合规就抛出、让启动失败
        foreach (var registration in registrations)
        {
            Register(registration.Definition);
        }
    }

    /// <summary>
    /// 全部数据源，按编码排序
    /// </summary>
    public IReadOnlyList<PrintDataSourceDefinition> All
        => [.. _sources.Values.Concat(Runtime().Where(d => !_sources.ContainsKey(d.Code))).OrderBy(static d => d.Code, StringComparer.Ordinal)];

    /// <summary>
    /// 按编码查找数据源
    /// </summary>
    /// <param name="code">数据源编码</param>
    /// <returns>没登记为 <see langword="null"/></returns>
    public PrintDataSourceDefinition? Find(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        // 启动时登记的优先，没有再找运行期贡献的
        var trimmed = code.Trim();
        return _sources.GetValueOrDefault(trimmed) ?? Runtime().FirstOrDefault(d => string.Equals(d.Code, trimmed, StringComparison.Ordinal));
    }

    /// <summary>
    /// 数据源是否已登记
    /// </summary>
    /// <param name="code">数据源编码</param>
    public bool IsRegistered(string? code) => Find(code) is not null;

    /// <summary>
    /// 运行期贡献的全部数据源
    /// </summary>
    /// <returns>每次现取，跟着插件的加载与卸载变</returns>
    private IEnumerable<PrintDataSourceDefinition> Runtime() => _runtime.SelectMany(static r => r.PrintDataSources);

    /// <summary>
    /// 校验并收下一个登记
    /// </summary>
    /// <param name="definition">数据源定义</param>
    private void Register(PrintDataSourceDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        // 写错的字段契约在启动时就拦下，不留到打印
        if (PrintDataSourceRules.Problem(definition) is { } problem)
        {
            throw new ArgumentException(problem, nameof(definition));
        }

        // 同一编码登记了两次，后来的不能静默覆盖已有的
        if (!_sources.TryAdd(definition.Code, definition))
        {
            throw new InvalidOperationException($"Print data source '{definition.Code}' is registered more than once.");
        }
    }
}
