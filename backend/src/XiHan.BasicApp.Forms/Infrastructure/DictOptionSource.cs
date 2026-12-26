// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Infrastructure;

/// <summary>
/// 选项来自字典（<c>dict:字典编码</c>）
/// </summary>
/// <remarks>
/// 单据里存字典项编码。本侧没有这本字典就用平台的；停用的字典与停用的项都不能再选，已经选过的照样给出名称
/// </remarks>
/// <param name="readers">字典读取（没装 Settings 时没有实现）</param>
public sealed class DictOptionSource(IEnumerable<IDictItemReader> readers) : IFormOptionSource
{
    private readonly IDictItemReader? _reader = readers.FirstOrDefault();

    /// <inheritdoc />
    public string Kind => "dict";

    /// <inheritdoc />
    public async Task<IReadOnlyList<FormOptionSourceInfo>> SourcesAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_reader is null)
        {
            return [];
        }

        var dicts = await _reader.DictsAsync(SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false);
        return dicts.Select(d => new FormOptionSourceInfo($"{Kind}:{d.Code}", d.Name, FormsMessages.OptionSourceDicts.L())).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FormOption>> ListAsync(string argument, string? keyword, InvocationContext context)
        => OptionTree.Search((await OptionsAsync(argument, context).ConfigureAwait(false)).Where(static o => !o.Disabled), keyword);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FormOption>> FindAsync(string argument, IReadOnlyCollection<string> values, InvocationContext context)
        => OptionTree.Pick(await OptionsAsync(argument, context).ConfigureAwait(false), values);

    /// <summary>
    /// 一本字典的全部选项
    /// </summary>
    /// <param name="code">字典编码</param>
    /// <param name="context">调用上下文</param>
    /// <returns>选项，字典停用时每一项都算停用；没有这本字典时为空</returns>
    private async Task<IReadOnlyList<FormOption>> OptionsAsync(string code, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_reader is null || string.IsNullOrWhiteSpace(code) || await _reader.FindAsync(SideRows.SideOf(context), code, context.CancellationToken).ConfigureAwait(false) is not { } dict)
        {
            return [];
        }

        return OptionTree.WithPaths(dict.Items.Select(i => new FormOption(i.Code, i.Name, i.ParentCode, Disabled: dict.Disabled || i.Disabled)).ToList());
    }
}
