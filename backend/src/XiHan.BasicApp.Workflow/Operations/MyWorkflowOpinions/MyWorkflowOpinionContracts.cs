// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Workflow.Domain.Entities;

namespace XiHan.BasicApp.Workflow.Operations.MyWorkflowOpinions;

/// <summary>
/// 列出本人的常用意见
/// </summary>
public sealed record MyWorkflowOpinionsRequest;

/// <summary>
/// 一条常用意见
/// </summary>
/// <param name="Id">常用意见 ID</param>
/// <param name="Content">意见内容</param>
/// <param name="Sort">排序值（小的在前）</param>
/// <param name="CreatedAt">创建时间</param>
public sealed record MyWorkflowOpinionResponse(Guid Id, string Content, int Sort, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 由实体得出
    /// </summary>
    /// <param name="opinion">常用意见</param>
    public static MyWorkflowOpinionResponse From(SysWorkflowOpinion opinion)
    {
        ArgumentNullException.ThrowIfNull(opinion);
        return new MyWorkflowOpinionResponse(opinion.Id, opinion.Content, opinion.Sort, opinion.CreatedAt);
    }
}

/// <summary>
/// 本人的常用意见
/// </summary>
/// <param name="Items">常用意见（排序值升序、再按创建时间）</param>
public sealed record MyWorkflowOpinionsResponse(IReadOnlyList<MyWorkflowOpinionResponse> Items);

/// <summary>
/// 新建常用意见
/// </summary>
/// <param name="Content">意见内容（不能全是空白，去掉首尾空白后保存）</param>
/// <param name="Sort">排序值（小的在前）</param>
public sealed record CreateMyWorkflowOpinionRequest([property: Required, StringLength(500), RegularExpression(@"[\s\S]*\S[\s\S]*")] string Content, [property: Range(0, 9999)] int Sort = 0);

/// <summary>
/// 修改常用意见
/// </summary>
/// <param name="Id">常用意见 ID</param>
/// <param name="Content">意见内容（不能全是空白，去掉首尾空白后保存）</param>
/// <param name="Sort">排序值（小的在前）</param>
public sealed record UpdateMyWorkflowOpinionRequest(Guid Id, [property: Required, StringLength(500), RegularExpression(@"[\s\S]*\S[\s\S]*")] string Content, [property: Range(0, 9999)] int Sort = 0);

/// <summary>
/// 一批常用意见
/// </summary>
/// <param name="Ids">常用意见 ID</param>
public sealed record MyWorkflowOpinionIdsRequest([property: Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);
