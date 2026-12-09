// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Forms;

/// <summary>
/// 表单模板与单据（Forms 实现）
/// </summary>
/// <remarks>
/// 流程等消费方经它取已发布的模板、按字段权限校验并合并提交的数据、建单据与写回单据；都在调用方这一侧、调用方的事务里
/// Forms 没装时没有实现，消费方以 <c>IEnumerable&lt;IFormRecords&gt;</c> 注入，自己处理「表单未启用」
/// </remarks>
public interface IFormRecords
{
    /// <summary>
    /// 本侧启用且已发布的模板
    /// </summary>
    /// <remarks>
    /// 每个模板给最新的已发布版本，按排序号与编码排；设计流程时选模板与配字段权限用
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>模板摘要（不带文档）</returns>
    ValueTask<Result<IReadOnlyList<FormTemplateSummary>>> ListPublishedAsync(InvocationContext context);

    /// <summary>
    /// 按编码取本侧启用模板的一个已发布版本
    /// </summary>
    /// <param name="code">模板编码</param>
    /// <param name="version">版本，为空即最新的已发布版本</param>
    /// <param name="context">调用上下文</param>
    /// <returns>模板；没有、已停用或没有这个版本时失败</returns>
    ValueTask<Result<FormTemplateInfo>> FindPublishedAsync(string code, int? version, InvocationContext context);

    /// <summary>
    /// 校验发起时提交的数据
    /// </summary>
    /// <remarks>
    /// 从模板的初始值出发，只收可写字段的值；不可写的字段提交了不同的值即拒绝，再按模板的规则校验可写字段
    /// </remarks>
    /// <param name="form">模板版本</param>
    /// <param name="access">字段权限</param>
    /// <param name="submitted">提交的数据</param>
    /// <returns>合并后的整份数据</returns>
    Result<JsonObject> Prepare(FormTemplateInfo form, FormAccess access, JsonObject submitted);

    /// <summary>
    /// 建单据
    /// </summary>
    /// <param name="draft">单据</param>
    /// <param name="context">调用上下文</param>
    /// <returns>是否成功</returns>
    ValueTask<Result> CreateRecordAsync(FormRecordDraft draft, InvocationContext context);

    /// <summary>
    /// 按流程实例取单据
    /// </summary>
    /// <param name="instanceId">流程实例</param>
    /// <param name="context">调用上下文</param>
    /// <returns>单据，这个实例没有单据时为空</returns>
    ValueTask<Result<Maybe<FormRecordInfo>>> FindRecordAsync(Guid instanceId, InvocationContext context);

    /// <summary>
    /// 办理时写回单据
    /// </summary>
    /// <remarks>
    /// 以单据当前的数据为准，只收可写字段的值；不可写的字段提交了不同的值即拒绝，再按单据所用模板版本的规则校验可写字段，通过后写回
    /// </remarks>
    /// <param name="instanceId">流程实例</param>
    /// <param name="access">办理节点的字段权限</param>
    /// <param name="submitted">提交的数据</param>
    /// <param name="context">调用上下文</param>
    /// <returns>这次改了的字段与新值</returns>
    ValueTask<Result<JsonObject>> ApplyAsync(Guid instanceId, FormAccess access, JsonObject submitted, InvocationContext context);
}
