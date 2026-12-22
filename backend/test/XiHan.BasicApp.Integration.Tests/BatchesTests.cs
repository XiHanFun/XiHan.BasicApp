// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证批量操作的逐条执行
/// </summary>
public sealed class BatchesTests
{
    [Fact]
    public async Task EachAsync_RunsEveryIdOnce_AndKeepsGoingAfterAFailure()
    {
        var (first, refused, last) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var ran = new List<Guid>();

        var result = await Batches.EachAsync([first, refused, first, last], id =>
        {
            ran.Add(id);
            return Task.FromResult(id == refused ? Error.Conflict("SAMPLE_CONFLICT_001", "sample.conflict") : Result.Success());
        });

        Assert.Equal([first, refused, last], ran);
        Assert.Equal([first, last], result.Succeeded);
        var failure = Assert.Single(result.Failed);
        Assert.Equal((refused, "SAMPLE_CONFLICT_001"), (failure.Id, failure.Code));
    }
}
