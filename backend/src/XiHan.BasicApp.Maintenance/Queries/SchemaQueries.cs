// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Maintenance.Operations.Migrations;
using XiHan.BasicApp.Maintenance.Operations.Versions;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Maintenance.Queries;

/// <summary>
/// 版本台账与升级执行记录的查询
/// </summary>
/// <remarks>
/// 平台库读默认连接；租户独立库的台账与执行记录在各自的库里，经 <see cref="TenantSchemas"/> 绑定分片读
/// 结构状态按台账算：锁没过期为升级中，记着失败原因为失败，结构版本与应用带的不同为待升级，否则为最新；读不到为不可达
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
/// <param name="tenantSchemas">租户独立库的结构</param>
/// <param name="options">结构升级配置</param>
/// <param name="clock">时间源</param>
public sealed class SchemaQueries(SqlSugarUnitOfWork unitOfWork, TenantSchemas tenantSchemas, SchemaOptions options, TimeProvider clock)
{
    /// <summary>
    /// 分页列出版本台账
    /// </summary>
    /// <remarks>
    /// 每个库一行：平台库与已就绪的租户独立库；关键字匹配库名、应用版本、结构版本与升级节点
    /// </remarks>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页台账；筛选或排序字段不支持即失败</returns>
    public async Task<Result<PageResult<SchemaVersionResponse>>> ListVersionsAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var ct = context.CancellationToken;
        var rows = new List<SchemaVersionResponse>();
        // 每个库各读一行：平台库在前，再逐个读已就绪的租户独立库，读不到的也占一行并标为不可达
        if (await PlatformVersionAsync(ct).ConfigureAwait(false) is { } platform)
        {
            rows.Add(platform);
        }

        var ready = await tenantSchemas.ReadyTenantsAsync(ct).ConfigureAwait(false);
        if (!ready.TryGetValue(out var tenantIds))
        {
            return ready.Error!;
        }

        foreach (var tenantId in tenantIds)
        {
            rows.Add(await TenantVersionAsync(tenantId, ct).ConfigureAwait(false));
        }

        // 行来自多个库，没法在一条 SQL 里完成，筛选、排序与分页都在内存里做
        IEnumerable<SchemaVersionResponse> query = rows;
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(v => Has(v.Database, keyword) || Has(v.AppVersion, keyword) || Has(v.DbVersion, keyword) || Has(v.UpgradeNode, keyword));
        }

        foreach (var filter in request.Filters)
        {
            var value = filter.Value ?? string.Empty;
            // 字段、运算符或值认不出就报不支持，不悄悄忽略
            IEnumerable<SchemaVersionResponse>? filtered = (filter.Field, filter.Operator) switch
            {
                ("database", "eq") => query.Where(v => v.Database == value),
                ("isUpgrading", "eq") when bool.TryParse(value, out var upgrading) => query.Where(v => v.IsUpgrading == upgrading),
                ("dbVersion", "eq") => query.Where(v => v.DbVersion == value),
                ("appVersion", "eq") => query.Where(v => v.AppVersion == value),
                ("provider", "eq") => query.Where(v => v.Provider == value),
                ("status", "eq") when Enum.TryParse<SchemaVersionStatus>(value, ignoreCase: false, out var status) && Enum.IsDefined(status) => query.Where(v => v.Status == status),
                _ => null,
            };
            if (filtered is null)
            {
                return FilterUnsupported(filter);
            }

            query = filtered;
        }

        // 缺省平台库在前、其余按库名；给了排序即按给的
        var ordered = query.OrderBy(static v => v.Database == SchemaVersionResponse.Platform ? 0 : 1).ThenBy(static v => v.Database, StringComparer.Ordinal);
        if (request.Sorts.Count > 0)
        {
            IOrderedEnumerable<SchemaVersionResponse>? sorted = null;
            foreach (var sort in request.Sorts)
            {
                Func<SchemaVersionResponse, object?>? key = sort.Field switch
                {
                    "database" => static v => v.Database,
                    "appVersion" => static v => v.AppVersion,
                    "dbVersion" => static v => v.DbVersion,
                    "upgradedAt" => static v => v.UpgradedAt,
                    "status" => static v => v.Status,
                    _ => null,
                };
                if (key is null)
                {
                    return SortUnsupported(sort);
                }

                // 第一个排序字段定主序，后面的依次作次序
                sorted = sorted is null
                    ? sort.Descending ? query.OrderByDescending(key) : query.OrderBy(key)
                    : sort.Descending ? sorted.ThenByDescending(key) : sorted.ThenBy(key);
            }

            ordered = sorted!;
        }

        var all = ordered.ToList();
        var page = all.Skip((request.Page.Index - 1) * request.Page.Size).Take(request.Page.Size).ToList();
        return new PageResult<SchemaVersionResponse>(page, all.Count, request.Page);
    }

    /// <summary>
    /// 取一个库的版本台账
    /// </summary>
    /// <param name="database">库名：平台库为 <c>platform</c>，独立库为租户 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>台账；不认识的库名即不存在，独立库读不到时状态为不可达</returns>
    public async Task<Result<SchemaVersionResponse>> GetVersionAsync(string database, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(context);
        var ct = context.CancellationToken;
        // 平台库还没跑过升级就没有台账行，按不存在处理
        if (string.Equals(database, SchemaVersionResponse.Platform, StringComparison.Ordinal))
        {
            return await PlatformVersionAsync(ct).ConfigureAwait(false) is { } platform ? platform : NotFound(database);
        }

        var known = await IsKnownAsync(database, ct).ConfigureAwait(false);
        if (!known.TryGetValue(out var isKnown))
        {
            return known.Error!;
        }

        return isKnown ? await TenantVersionAsync(database, ct).ConfigureAwait(false) : NotFound(database);
    }

    /// <summary>
    /// 库名是平台库或已就绪的租户独立库
    /// </summary>
    /// <param name="database">库名：平台库为 <c>platform</c>，独立库为租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>认识为真；租户目录读不到即失败</returns>
    public async Task<Result<bool>> IsKnownAsync(string database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        if (string.Equals(database, SchemaVersionResponse.Platform, StringComparison.Ordinal))
        {
            return true;
        }

        // 独立库只认标为就绪的：配了连接但还没建好的库读不了
        var ready = await tenantSchemas.ReadyTenantsAsync(cancellationToken).ConfigureAwait(false);
        return ready.TryGetValue(out var tenantIds) ? tenantIds.Contains(database, StringComparer.Ordinal) : ready.Error!;
    }

    /// <summary>
    /// 分页列出一个库的升级执行记录
    /// </summary>
    /// <remarks>
    /// 筛选 <c>database</c>（<c>eq</c>，不给为平台库）选库；其余筛选与排序在这个库上做
    /// </remarks>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页执行记录，不带 SQL 原文</returns>
    public async Task<Result<PageResult<MigrationResponse>>> ListMigrationsAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先定查哪个库并核对库名，记录在各自的库里
        var database = request.Filters.FirstOrDefault(static f => f is { Field: "database", Operator: "eq" })?.Value ?? SchemaVersionResponse.Platform;
        var known = await IsKnownAsync(database, context.CancellationToken).ConfigureAwait(false);
        if (!known.TryGetValue(out var isKnown))
        {
            return known.Error!;
        }

        if (!isKnown)
        {
            return NotFound(database);
        }

        // 平台库走默认连接，独立库绑定它的分片再查
        if (string.Equals(database, SchemaVersionResponse.Platform, StringComparison.Ordinal))
        {
            return await ListMigrationsOnAsync(unitOfWork.ConnectionFor(typeof(SysMigrationHistory)), database, request, context.CancellationToken).ConfigureAwait(false);
        }

        var read = await tenantSchemas.ReadAsync(database, (shard, ct) => ListMigrationsOnAsync(shard, database, request, ct), context.CancellationToken).ConfigureAwait(false);
        return read.TryGetValue(out var listed) ? listed : read.Error!;
    }

    /// <summary>
    /// 取一条执行记录（带执行的 SQL）
    /// </summary>
    /// <param name="id">记录 ID</param>
    /// <param name="database">记录所在的库；为空即平台库</param>
    /// <param name="context">调用上下文</param>
    /// <returns>带 SQL 原文的执行记录；库名或记录不存在即失败</returns>
    public async Task<Result<MigrationDetailResponse>> GetMigrationAsync(Guid id, string? database, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var name = database ?? SchemaVersionResponse.Platform;
        var known = await IsKnownAsync(name, context.CancellationToken).ConfigureAwait(false);
        if (!known.TryGetValue(out var isKnown))
        {
            return known.Error!;
        }

        if (!isKnown)
        {
            return NotFound(name);
        }

        // 平台库走默认连接；独立库在分片上读，没找到用 Maybe 带回来，与连不上库区分开
        SysMigrationHistory? row;
        if (string.Equals(name, SchemaVersionResponse.Platform, StringComparison.Ordinal))
        {
            row = await unitOfWork.ConnectionFor(typeof(SysMigrationHistory)).Queryable<SysMigrationHistory>().FirstAsync(m => m.Id == id, context.CancellationToken).ConfigureAwait(false);
        }
        else
        {
            var read = await tenantSchemas.ReadAsync(name, async (shard, ct) =>
            {
                var found = await shard.Queryable<SysMigrationHistory>().FirstAsync(m => m.Id == id, ct).ConfigureAwait(false);
                return found is null ? Maybe.None<SysMigrationHistory>() : Maybe.Some(found);
            }, context.CancellationToken).ConfigureAwait(false);
            if (!read.TryGetValue(out var found))
            {
                return read.Error!;
            }

            row = found.TryGetValue(out var value) ? value : null;
        }

        return row is null ? NotFound(id) : MigrationDetailResponse.From(row, name);
    }

    /// <summary>
    /// 在一个库的连接上分页列出执行记录
    /// </summary>
    /// <param name="client">这个库的连接</param>
    /// <param name="database">库名，填进每行响应</param>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>一页执行记录；筛选或排序字段不支持即失败</returns>
    private static async Task<Result<PageResult<MigrationResponse>>> ListMigrationsOnAsync(ISqlSugarClient client, string database, PageRequest request, CancellationToken cancellationToken)
    {
        var query = client.Queryable<SysMigrationHistory>();
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(m => m.Version.Contains(keyword) || m.ScriptName.Contains(keyword) || (m.NodeName != null && m.NodeName.Contains(keyword)));
        }

        foreach (var filter in request.Filters)
        {
            var value = filter.Value ?? string.Empty;
            // database 已用来选库，这里放过；其余认不出的字段、运算符或值报不支持
            ISugarQueryable<SysMigrationHistory>? filtered = (filter.Field, filter.Operator) switch
            {
                ("database", "eq") => query,
                ("version", "eq") => query.Where(m => m.Version == value),
                ("version", "contains") => query.Where(m => m.Version.Contains(value)),
                ("scriptName", "contains") => query.Where(m => m.ScriptName.Contains(value)),
                ("nodeName", "contains") => query.Where(m => m.NodeName != null && m.NodeName.Contains(value)),
                ("success", "eq") when bool.TryParse(value, out var success) => query.Where(m => m.Success == success),
                ("runId", "eq") when Guid.TryParse(value, out var runId) => query.Where(m => m.RunId == runId),
                ("executedAt", "ge") when TimeOf(value) is { } from => query.Where(m => m.ExecutedAt >= from),
                ("executedAt", "lt") when TimeOf(value) is { } to => query.Where(m => m.ExecutedAt < to),
                _ => null,
            };
            if (filtered is null)
            {
                return FilterUnsupported(filter);
            }

            query = filtered;
        }

        // 没给排序时最近执行的在前，同一时刻的按脚本名
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(m => m.ExecutedAt, OrderByType.Desc).OrderBy(m => m.ScriptName);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            ISugarQueryable<SysMigrationHistory>? sorted = sort.Field switch
            {
                "executedAt" => query.OrderBy(m => m.ExecutedAt, direction),
                "version" => query.OrderBy(m => m.Version, direction),
                "scriptName" => query.OrderBy(m => m.ScriptName, direction),
                "durationMs" => query.OrderBy(m => m.DurationMs, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return SortUnsupported(sort);
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToStablePageAsync(request.Page, total, cancellationToken).ConfigureAwait(false);
        return new PageResult<MigrationResponse>([.. rows.Select(r => MigrationResponse.From(r, database))], total.Value, request.Page);
    }

    /// <summary>
    /// 平台库的台账行
    /// </summary>
    /// <remarks>
    /// 还没跑过升级执行器（只开 InitTables 的开发与测试库）的库没有台账行，不列
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>台账；没有台账行为空</returns>
    private async Task<SchemaVersionResponse?> PlatformVersionAsync(CancellationToken cancellationToken)
    {
        var client = unitOfWork.ConnectionFor(typeof(SysVersion));
        var row = await client.Queryable<SysVersion>().FirstAsync(v => v.Id == SysVersion.RowId, cancellationToken).ConfigureAwait(false);
        return row is null ? null : Project(row, SchemaVersionResponse.Platform, client);
    }

    /// <summary>
    /// 租户独立库的台账行
    /// </summary>
    /// <remarks>
    /// 连不上、读取出错或库里没有台账行都返回带原因的不可达行，不让一个库的问题拖垮整张列表
    /// </remarks>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>台账，或状态为不可达的行</returns>
    private async Task<SchemaVersionResponse> TenantVersionAsync(string tenantId, CancellationToken cancellationToken)
    {
        var read = await tenantSchemas.ReadAsync(tenantId, async (shard, ct) =>
        {
            var row = await shard.Queryable<SysVersion>().FirstAsync(v => v.Id == SysVersion.RowId, ct).ConfigureAwait(false);
            return row is null
                ? SchemaVersionResponse.Unreadable(tenantId, $"The database of tenant '{tenantId}' has no schema version ledger.")
                : Project(row, tenantId, shard);
        }, cancellationToken).ConfigureAwait(false);
        return read.TryGetValue(out var version) ? version : SchemaVersionResponse.Unreadable(tenantId, read.Error!.Message);
    }

    /// <summary>
    /// 把台账行投影成带目标版本与状态的响应
    /// </summary>
    /// <remarks>
    /// 目标版本按这个库的类型从脚本目录取，目录不合规时给空串；锁早于「现在减去锁的有效期」即视为已失效
    /// </remarks>
    /// <param name="row">台账行</param>
    /// <param name="database">库名</param>
    /// <param name="client">这个库的连接，用来看库类型</param>
    /// <returns>响应</returns>
    private SchemaVersionResponse Project(SysVersion row, string database, ISqlSugarClient client)
    {
        var provider = DatabaseProviders.NameOf(client.CurrentConnectionConfig.DbType);
        var discovered = SchemaScripts.Discover(options.Directory, provider);
        var target = discovered.TryGetValue(out var versions) ? SchemaScripts.NameOf(SchemaScripts.Current(versions)) : null;
        return SchemaVersionResponse.From(row, database, provider, target ?? string.Empty, clock.GetUtcNow() - options.LockExpiry);
    }

    /// <summary>
    /// 是否含关键字，不分大小写
    /// </summary>
    /// <param name="value">被匹配的值；为空即不含</param>
    /// <param name="keyword">关键字</param>
    /// <returns>含为真</returns>
    private static bool Has(string? value, string keyword) => value is not null && value.Contains(keyword, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 库名不认识或没有台账的错误
    /// </summary>
    /// <param name="database">库名</param>
    /// <returns>不存在的错误</returns>
    private static Error NotFound(string database)
        => Error.NotFound(MaintenanceErrors.SchemaRecordNotFound, MaintenanceMessages.SchemaRecordNotFound, MessageArguments.Of(("id", database)));

    /// <summary>
    /// 执行记录不存在的错误
    /// </summary>
    /// <param name="id">记录 ID</param>
    /// <returns>不存在的错误</returns>
    private static Error NotFound(Guid id)
        => Error.NotFound(MaintenanceErrors.SchemaRecordNotFound, MaintenanceMessages.SchemaRecordNotFound, MessageArguments.Of(("id", id)));

    /// <summary>
    /// 筛选不支持的错误
    /// </summary>
    /// <param name="filter">认不出的筛选</param>
    /// <returns>带字段与运算符的校验错误</returns>
    private static Error FilterUnsupported(PageFilter filter)
        => Error.Validation(MaintenanceErrors.QueryUnsupported, MaintenanceMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));

    /// <summary>
    /// 排序字段不支持的错误
    /// </summary>
    /// <param name="sort">认不出的排序</param>
    /// <returns>带字段的校验错误</returns>
    private static Error SortUnsupported(PageSort sort)
        => Error.Validation(MaintenanceErrors.QueryUnsupported, MaintenanceMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));

    /// <summary>
    /// 解析筛选里的时间
    /// </summary>
    /// <remarks>
    /// 没带时区的按 UTC
    /// </remarks>
    /// <param name="value">时间文本</param>
    /// <returns>时间；认不出为空</returns>
    private static DateTimeOffset? TimeOf(string value)
        => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null;
}
