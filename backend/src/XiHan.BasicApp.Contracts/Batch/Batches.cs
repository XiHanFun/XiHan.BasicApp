// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Batch;

/// <summary>
/// 批量操作的逐条执行
/// </summary>
/// <remarks>
/// 每条单独成败，一条失败不影响别的；失败带错误码与按这次调用的区域解析的文案
/// </remarks>
public static class Batches
{
    /// <summary>
    /// 一次最多的条数，与前端批量按钮的上限一致
    /// </summary>
    public const int MaxSize = 100;

    /// <summary>
    /// 逐条执行，汇总成批量结果
    /// </summary>
    /// <param name="ids">要处理的主键，重复的只处理一次</param>
    /// <param name="run">处理一条</param>
    /// <returns>逐条结果，成功与失败都按传入的顺序</returns>
    public static async Task<BatchResult> EachAsync(IReadOnlyList<Guid> ids, Func<Guid, Task<Result>> run)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(run);
        var succeeded = new List<Guid>(ids.Count);
        var failed = new List<BatchFailure>();
        // 同一个主键传了几次也只处理一次
        foreach (var id in ids.Distinct())
        {
            // 处理一条，成功失败各记各的，失败了也接着处理下一条
            var outcome = await run(id).ConfigureAwait(false);
            if (outcome.IsSuccess)
            {
                succeeded.Add(id);
            }
            else
            {
                failed.Add(BatchFailure.From(id, outcome.Error!));
            }
        }

        return new BatchResult(succeeded, failed);
    }
}
