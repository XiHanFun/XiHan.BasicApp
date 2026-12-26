// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Forms.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Operations.FormOptions;

/// <summary>
/// <c>form-options.list</c> 的请求
/// </summary>
/// <param name="Source">来源名，照模板里字段的「选项来源」</param>
/// <param name="Keyword">关键字，为空即不筛</param>
/// <param name="Values">字段现有的值，连停用的也带回名称</param>
public sealed record ListFormOptionsRequest(
    [property: Required, StringLength(200)] string Source,
    [property: StringLength(64)] string? Keyword = null,
    [property: MaxLength(ListFormOptions.MaxValues)] IReadOnlyList<string>? Values = null);

/// <summary>
/// <c>form-options.list</c> 的响应
/// </summary>
/// <param name="Items">能选的选项，后面接上停用了的现有值</param>
public sealed record FormOptionsResponse(IReadOnlyList<FormOption> Items);

/// <summary>
/// 表单字段的选项
/// </summary>
/// <remarks>
/// <c>GET /api/form-options?source=</c>。填表与看单据的人都要用，只要求已登录；来源只给本侧任何登录的人都能看的内容
/// 没有这种来源 <c>FORMS_VALIDATION_006</c>，来源还在而选项没了（如字典已删）时是空列表
/// </remarks>
/// <param name="options">选项来源</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Policy = Policies.Authenticated)]
public sealed class ListFormOptions(FormOptionCatalog options) : IOperation<ListFormOptionsRequest, FormOptionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-options.list";

    /// <summary>
    /// 一次最多回显的值
    /// </summary>
    /// <remarks>
    /// 值写在网址里，再多就超出服务器对网址长度的上限，调用方分几次取
    /// </remarks>
    public const int MaxValues = 50;

    /// <inheritdoc />
    public async ValueTask<Result<FormOptionsResponse>> HandleAsync(ListFormOptionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await options.ListAsync(request.Source.Trim(), request.Keyword, request.Values ?? [], context).ConfigureAwait(false);
        return found.TryGetValue(out var items) ? new FormOptionsResponse(items) : found.Error!;
    }
}
