// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Auditing.Domain.Services;

/// <summary>
/// <see cref="IOutboundCallLog"/> 的实现
/// </summary>
/// <remarks>
/// 单例。把一次出站调用换成 <see cref="SysOutboundCallLog"/> 交给分表日志的写入器：调用里发起的按 <see cref="AuditCaller"/> 归到这次调用的一侧与主体，trace-id 取这次调用的；
/// 不在调用里即平台一侧，trace-id 取当前 <see cref="Activity"/> 的。各列按列宽截断
/// </remarks>
/// <param name="writer">分表日志的写入器</param>
/// <param name="ids">标识生成器</param>
public sealed class OutboundCallLog(AuditLogWriter writer, IIdGenerator<Guid> ids) : IOutboundCallLog
{
    /// <inheritdoc />
    public void Record(OutboundCall entry, InvocationContext? invocation)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var record = new SysOutboundCallLog
        {
            Id = ids.NewId(),
            OccurredAt = entry.StartedAt.UtcDateTime,
            TraceId = Clip(invocation?.TraceId ?? Activity.Current?.TraceId.ToString(), 64) ?? string.Empty,
            Client = Clip(entry.Client, 128)!,
            Method = Clip(entry.Method, 16)!,
            Host = Clip(entry.Host, 256)!,
            Url = Clip(entry.Url, 2000)!,
            StatusCode = entry.StatusCode,
            Succeeded = entry.StatusCode is >= 200 and < 300,
            DurationMs = entry.DurationMs,
            Error = Clip(entry.Error, 1024),
            BusinessKey = Clip(entry.BusinessKey, 128),
            RequestBody = entry.RequestBody,
            ResponseBody = entry.ResponseBody,
        };
        // 不在调用里发起的归平台一侧，调用里发起的归那次调用的一侧与主体
        if (invocation is null)
        {
            record.TenantId = TenantIds.Platform;
        }
        else
        {
            AuditCaller.From(invocation).Stamp(record);
        }

        writer.Enqueue(record);
    }

    /// <summary>
    /// 把超长的文本截到列宽
    /// </summary>
    /// <param name="value">文本</param>
    /// <param name="length">列宽（字符数）</param>
    /// <returns>没超长原样返回</returns>
    private static string? Clip(string? value, int length) => value is null || value.Length <= length ? value : value[..length];
}
