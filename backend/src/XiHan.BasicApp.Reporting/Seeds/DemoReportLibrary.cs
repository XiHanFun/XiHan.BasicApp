// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Seeds;

/// <summary>
/// 一张按状态铺开的演示报表
/// </summary>
/// <param name="Owner">所属一侧；与全局报表同编码即在本租户覆盖它</param>
/// <param name="Code">报表编码，也是定义 JSON 的文件名</param>
/// <param name="Name">报表名称</param>
/// <param name="CategoryCode">分类编码</param>
/// <param name="Author">维护人的登录名</param>
/// <param name="DaysAgo">建立距今的天数</param>
/// <param name="Versions">已发布的版本数，0 即只有草稿</param>
/// <param name="Dirty">草稿是否有未发布的修改</param>
/// <param name="Order">排序</param>
/// <param name="Remark">备注</param>
/// <param name="RefreshSeconds">自动刷新间隔（秒）</param>
/// <param name="Disabled">是否停用</param>
/// <param name="AllowTenantUse">全局报表是否向租户开放</param>
internal sealed record ReportingDemoLibraryReport(
    string Owner,
    string Code,
    string Name,
    string CategoryCode,
    string Author,
    int DaysAgo,
    int Versions,
    bool Dirty,
    int Order,
    string Remark,
    int? RefreshSeconds = null,
    bool Disabled = false,
    bool AllowTenantUse = false);

/// <summary>
/// 按状态铺开的演示报表的写入
/// </summary>
/// <remarks>
/// 早的版本是完整定义去掉主体末尾的几列（看板去掉末尾的几张卡片），每发布一版多一项；没有未发布修改的最新版本与草稿逐字相同
/// 每一版与草稿都按登记的数据集校验，演示定义与登记对不上即种子失败；用到的数据集没有登记（所在模块关着）的这一张先不写
/// 按所属侧与编码只首写（含已删除的行），写完失效各编码的解析缓存
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
/// <param name="users">用户目录</param>
/// <param name="registry">数据集注册表</param>
/// <param name="validator">报表定义校验</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时钟</param>
/// <param name="cache">共享缓存</param>
internal sealed class DemoReportLibrary(
    SqlSugarUnitOfWork unitOfWork,
    IUserDirectory users,
    ReportDatasetRegistry registry,
    ReportDefinitionValidator validator,
    IIdGenerator<Guid> ids,
    TimeProvider clock,
    ISharedCache cache)
{
    private static readonly JsonSerializerOptions _compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// 写入还没有的报表
    /// </summary>
    /// <param name="plan">要写的报表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写完为成功；定义校验不过即失败</returns>
    public async ValueTask<Result> WriteAsync(IReadOnlyList<ReportingDemoLibraryReport> plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var db = unitOfWork.ConnectionFor(typeof(SysReport));
        var owners = plan.Select(static r => r.Owner).Distinct().ToList();
        var codes = plan.Select(static r => r.Code).Distinct().ToList();
        // 连已删除的一起查：演示数据只首写，删掉的不补回
        var existing = (await db.Queryable<SysReport>().ClearFilter().Where(r => owners.Contains(r.OwnerTenantId) && codes.Contains(r.ReportCode)).Select(r => new { r.OwnerTenantId, r.ReportCode }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(static r => (r.OwnerTenantId, r.ReportCode))
            .ToHashSet();
        // 用到的数据集没有登记（所在模块关着）的这次先不写
        var pending = plan.Where(r => !existing.Contains((r.Owner, r.Code)) && !UsesUnregisteredDataset(ReportingDemoCatalog.LoadReportJson(r.Code))).ToList();
        if (pending.Count == 0)
        {
            return Result.Success();
        }

        // 维护人按登录名换成用户 ID，每侧至多取 200 个账号
        var authors = new Dictionary<(string, string), string>();
        foreach (var owner in pending.Select(static r => r.Owner).Distinct())
        {
            foreach (var user in await users.SearchInSideAsync(owner, null, 200, cancellationToken).ConfigureAwait(false))
            {
                authors.TryAdd((owner, user.UserName), user.Id.ToString());
            }
        }

        // 先全部组装并校验，有一张不过就整批不写
        var now = clock.GetUtcNow();
        var reports = new List<SysReport>();
        var versions = new List<SysReportVersion>();
        foreach (var demo in pending)
        {
            var built = Build(demo, authors.GetValueOrDefault((demo.Owner, demo.Author)), now);
            if (!built.TryGetValue(out var rows))
            {
                return built.Error!;
            }

            reports.Add(rows.Report);
            versions.AddRange(rows.Versions);
        }

        // 直接用连接写库不经仓储，要自己先开事务，报表与版本才会一起提交或回滚
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        await db.Insertable(reports).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        if (versions.Count > 0)
        {
            await unitOfWork.ConnectionFor(typeof(SysReportVersion)).Insertable(versions).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        }

        // 缓存里可能留着此前查不到的「没有」，逐个失效
        foreach (var report in reports)
        {
            await ReportResolver.InvalidateAsync(cache, report, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 组装一张演示报表与它的各个版本
    /// </summary>
    /// <param name="demo">演示报表的描述</param>
    /// <param name="author">维护人的用户 ID，找不到为空</param>
    /// <param name="now">现在</param>
    /// <returns>报表与版本；草稿或某一版没过定义校验即失败</returns>
    private Result<(SysReport Report, List<SysReportVersion> Versions)> Build(ReportingDemoLibraryReport demo, string? author, DateTimeOffset now)
    {
        var open = demo.Owner == TenantIds.Platform && demo.AllowTenantUse;
        var draft = ReportingDemoCatalog.LoadReportJson(demo.Code);
        var drafted = validator.Validate(draft, demo.Owner, open);
        if (!drafted.TryGetValue(out var draftInfo))
        {
            return drafted.Error!;
        }

        var created = now.AddDays(-demo.DaysAgo);
        // 发布时间在建立与现在之间均匀摊开；有未发布修改的最后再改一次草稿
        var step = TimeSpan.FromTicks((now - created).Ticks / (demo.Versions + 2));
        var report = new SysReport
        {
            Id = ids.NewId(),
            OwnerTenantId = demo.Owner,
            ReportCode = demo.Code,
            ReportName = demo.Name,
            CategoryCode = demo.CategoryCode,
            BodyType = draftInfo.BodyType,
            DraftJson = draft,
            DraftDirty = demo.Versions == 0 || demo.Dirty,
            PublishedVersion = demo.Versions,
            RefreshSeconds = demo.RefreshSeconds,
            AllowTenantUse = open,
            Status = demo.Disabled ? ReportStatus.Disabled : ReportStatus.Active,
            Order = demo.Order,
            Remark = demo.Remark,
            CreatedAt = created,
            CreatedBy = author,
            ModifiedAt = demo.Versions == 0 && !demo.Dirty ? null : created + (step * (demo.Versions + (demo.Dirty ? 1 : 0))),
            ModifiedBy = author,
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
        };
        var versions = new List<SysReportVersion>();
        for (var version = 1; version <= demo.Versions; version++)
        {
            // 越早的版本去掉的项越多；草稿有未发布的修改时，最新版本也比草稿少一项
            var dropped = demo.Versions - version + (demo.Dirty ? 1 : 0);
            var json = dropped == 0 ? draft : Trim(draft, dropped);
            var validated = validator.Validate(json, demo.Owner, open);
            if (!validated.TryGetValue(out var info))
            {
                return validated.Error!;
            }

            // 每一轮都覆盖，留在报表上的是最后一轮（最新版本）的主体种类与数据集
            report.PublishedBodyType = info.BodyType;
            report.PublishedDatasetCodes = info.JoinedDatasetCodes;
            versions.Add(new SysReportVersion
            {
                Id = ids.NewId(),
                ReportId = report.Id,
                OwnerTenantId = demo.Owner,
                Version = version,
                ReportJson = json,
                Note = version == 1 ? "首次发布" : $"第 {version} 版：补上一项",
                CreatedAt = created + (step * version),
                CreatedBy = author,
                ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            });
        }

        return (report, versions);
    }

    /// <summary>
    /// 去掉主体末尾的几项，充作较早的版本
    /// </summary>
    /// <remarks>
    /// 明细表与分组报表去掉末尾的列，交叉表去掉末尾的列维度，看板去掉末尾的卡片
    /// </remarks>
    /// <param name="json">完整的报表定义</param>
    /// <param name="dropped">要去掉的项数</param>
    /// <returns>去掉之后的报表定义</returns>
    private static string Trim(string json, int dropped)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        var body = root["body"]!.AsObject();
        var items = (body["type"]!.GetValue<string>() == "dashboard" ? body["cards"] : body["columns"])!.AsArray();
        // 至少留一项，主体不能是空的
        for (var i = 0; i < dropped && items.Count > 1; i++)
        {
            items.RemoveAt(items.Count - 1);
        }

        return root.ToJsonString(_compact);
    }

    /// <summary>
    /// 报表定义是否用到没有登记的数据集
    /// </summary>
    /// <param name="json">报表定义</param>
    /// <returns>至少有一个没有登记为真</returns>
    private bool UsesUnregisteredDataset(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("datasets").EnumerateArray().Any(d => registry.Find(d.GetProperty("id").GetString()) is null);
    }
}
