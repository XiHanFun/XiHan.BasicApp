// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Seeds;

/// <summary>
/// 报表演示数据的种子
/// </summary>
/// <remarks>
/// 号段 900 + 60，<c>BasicApp:Seed:EnableDemoData</c> 打开才写：三张平台全局报表，向租户开放、启用并发布第 1 版，排序 10～30
/// 按编码先查后写（含已删除的行）：已有的不改，删掉的不补回（只首写）。用到的数据集没有登记（所在模块关着）的这一张先不写，模块打开后的下一次种子再写
/// 写之前按登记的数据集校验定义，演示定义与登记对不上即种子失败。报表内容见 <see cref="ReportingDemoCatalog"/>
/// </remarks>
/// <param name="reports">报表仓储</param>
/// <param name="versions">版本仓储</param>
/// <param name="registry">数据集注册表</param>
/// <param name="validator">报表定义校验</param>
/// <param name="ids">标识生成器</param>
/// <param name="options">种子配置</param>
/// <param name="cache">共享缓存（失效此前缓存的「没有」）</param>
public sealed class DemoReportSeeder(
    IRepository<SysReport, Guid> reports,
    IRepository<SysReportVersion, Guid> versions,
    ReportDatasetRegistry registry,
    ReportDefinitionValidator validator,
    IIdGenerator<Guid> ids,
    SeedOptions options,
    ISharedCache cache) : ISeeder
{
    /// <inheritdoc />
    public string Name => "reporting.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 6);

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        const string platform = TenantIds.Platform;
        var codes = ReportingDemoCatalog.Reports.Select(static r => r.Code).ToList();
        var query = EntityQuery.All<SysReport>().Where(new Specification<SysReport>(r => r.OwnerTenantId == platform && codes.Contains(r.ReportCode))) with { IncludeDeleted = true };
        var existing = (await reports.ListAsync(query, context.CancellationToken).ConfigureAwait(false)).Select(static r => r.ReportCode).ToHashSet(StringComparer.Ordinal);
        foreach (var (demo, index) in ReportingDemoCatalog.Reports.Select(static (r, i) => (r, i)))
        {
            if (existing.Contains(demo.Code))
            {
                continue;
            }

            var json = ReportingDemoCatalog.LoadReportJson(demo.Code);
            if (UsesUnregisteredDataset(json))
            {
                continue;
            }

            var validated = validator.Validate(json, platform, openToTenants: true);
            if (!validated.TryGetValue(out var info))
            {
                return validated.Error!;
            }

            var report = new SysReport
            {
                Id = ids.NewId(),
                OwnerTenantId = platform,
                ReportCode = demo.Code,
                ReportName = demo.Name,
                CategoryCode = demo.CategoryCode,
                BodyType = info.BodyType,
                DraftJson = json,
                DraftDirty = false,
                PublishedVersion = 1,
                PublishedBodyType = info.BodyType,
                PublishedDatasetCodes = info.JoinedDatasetCodes,
                RefreshSeconds = demo.RefreshSeconds,
                AllowTenantUse = true,
                Status = ReportStatus.Active,
                Order = (index + 1) * 10,
                Remark = demo.Remark,
            };
            var version = new SysReportVersion { Id = ids.NewId(), ReportId = report.Id, OwnerTenantId = platform, Version = 1, ReportJson = json, Note = demo.Remark };
            var added = await reports.AddAsync(report, context.CancellationToken).ConfigureAwait(false);
            if (added.IsFailure)
            {
                return added;
            }

            var versioned = await versions.AddAsync(version, context.CancellationToken).ConfigureAwait(false);
            if (versioned.IsFailure)
            {
                return versioned;
            }

            await ReportResolver.InvalidateAsync(cache, report, context.CancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    private bool UsesUnregisteredDataset(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("datasets").EnumerateArray().Any(d => registry.Find(d.GetProperty("id").GetString()) is null);
    }
}
