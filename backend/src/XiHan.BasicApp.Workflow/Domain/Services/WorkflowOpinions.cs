// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Workflow.Domain.Services;

/// <summary>
/// 常用意见（作用域）
/// </summary>
/// <remarks>
/// 维护本人的常用意见：每人至多 <see cref="MaxPerUser"/> 条，同一人的内容不重复（去掉首尾空白后按原样比较）
/// </remarks>
/// <param name="rows">按侧读写</param>
/// <param name="ids">ID 生成</param>
public sealed class WorkflowOpinions(SideRows rows, IIdGenerator<Guid> ids)
{
    /// <summary>
    /// 每人至多几条
    /// </summary>
    public const int MaxPerUser = 50;

    /// <summary>
    /// 本人的全部常用意见（排序值升序、再按创建时间）
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">所属用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>没存过时为空</returns>
    public async Task<IReadOnlyList<SysWorkflowOpinion>> ListAsync(string side, Guid userId, CancellationToken cancellationToken)
        => await rows.Query<SysWorkflowOpinion>(side)
            .Where(o => o.UserId == userId)
            .OrderBy(static o => o.Sort)
            .OrderBy(static o => o.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 取本人的一条常用意见
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">所属用户</param>
    /// <param name="id">常用意见</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不存在与不是本人的都按找不到处理</returns>
    public async Task<Result<SysWorkflowOpinion>> FindOwnedAsync(string side, Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var found = await rows.FindAsync<SysWorkflowOpinion>(side, id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var opinion) && opinion.UserId == userId
            ? opinion
            : Error.NotFound(WorkflowErrors.OpinionNotFound, WorkflowMessages.OpinionNotFound, MessageArguments.Of(("id", id)));
    }

    /// <summary>
    /// 新建
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">所属用户</param>
    /// <param name="content">意见内容</param>
    /// <param name="sort">排序值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新建的常用意见；条数已满或内容重复时失败</returns>
    public async Task<Result<SysWorkflowOpinion>> CreateAsync(string side, Guid userId, string content, int sort, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var mine = await ListAsync(side, userId, cancellationToken).ConfigureAwait(false);
        // 条数满了、内容与已有的相同，都不再新建
        if (mine.Count >= MaxPerUser)
        {
            return Error.Conflict(WorkflowErrors.OpinionLimitReached, WorkflowMessages.OpinionLimitReached, MessageArguments.Of(("max", MaxPerUser)));
        }

        var text = content.Trim();
        if (mine.Any(o => string.Equals(o.Content, text, StringComparison.Ordinal)))
        {
            return Error.Conflict(WorkflowErrors.OpinionDuplicate, WorkflowMessages.OpinionDuplicate);
        }

        var opinion = new SysWorkflowOpinion { Id = ids.NewId(), TenantId = side, UserId = userId, Content = text, Sort = sort };
        await rows.InsertAsync(opinion, cancellationToken).ConfigureAwait(false);
        return opinion;
    }

    /// <summary>
    /// 修改
    /// </summary>
    /// <param name="opinion">常用意见</param>
    /// <param name="content">意见内容</param>
    /// <param name="sort">排序值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>内容与本人别的常用意见重复时失败，原内容不变</returns>
    public async Task<Result> UpdateAsync(SysWorkflowOpinion opinion, string content, int sort, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(opinion);
        ArgumentNullException.ThrowIfNull(content);
        var text = content.Trim();
        var mine = await ListAsync(opinion.TenantId, opinion.UserId, cancellationToken).ConfigureAwait(false);
        // 查重不跟自己比，只改排序也能保存
        if (mine.Any(o => o.Id != opinion.Id && string.Equals(o.Content, text, StringComparison.Ordinal)))
        {
            return Error.Conflict(WorkflowErrors.OpinionDuplicate, WorkflowMessages.OpinionDuplicate);
        }

        opinion.Content = text;
        opinion.Sort = sort;
        await rows.UpdateAsync(opinion, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 删除本人的几条（逐项成败）
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">所属用户</param>
    /// <param name="opinionIds">常用意见</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删掉的与没删成的</returns>
    public async Task<BatchResult> DeleteAsync(string side, Guid userId, IReadOnlyList<Guid> opinionIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(opinionIds);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in opinionIds.Distinct())
        {
            var found = await FindOwnedAsync(side, userId, id, cancellationToken).ConfigureAwait(false);
            // 不存在或不是本人的只记这一项失败，其余照删
            if (!found.TryGetValue(out var opinion))
            {
                failed.Add(BatchFailure.From(id, found.Error!));
                continue;
            }

            await rows.SoftDeleteAsync(opinion, cancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}
