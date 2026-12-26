// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Domain.Services;

/// <summary>
/// 按来源名查选项，并核对单据里选的值（作用域）
/// </summary>
/// <remarks>
/// 来源名是 <c>种类</c> 或 <c>种类:参数</c>，按种类找到登记的 <see cref="IFormOptionSource"/>
/// 单据里存的是选项的值：新选的值须在来源里且没有停用；单据里原来就有的不再核对，来源后来停用或改过也不耽误办理
/// </remarks>
/// <param name="sources">登记的来源</param>
public sealed class FormOptionCatalog(IEnumerable<IFormOptionSource> sources)
{
    private const char PathSeparator = '\u001f';

    private readonly IReadOnlyList<IFormOptionSource> _sources = [.. sources];

    /// <summary>
    /// 本侧能选用的来源
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>来源清单，按登记的先后</returns>
    public async Task<IReadOnlyList<FormOptionSourceInfo>> SourcesAsync(InvocationContext context)
    {
        var all = new List<FormOptionSourceInfo>();
        foreach (var source in _sources)
        {
            all.AddRange(await source.SourcesAsync(context).ConfigureAwait(false));
        }

        return all;
    }

    /// <summary>
    /// 查一个来源的选项
    /// </summary>
    /// <param name="name">来源名</param>
    /// <param name="keyword">关键字，为空即不筛</param>
    /// <param name="values">字段现有的值，停用或没查到的也要带回名称</param>
    /// <param name="context">调用上下文</param>
    /// <returns>能选的选项，后面接上现有的值；没有这种来源 <c>FORMS_VALIDATION_006</c></returns>
    public async Task<Result<IReadOnlyList<FormOption>>> ListAsync(string name, string? keyword, IReadOnlyCollection<string> values, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(values);
        if (Resolve(name) is not { } found)
        {
            return Error.Validation(FormsErrors.OptionSourceUnknown, FormsMessages.OptionSourceUnknown, MessageArguments.Of(("source", name)));
        }

        var options = (await found.Source.ListAsync(found.Argument, keyword, context).ConfigureAwait(false)).ToList();
        // 现有的值不在能选的里（停用了，或被关键字、条数挡住），单独找回来，界面才显示得出名称
        var missing = values.Except(options.Select(static o => o.Value), StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            options.AddRange(await found.Source.FindAsync(found.Argument, missing, context).ConfigureAwait(false));
        }

        return options;
    }

    /// <summary>
    /// 核对模板用到的来源都能用
    /// </summary>
    /// <param name="schema">模板</param>
    /// <param name="context">调用上下文</param>
    /// <returns>第一个用不了的 <c>FORMS_VALIDATION_006</c>，全部能用即成功</returns>
    public async Task<Result> CheckSourcesAsync(FormSchema schema, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var used = Used(schema.Fields).ToList();
        // 没有字段从来源取选项，不用列来源
        if (used.Count == 0)
        {
            return Result.Success();
        }

        var available = (await SourcesAsync(context).ConfigureAwait(false)).Select(static s => s.Source).ToHashSet(StringComparer.Ordinal);
        return used.Find(f => !available.Contains(f.OptionSource!)) is { } broken ? Unavailable(broken.Label, broken.OptionSource!) : Result.Success();
    }

    /// <summary>
    /// 核对新选的值在来源里
    /// </summary>
    /// <remarks>
    /// 在合并之后调：值的形状与不可写的字段都已核对过，这里只看可写的字段
    /// </remarks>
    /// <param name="schema">模板</param>
    /// <param name="access">提交人的字段权限</param>
    /// <param name="data">合并后的整份数据</param>
    /// <param name="existing">单据里原来的数据，发起时还没有单据，为空</param>
    /// <param name="context">调用上下文</param>
    /// <returns>第一个选不了的 <c>FORMS_VALIDATION_003</c>，来源没了 <c>FORMS_VALIDATION_006</c>，全部可选即成功</returns>
    public async Task<Result> CheckValuesAsync(FormSchema schema, FormAccess access, JsonObject data, JsonObject? existing, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(data);
        // 第一步：收集新选的值，单据里同一个字段原来就有的不算
        var picks = new List<OptionPick>();
        foreach (var field in schema.Fields.Where(f => FormValues.Writable(f, access)))
        {
            var before = new List<OptionPick>();
            Collect(field, existing?[field.Key], field.Label, before);
            var known = before.Select(static p => (p.Field, p.Key)).ToHashSet();
            var after = new List<OptionPick>();
            Collect(field, data[field.Key], field.Label, after);
            picks.AddRange(after.Where(p => !known.Contains((p.Field, p.Key))));
        }

        // 第二步：同一个来源的值合在一起查一次，再逐个核对
        foreach (var group in picks.GroupBy(static p => p.Field.OptionSource!, StringComparer.Ordinal))
        {
            if (Resolve(group.Key) is not { } found)
            {
                return Unavailable(group.First().Label, group.Key);
            }

            var values = group.SelectMany(static p => p.Path).Distinct(StringComparer.Ordinal).ToList();
            var options = new Dictionary<string, FormOption>(StringComparer.Ordinal);
            foreach (var option in await found.Source.FindAsync(found.Argument, values, context).ConfigureAwait(false))
            {
                options.TryAdd(option.Value, option);
            }

            if (group.FirstOrDefault(p => !Selectable(p.Path, options)) is { } broken)
            {
                return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldOption, MessageArguments.Of(("field", broken.Label)));
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 从来源取选项的字段，含子表单与子表里的
    /// </summary>
    /// <param name="fields">同一层的字段</param>
    /// <returns>写了选项来源的字段</returns>
    private static IEnumerable<FormSchemaField> Used(IReadOnlyList<FormSchemaField> fields)
        => fields.SelectMany(static f => f.Rows is { } rows ? Used(rows) : f.OptionSource is null ? [] : [f]);

    /// <summary>
    /// 收集一个字段选了的值
    /// </summary>
    /// <param name="field">字段</param>
    /// <param name="value">字段的值，没填时为空</param>
    /// <param name="label">报错时显示的名称，行里的字段带上行号</param>
    /// <param name="picks">收集的结果，往里追加</param>
    private static void Collect(FormSchemaField field, JsonNode? value, string label, List<OptionPick> picks)
    {
        if (field.Rows is { } rowFields)
        {
            var rows = value as JsonArray ?? [];
            for (var i = 0; i < rows.Count; i++)
            {
                if (rows[i] is not JsonObject row)
                {
                    continue;
                }

                // 行里锁住的字段填表的人改不了，合并时已对过
                foreach (var rowField in rowFields.Where(static f => !f.Locked))
                {
                    Collect(rowField, row[rowField.Key], $"{FormValues.RowLabel(label, i)} · {rowField.Label}", picks);
                }
            }

            return;
        }

        // 可提及文本存的是整段正文，来源只给输入时的候选
        if (field.OptionSource is null || field.Kind == FormSchema.MentionKind)
        {
            return;
        }

        picks.AddRange(PathsOf(field, value).Select(path => new OptionPick(field, label, path)));
    }

    /// <summary>
    /// 值里选了哪些选项
    /// </summary>
    /// <remarks>
    /// 级联选择的一个值是一条从上级到下级的路径，多选时是路径的列表；其余控件一个值就是只有一级的路径
    /// </remarks>
    /// <param name="field">字段</param>
    /// <param name="value">字段的值，没填时为空</param>
    /// <returns>选中的路径；级联里认不出路径的一项给空路径，核对时当作不可选</returns>
    private static IEnumerable<IReadOnlyList<string>> PathsOf(FormSchemaField field, JsonNode? value)
    {
        if (field.Kind != FormSchema.CascaderKind)
        {
            return FormValues.Strings(value).Where(static v => v.Length > 0).Select(static v => (IReadOnlyList<string>)[v]);
        }

        // 单选：没选时是空数组，不算一条路径
        if (field.Shape == FieldShape.TextList)
        {
            var path = FormValues.Strings(value).ToList();
            return path.Count == 0 ? [] : [path];
        }

        return (value as JsonArray ?? []).Select(static item => item is JsonArray path && path.All(static v => v?.GetValueKind() == JsonValueKind.String)
            ? FormValues.Strings(path).ToList()
            : (IReadOnlyList<string>)[]);
    }

    /// <summary>
    /// 一条路径能不能选
    /// </summary>
    /// <param name="path">从上级到下级的值</param>
    /// <param name="options">来源里找到的选项，按值索引</param>
    /// <returns>每一级都在来源里、上下级对得上，且选中的那一级没有停用为真</returns>
    private static bool Selectable(IReadOnlyList<string> path, Dictionary<string, FormOption> options)
    {
        for (var i = 0; i < path.Count; i++)
        {
            if (!options.TryGetValue(path[i], out var option) || (i > 0 && !string.Equals(option.Parent, path[i - 1], StringComparison.Ordinal)))
            {
                return false;
            }
        }

        return path.Count > 0 && !options[path[^1]].Disabled;
    }

    /// <summary>
    /// 按来源名找到登记的来源
    /// </summary>
    /// <param name="name">来源名</param>
    /// <returns>来源与冒号后面的参数，没有这种来源时为空</returns>
    private (IFormOptionSource Source, string Argument)? Resolve(string name)
    {
        var split = name.IndexOf(':', StringComparison.Ordinal);
        var kind = split < 0 ? name : name[..split];
        var source = _sources.FirstOrDefault(s => string.Equals(s.Kind, kind, StringComparison.Ordinal));
        return source is null ? null : (source, split < 0 ? string.Empty : name[(split + 1)..]);
    }

    /// <summary>
    /// 字段的选项来源用不了
    /// </summary>
    /// <param name="label">字段的显示名称</param>
    /// <param name="source">来源名</param>
    /// <returns><see cref="FormsErrors.OptionSourceUnknown"/></returns>
    private static Error Unavailable(string label, string source)
        => Error.Validation(FormsErrors.OptionSourceUnknown, FormsMessages.OptionSourceUnavailable, MessageArguments.Of(("field", label), ("source", source)));

    /// <summary>
    /// 一个选了的值
    /// </summary>
    /// <param name="Field">字段</param>
    /// <param name="Label">报错时显示的名称</param>
    /// <param name="Path">从上级到下级的值，不是级联选择时只有一级</param>
    private sealed record OptionPick(FormSchemaField Field, string Label, IReadOnlyList<string> Path)
    {
        /// <summary>
        /// 整条路径拼成的键，用来认出原来就有的值
        /// </summary>
        public string Key { get; } = string.Join(PathSeparator, Path);
    }
}
