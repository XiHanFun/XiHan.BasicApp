// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.ApiCredentials;

/// <summary>
/// 分页列出开放接口凭证
/// </summary>
/// <remarks>
/// <c>POST /api/api-credentials:list</c>。管理员看当前一侧（租户一侧只看归属人注册在本租户的）、数据范围内的凭证，带归属人与额度；密钥不出现在这里
/// </remarks>
/// <param name="queries">凭证查询</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ApiCredentialsRead)]
public sealed class ListApiCredentials(ApiCredentialQueries queries) : IOperation<PageRequest, PageResult<ApiCredentialAdminResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "api-credentials.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<ApiCredentialAdminResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 给一批开放接口凭证设调用额度
/// </summary>
/// <remarks>
/// <c>POST /api/api-credentials:set-rate-limit</c>。取缺省、单独设或不限；看不到的凭证逐项 <c>IDENTITY_NOTFOUND_003</c>。下一次签名调用即按新额度判定（凭证目录不缓存）
/// </remarks>
/// <param name="queries">凭证查询（取当前一侧、数据范围内的凭证）</param>
/// <param name="credentials">凭证仓储</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ApiCredentialsUpdate)]
public sealed class SetApiCredentialRateLimit(ApiCredentialQueries queries, IRepository<SysUserApiCredential, Guid> credentials) : IOperation<SetApiCredentialRateLimitRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "api-credentials.set-rate-limit";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(SetApiCredentialRateLimitRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var limit = request.ToRateLimit();
        return await ApiCredentialBatch.ApplyAsync(queries, credentials, request.Ids, context, credential =>
        {
            credential.RateLimitPermits = limit?.Permits;
            credential.RateLimitPeriodSeconds = limit?.PeriodSeconds;
        }).ConfigureAwait(false);
    }
}

/// <summary>
/// 启用或停用一批开放接口凭证
/// </summary>
/// <remarks>
/// <c>POST /api/api-credentials:set-status</c>。管理员停用的凭证归属人可以在个人中心再启用：要彻底收回用户的开放接口权限，停用账号或撤掉对应权限码。看不到的凭证逐项 <c>IDENTITY_NOTFOUND_003</c>
/// </remarks>
/// <param name="queries">凭证查询（取当前一侧、数据范围内的凭证）</param>
/// <param name="credentials">凭证仓储</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ApiCredentialsUpdate)]
public sealed class SetApiCredentialStatus(ApiCredentialQueries queries, IRepository<SysUserApiCredential, Guid> credentials) : IOperation<SetApiCredentialStatusRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "api-credentials.set-status";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(SetApiCredentialStatusRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await ApiCredentialBatch.ApplyAsync(queries, credentials, request.Ids, context, credential => credential.IsEnabled = request.IsEnabled).ConfigureAwait(false);
    }
}

/// <summary>
/// 凭证管理的批量改写
/// </summary>
internal static class ApiCredentialBatch
{
    /// <summary>
    /// 对当前一侧看得到的一批凭证施加改动并逐项给结果
    /// </summary>
    /// <param name="queries">凭证查询（筛出看得到的）</param>
    /// <param name="credentials">凭证仓储</param>
    /// <param name="requested">请求里的凭证 ID，重复的只算一次</param>
    /// <param name="context">调用上下文</param>
    /// <param name="change">施加到每个凭证上的改动</param>
    /// <returns>逐项结果；看不到的与不存在的都报不存在</returns>
    public static async ValueTask<Result<BatchResult>> ApplyAsync(ApiCredentialQueries queries, IRepository<SysUserApiCredential, Guid> credentials, IReadOnlyList<Guid> requested, InvocationContext context, Action<SysUserApiCredential> change)
    {
        var ids = requested.Distinct().ToList();
        // 先在当前一侧与数据范围里筛出看得到的，再经仓储读写：看不到的与不存在的一样逐项不存在，不透露别处的凭证
        var visible = (await (await queries.VisibleAsync(context).ConfigureAwait(false)).Where(c => ids.Contains(c.Id)).Select(static c => c.Id).ToListAsync(context.CancellationToken).ConfigureAwait(false)).ToHashSet();
        var targets = await credentials.FindManyAsync([.. ids.Where(visible.Contains)], context.CancellationToken).ConfigureAwait(false);
        foreach (var credential in targets)
        {
            change(credential);
        }

        var results = await credentials.UpdateRangeAsync(targets, context.CancellationToken).ConfigureAwait(false);
        var succeeded = new List<Guid>(targets.Count);
        var failed = new List<BatchFailure>();
        for (var index = 0; index < targets.Count; index++)
        {
            if (results[index].IsSuccess)
            {
                succeeded.Add(targets[index].Id);
            }
            else
            {
                failed.Add(BatchFailure.From(targets[index].Id, results[index].Error!));
            }
        }

        // 没取到的逐项报不存在，调用方看得出是哪几个
        var found = targets.Select(static c => c.Id).ToHashSet();
        foreach (var id in ids.Where(id => !found.Contains(id)))
        {
            failed.Add(new BatchFailure(id, IdentityErrors.ApiCredentialNotFound, IdentityMessages.ApiCredentialNotFound.L(("id", id))));
        }

        return new BatchResult(succeeded, failed);
    }
}
