// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.MultiTenancy;

/// <summary>
/// 后台逐侧遍历的范围
/// </summary>
/// <remarks>
/// 平台、共库的租户与已就绪的独立库。配了连接还没初始化的独立库不算：库可能还不存在，里面也不会有数据，算进去只会每次都失败
/// 停用、到期的租户照样算（清理与日志写入不看租户是否启用）。每一侧的读写经 <see cref="StoreScope.InSideAsync{T}"/>，它会先绑定独立库的分片
/// </remarks>
/// <param name="tenants">租户目录</param>
public sealed class TenantSides(ITenantStore tenants)
{
    /// <summary>
    /// 失败原因最多写几处，其余只写还有多少处
    /// </summary>
    private const int MaxReasons = 5;

    /// <summary>
    /// 列出要遍历的各侧
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>平台在最前，其后是租户 ID；租户目录读不到即失败</returns>
    public async Task<Result<IReadOnlyList<string>>> ListAsync(CancellationToken cancellationToken)
    {
        var listed = await tenants.ListAllAsync(cancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var all))
        {
            return listed.Error!;
        }

        // 平台在最前；配了连接还没初始化的独立库不算，库可能还不存在
        return new List<string>([TenantIds.Platform, .. all.Where(static t => !TenantSchemas.IsPending(t)).Select(static t => t.Id)]);
    }

    /// <summary>
    /// 这次遍历的结果
    /// </summary>
    /// <remarks>
    /// 有一处失败整次就算失败。失败原因里逐处写明是哪一侧、为什么，作业页与告警通知直接看得到；完整的异常在日志里
    /// </remarks>
    /// <param name="job">作业名</param>
    /// <param name="failures">没处理成功的各处</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>没有失败为成功</returns>
    public async Task<Result> OutcomeAsync(string job, SweepFailures failures, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(failures);
        if (failures.Count == 0)
        {
            return Result.Success();
        }

        // 名称只为好认：租户目录这时读不到就只写租户 ID，不盖掉原来的失败
        var listed = await tenants.ListAllAsync(cancellationToken).ConfigureAwait(false);
        var names = listed.TryGetValue(out var all) ? all.ToDictionary(static t => t.Id, static t => t.DisplayName, StringComparer.Ordinal) : [];
        var reasons = failures.Items.Take(MaxReasons)
            .Select(f => RuntimeMessages.SweepFailure.L(("place", PlaceOf(f, names)), ("reason", f.Reason)))
            .ToList();
        // 几十个租户可能因同一个原因一起失败，写前几处就够认出原因
        if (failures.Count > MaxReasons)
        {
            reasons.Add(RuntimeMessages.SweepMore.L(("count", failures.Count - MaxReasons)));
        }

        return Error.Unavailable(RuntimeErrors.SweepIncomplete, RuntimeMessages.SweepIncomplete, MessageArguments.Of(("job", job), ("failures", failures.Count), ("reasons", string.Join('\n', reasons))));
    }

    /// <summary>
    /// 写明一处失败在哪
    /// </summary>
    /// <param name="failure">失败的一处</param>
    /// <param name="names">租户 ID 到显示名，读不到租户目录时为空</param>
    /// <returns>平台，或租户的显示名带 ID；细分到某一部分的再接上它</returns>
    private static string PlaceOf(SweepFailure failure, IReadOnlyDictionary<string, string?> names)
    {
        // 显示名可能重复，后面带上租户 ID；没有显示名，或与 ID 一样，只写 ID
        var side = TenantIds.IsPlatform(failure.Side)
            ? RuntimeMessages.SweepPlatform.L()
            : names.GetValueOrDefault(failure.Side) is { Length: > 0 } name && !string.Equals(name, failure.Side, StringComparison.Ordinal)
                ? $"{name} ({failure.Side})"
                : failure.Side;
        return failure.Part is null ? side : $"{side} {failure.Part}";
    }
}
