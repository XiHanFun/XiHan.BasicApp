// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Webhooks.Receivers;
using XiHan.Framework.Protocols.Webhooks.Storage;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;

/// <summary>
/// 入站报文的持久化存储
/// </summary>
/// <remarks>
/// 单例，替换框架缺省的内存环形缓冲：报文写进按月分表的 <see cref="SysInboundWebhook"/>，每次读写经 <see cref="StoreScope"/> 在独立的作用域与工作单元里进行，不随任何调用的事务提交或回滚
/// 回写只改结果列：主键是 UUID v7，带着接收时刻，按它算出所在的月表直接更新，不扫别的表；找不到行（过了保留期已删）时什么也不改
/// 原值解不开的报文（数据保护的密钥丢了）不交给重放，记 Error 日志，重放这一项即找不到
/// </remarks>
/// <param name="scopes">作用域工厂</param>
/// <param name="secrets">加密与解开原值</param>
/// <param name="logger">日志</param>
public sealed partial class InboundWebhookStore(IServiceScopeFactory scopes, ISecretProtector secrets, ILogger<InboundWebhookStore> logger) : IInboundWebhookStore
{
    /// <summary>
    /// 按接收时刻找月表时前后放宽的余量
    /// </summary>
    /// <remarks>
    /// 库的时间精度不到毫秒时（如 MySQL 的秒级 datetime 会四舍五入），存下的值与主键里的毫秒时间戳差不过一秒
    /// </remarks>
    private static readonly TimeSpan _slack = TimeSpan.FromSeconds(1);

    /// <inheritdoc />
    public async ValueTask SaveAsync(InboundWebhook webhook, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(webhook);
        var row = InboundWebhookCodec.ToEntity(webhook, secrets, Activity.Current?.TraceId.ToHexString());
        (await StoreScope.WriteAsync(scopes, async (services, _) =>
        {
            await ClientOf(services).Insertable(row).SplitTable().ExecuteCommandAsync().ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false)).ThrowIfFailure();
    }

    /// <inheritdoc />
    public async ValueTask RecordVerificationAsync(string id, WebhookVerificationResult result, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(result);
        // 通过转 Verified 等着处理，不通过转 Rejected 并记下原因；重放时这次通过了，上次留下的错误随之清掉
        var row = new SysInboundWebhook
        {
            Id = InboundWebhookCodec.IdOf(id),
            Status = result.Outcome.IsSuccess ? InboundWebhookStatus.Verified : InboundWebhookStatus.Rejected,
            VerifiedAt = result.VerifiedAt,
        };
        InboundWebhookCodec.WriteError(row, result.Outcome.IsSuccess ? null : result.Outcome.Error);
        await UpdateAsync(row, static e => new { e.Status, e.VerifiedAt, e.ErrorCode, e.ErrorMessageKey, e.ErrorMessage, e.ErrorDetails }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask RecordProcessingAsync(string id, WebhookProcessingResult result, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(result);
        var traceId = Activity.Current?.TraceId.ToHexString();
        var row = new SysInboundWebhook
        {
            Id = InboundWebhookCodec.IdOf(id),
            Status = result.Outcome.IsSuccess ? InboundWebhookStatus.Succeeded : InboundWebhookStatus.Failed,
            Attempts = result.Attempt,
            OperationId = InboundWebhookCodec.Clip(result.OperationId, 128),
            BusinessKey = InboundWebhookCodec.Clip(result.BusinessKey, 128),
            ProcessedAt = result.ProcessedAt,
            TraceId = InboundWebhookCodec.Clip(traceId, 64),
        };
        InboundWebhookCodec.WriteError(row, result.Outcome.IsSuccess ? null : result.Outcome.Error);

        // 后台处理不在任何请求里，没有 trace-id 时留着收到时的
        Expression<Func<SysInboundWebhook, object>> columns = traceId is null
            ? static e => new { e.Status, e.Attempts, e.OperationId, e.BusinessKey, e.ProcessedAt, e.ErrorCode, e.ErrorMessageKey, e.ErrorMessage, e.ErrorDetails }
            : static e => new { e.Status, e.Attempts, e.OperationId, e.BusinessKey, e.ProcessedAt, e.ErrorCode, e.ErrorMessageKey, e.ErrorMessage, e.ErrorDetails, e.TraceId };
        await UpdateAsync(row, columns, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<InboundWebhookRecord>> FindManyAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        // 写法不对的标识直接丢掉，重放那一项自然是找不到
        var keys = ids.Select(static id => Guid.TryParseExact(id, "N", out var key) ? key : (Guid?)null).OfType<Guid>().Distinct().ToList();
        if (keys.Count == 0)
        {
            return [];
        }

        var rows = await StoreScope.ReadAsync(scopes, async (services, ct) =>
        {
            var client = ClientOf(services);
            var found = new List<SysInboundWebhook>();
            // 主键带着接收时刻的，只扫那一段的月表
            var timed = keys.Where(static k => InboundWebhookCodec.ReceivedAtOf(k) is not null).ToList();
            if (timed.Count > 0)
            {
                var times = timed.Select(static k => InboundWebhookCodec.ReceivedAtOf(k)!.Value).ToList();
                found.AddRange(await client.Queryable<SysInboundWebhook>().Where(e => timed.Contains(e.Id)).SplitTable(times.Min() - _slack, times.Max() + _slack).ToListAsync(ct).ConfigureAwait(false));
            }

            // 主键里没有时刻的，只好扫全部月表
            var untimed = keys.Where(static k => InboundWebhookCodec.ReceivedAtOf(k) is null).ToList();
            if (untimed.Count > 0)
            {
                found.AddRange(await client.Queryable<SysInboundWebhook>().Where(e => untimed.Contains(e.Id)).SplitTable().ToListAsync(ct).ConfigureAwait(false));
            }

            return found;
        }, cancellationToken).ConfigureAwait(false);

        var records = new List<InboundWebhookRecord>(rows.Count);
        // 原值解不开的不能重放，记一条错误日志后略过
        foreach (var row in rows)
        {
            if (InboundWebhookCodec.ToRecord(row, secrets).TryGetValue(out var record))
            {
                records.Add(record);
            }
            else
            {
                LogOriginalUnreadable(logger, row.Id, row.Kind);
            }
        }

        return records;
    }

    /// <summary>
    /// 只改指定的列：按主键里的接收时刻定位月表
    /// </summary>
    /// <remarks>
    /// 主键不是 v7 时先在全部月表里找到这一行的接收时刻；找不到即什么也不改
    /// </remarks>
    /// <param name="row">带着主键与新值的表行；接收时刻在这里补上</param>
    /// <param name="columns">要改的列</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async ValueTask UpdateAsync(SysInboundWebhook row, Expression<Func<SysInboundWebhook, object>> columns, CancellationToken cancellationToken)
        => (await StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var client = ClientOf(services);
            // 先定出行在哪张月表：主键带着时刻就直接用，否则到全部月表里找
            if (InboundWebhookCodec.ReceivedAtOf(row.Id) is { } receivedAt)
            {
                row.ReceivedAt = receivedAt;
            }
            else
            {
                var located = await client.Queryable<SysInboundWebhook>().Where(e => e.Id == row.Id).SplitTable().Select(e => e.ReceivedAt).Take(1).ToListAsync(ct).ConfigureAwait(false);
                // 过了保留期已经清掉，没有可回写的行
                if (located.Count == 0)
                {
                    return Result.Success();
                }

                row.ReceivedAt = located[0];
            }

            // 只写这次的结果列，收到时的原文与别的列不动
            await client.Updateable(row).AS(client.SplitHelper(row).GetTableName()).UpdateColumns(columns).ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false)).ThrowIfFailure();

    /// <summary>
    /// 入站报文表所在的连接
    /// </summary>
    /// <param name="services">当前作用域的服务</param>
    /// <returns>连接</returns>
    private static ISqlSugarClient ClientOf(IServiceProvider services)
        => services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysInboundWebhook));

    /// <summary>
    /// 记错误：报文原值解不开，不能重放
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="id">报文主键</param>
    /// <param name="kind">接收方类型</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The original of inbound webhook '{Id}' of kind '{Kind}' could not be unprotected; it cannot be replayed.")]
    private static partial void LogOriginalUnreadable(ILogger logger, Guid id, string kind);
}
