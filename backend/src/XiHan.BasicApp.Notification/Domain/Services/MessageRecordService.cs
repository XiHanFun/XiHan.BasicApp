// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Domain.Services;

/// <summary>
/// 发送记录的人工处理（邮件与短信同一套）
/// </summary>
/// <remarks>
/// 重发即改回排队中、清零尝试次数（排队中与发送中的逐项拒绝）；取消只对排队中的；删除是软删除（发送中的逐项拒绝）
/// </remarks>
/// <param name="signal">唤醒信号（重发后立即发）</param>
public sealed class MessageRecordService(MessageDispatchSignal signal)
{
    /// <summary>
    /// 批量重发
    /// </summary>
    /// <typeparam name="T">记录类型</typeparam>
    /// <param name="records">记录仓储</param>
    /// <param name="owner">侧</param>
    /// <param name="ids">记录 ID</param>
    /// <param name="notFound">不存在时的错误码</param>
    /// <param name="notFoundMessage">不存在时的文案键（参数 <c>id</c>）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>批量结果</returns>
    public async Task<BatchResult> ResendAsync<T>(IRepository<T, Guid> records, string owner, IReadOnlyList<Guid> ids, string notFound, string notFoundMessage, CancellationToken cancellationToken)
        where T : AppAuditedEntity, IMessageRecord
    {
        // 验证码的正文发完即清空，不能重发；还在排队或发送中的不用重发
        // 其余（已发送、失败、已取消）改回排队中，尝试次数、下次时间与错误一并清掉
        var result = await ApplyAsync(records, owner, ids, notFound, notFoundMessage, static r => string.Equals(r.BusinessType, MessageBusinessTypes.Verification, StringComparison.Ordinal) ? Error.Conflict(NotificationErrors.RecordNotResendable, NotificationMessages.RecordNotResendable) : r.Status is MessageSendStatus.Pending or MessageSendStatus.Sending ? Error.Conflict(NotificationErrors.RecordBusy, NotificationMessages.RecordBusy) : null, static r =>
        {
            r.Status = MessageSendStatus.Pending;
            r.Attempts = 0;
            r.NextAttemptAt = null;
            r.ErrorMessage = null;
        }, cancellationToken).ConfigureAwait(false);
        // 唤醒发送循环，不等下一轮轮询
        if (result.Succeeded.Count > 0)
        {
            signal.Pulse();
        }

        return result;
    }

    /// <summary>
    /// 批量取消（只对排队中的）
    /// </summary>
    /// <typeparam name="T">记录类型</typeparam>
    /// <param name="records">记录仓储</param>
    /// <param name="owner">侧</param>
    /// <param name="ids">记录 ID</param>
    /// <param name="notFound">不存在时的错误码</param>
    /// <param name="notFoundMessage">不存在时的文案键（参数 <c>id</c>）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>批量结果</returns>
    public static Task<BatchResult> CancelAsync<T>(IRepository<T, Guid> records, string owner, IReadOnlyList<Guid> ids, string notFound, string notFoundMessage, CancellationToken cancellationToken)
        where T : AppAuditedEntity, IMessageRecord
        => ApplyAsync(records, owner, ids, notFound, notFoundMessage, static r => r.Status == MessageSendStatus.Pending ? null : Error.Conflict(NotificationErrors.RecordNotPending, NotificationMessages.RecordNotPending), static r => r.Status = MessageSendStatus.Cancelled, cancellationToken);

    /// <summary>
    /// 批量删除（发送中的逐项拒绝）
    /// </summary>
    /// <typeparam name="T">记录类型</typeparam>
    /// <param name="records">记录仓储</param>
    /// <param name="owner">侧</param>
    /// <param name="ids">记录 ID</param>
    /// <param name="notFound">不存在时的错误码</param>
    /// <param name="notFoundMessage">不存在时的文案键（参数 <c>id</c>）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>批量结果</returns>
    public static async Task<BatchResult> DeleteAsync<T>(IRepository<T, Guid> records, string owner, IReadOnlyList<Guid> ids, string notFound, string notFoundMessage, CancellationToken cancellationToken)
        where T : AppAuditedEntity, IMessageRecord
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(ids);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in ids.Distinct())
        {
            // 逐项处理、各自记结果：不在本侧的当不存在，发送中的拒绝（发完还要回写结果），其余软删除
            var found = await records.FindAsync(id, cancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var record) || !string.Equals(record.OwnerTenantId, owner, StringComparison.Ordinal))
            {
                failed.Add(new BatchFailure(id, notFound, notFoundMessage.L(("id", id))));
            }
            else if (record.Status == MessageSendStatus.Sending)
            {
                failed.Add(new BatchFailure(id, NotificationErrors.RecordBusy, NotificationMessages.RecordBusy.L()));
            }
            else if ((await records.RemoveAsync(record, cancellationToken).ConfigureAwait(false)) is { IsFailure: true } removed)
            {
                failed.Add(BatchFailure.From(id, removed.Error!));
            }
            else
            {
                succeeded.Add(id);
            }
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 逐条核对并改一批记录的状态
    /// </summary>
    /// <param name="records">记录仓储</param>
    /// <param name="owner">侧</param>
    /// <param name="ids">记录 ID</param>
    /// <param name="notFound">不存在时的错误码</param>
    /// <param name="notFoundMessage">不存在时的文案键（参数 <c>id</c>）</param>
    /// <param name="reject">这条能不能改：不能改返回原因，能改返回空</param>
    /// <param name="change">要做的改动</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>批量结果</returns>
    private static async Task<BatchResult> ApplyAsync<T>(IRepository<T, Guid> records, string owner, IReadOnlyList<Guid> ids, string notFound, string notFoundMessage, Func<T, Error?> reject, Action<T> change, CancellationToken cancellationToken)
        where T : AppAuditedEntity, IMessageRecord
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(ids);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in ids.Distinct())
        {
            // 一条失败不影响别的：不在本侧的当不存在，状态不允许的记下原因，写库失败的记下错误
            var found = await records.FindAsync(id, cancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var record) || !string.Equals(record.OwnerTenantId, owner, StringComparison.Ordinal))
            {
                failed.Add(new BatchFailure(id, notFound, notFoundMessage.L(("id", id))));
                continue;
            }

            if (reject(record) is { } rejected)
            {
                failed.Add(BatchFailure.From(id, rejected));
                continue;
            }

            change(record);
            var updated = await records.UpdateAsync(record, cancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                failed.Add(BatchFailure.From(id, updated.Error!));
                continue;
            }

            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}
