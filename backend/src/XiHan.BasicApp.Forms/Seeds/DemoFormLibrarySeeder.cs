// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Forms.Domain.Entities;
using XiHan.BasicApp.Forms.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Seeds;

/// <summary>
/// 一张按状态铺开的演示表单模板
/// </summary>
/// <param name="Code">模板编码，也是嵌入资源 <c>Seeds/Demo/&lt;编码&gt;.json</c> 的文件名</param>
/// <param name="Name">模板名称</param>
/// <param name="Category">分类</param>
/// <param name="Description">说明</param>
/// <param name="Author">维护人的登录名</param>
/// <param name="DaysAgo">建立距今的天数</param>
/// <param name="Versions">已发布的版本数，0 即只有草稿</param>
/// <param name="Dirty">草稿是否比最新版本多改了内容（未发布的修改）</param>
/// <param name="Disabled">是否停用</param>
/// <param name="Order">排序</param>
public sealed record FormsDemoLibraryTemplate(string Code, string Name, string Category, string Description, string Author, int DaysAgo, int Versions, bool Dirty, bool Disabled, int Order);

/// <summary>
/// 表单模板库的演示种子
/// </summary>
/// <remarks>
/// 号段 900 + 30 + 7，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，排在演示流程之后、与流程实例无关：
/// 在 <c>demo</c>、<c>sample-tech</c> 与平台一侧建模板，覆盖已发布多个版本、有未发布的修改、只有草稿与已停用；
/// 维护人是名册里的人，建立与各版本发布的时间往前推到最近 30 天内。早的版本是完整文档去掉末尾几个字段，每发布一版多一个字段
/// 文档是嵌入的表单设计器 JSON（前端用例核对每一张都能通过设计器的完整校验）
/// 按侧与编码只首写（含已删除的行）：已有的不改，删掉的不补回
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
public sealed class DemoFormLibrarySeeder(ITenantScopeRunner runner, SeedOptions options) : ISeeder
{
    private static readonly JsonSerializerOptions _compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// 各侧的模板
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<FormsDemoLibraryTemplate>> Templates { get; } = new Dictionary<string, IReadOnlyList<FormsDemoLibraryTemplate>>(StringComparer.Ordinal)
    {
        [DemoRoster.TenantId] =
        [
            new("demo.expense-claim", "费用报销单", "财务", "演示数据：费用类别、金额、发票与说明，已发布三个版本", "xiaoyan", 27, 3, false, false, 20),
            new("demo.business-trip", "出差申请单", "行政", "演示数据：地点、起止日期、交通方式与预算；草稿里加了同行人员还没发布", "hr", 22, 1, true, false, 30),
            new("demo.purchase-request", "采购申请单", "财务", "演示数据：物品、类别、数量与单价，已发布两个版本", "pengfei", 18, 2, false, false, 40),
            new("demo.it-service", "IT 服务申请", "IT", "演示数据：服务类型、紧急程度与问题描述；草稿里加了远程协助还没发布", "jiangbo", 15, 2, true, false, 50),
            new("demo.onboarding", "入职信息登记表", "人事", "演示数据：新员工入职当天填写，领用设备由运维部发放", "yangqing", 12, 1, false, false, 60),
            new("demo.seal-request", "用印申请单", "行政", "演示数据：还在设计中，只有草稿", DemoRoster.AdminUserName, 3, 0, false, false, 70),
            new("demo.visitor-registration", "访客登记表", "行政", "演示数据：前台已改用门禁系统登记，模板停用", "caixin", 25, 1, false, true, 80),
        ],
        ["sample-tech"] =
        [
            new("demo.expense-claim", "费用报销单", "财务", "演示数据：示例科技沿用的报销单", "zhoumin", 10, 1, false, false, 10),
        ],
        [TenantIds.Platform] =
        [
            new("platform.tenant-opening", "租户开通申请", "平台运营", "演示数据：客户名称、套餐、席位与管理员邮箱，已发布两个版本", SeedOptions.SuperAdminUserName, 26, 2, false, false, 10),
            new("platform.customer-feedback", "客户反馈登记", "客户支持", "演示数据：还在设计中，只有草稿", "platform.support", 4, 0, false, false, 20),
            new("platform.incident-report", "故障报告单", "平台运维", "演示数据：已改用工单系统，模板停用", "platform.ops", 20, 1, false, true, 30),
        ],
    };

    /// <inheritdoc />
    public string Name => "forms.demo-library";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 3) + 7;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没开演示数据就不写
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 每一侧另起一次调用，以那一侧的身份写入
        foreach (var side in Templates.Keys)
        {
            var seeded = await runner.RunAsync(side, SeedSideAsync, context.CancellationToken).ConfigureAwait(false);
            if (seeded.IsFailure)
            {
                return seeded;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 给一侧补上还没写过的演示模板
    /// </summary>
    /// <param name="context">那一侧的调用上下文</param>
    /// <returns>哪张模板的文档解析不了就返回那个失败</returns>
    private static async ValueTask<Result> SeedSideAsync(InvocationContext context)
    {
        var side = SideRows.SideOf(context);
        var plan = Templates[side];
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        var ids = context.Services.GetRequiredService<IIdGenerator<Guid>>();
        var cancellationToken = context.CancellationToken;
        var codes = plan.Select(static t => t.Code).ToList();
        // 清掉过滤器，连已软删除的一起查：写过一次就不再写，删掉的不补回
        var existing = (await unitOfWork.ConnectionFor(typeof(SysFormTemplate)).Queryable<SysFormTemplate>().ClearFilter()
                .Where(t => t.TenantId == side && codes.Contains(t.TemplateCode))
                .Select(t => t.TemplateCode)
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);
        if (plan.All(t => existing.Contains(t.Code)))
        {
            return Result.Success();
        }

        // 维护人按登录名对到这一侧的用户主键，名册里没有的留空
        var users = (await context.Services.GetRequiredService<IUserDirectory>().SearchInSideAsync(side, null, 200, cancellationToken).ConfigureAwait(false))
            .GroupBy(static u => u.UserName, StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.First().Id.ToString(), StringComparer.Ordinal);
        var now = context.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var templates = new List<SysFormTemplate>();
        var versions = new List<SysFormTemplateVersion>();
        // 建立与发布时间要往前推，不走模板规则的新建与发布，直接铺出模板行与各版本
        foreach (var demo in plan.Where(t => !existing.Contains(t.Code)))
        {
            var built = Build(demo, side, users.GetValueOrDefault(demo.Author), now, ids);
            if (!built.TryGetValue(out var rows))
            {
                return built.Error!;
            }

            templates.Add(rows.Template);
            versions.AddRange(rows.Versions);
        }

        // 全部铺好再一次写入，先模板后版本
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        await unitOfWork.ConnectionFor(typeof(SysFormTemplate)).Insertable(templates).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        if (versions.Count > 0)
        {
            await unitOfWork.ConnectionFor(typeof(SysFormTemplateVersion)).Insertable(versions).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 铺出一张模板与它的各个版本
    /// </summary>
    /// <param name="demo">模板登记</param>
    /// <param name="side">侧</param>
    /// <param name="author">维护人的用户主键，找不到时为空</param>
    /// <param name="now">现在的时间</param>
    /// <param name="ids">标识生成器</param>
    /// <returns>模板行与版本行，文档解析不了即失败</returns>
    private static Result<(SysFormTemplate Template, List<SysFormTemplateVersion> Versions)> Build(FormsDemoLibraryTemplate demo, string side, string? author, DateTimeOffset now, IIdGenerator<Guid> ids)
    {
        var draft = DemoFormTemplateSeeder.Load(demo.Code);
        var fields = (JsonNode.Parse(draft)!["children"] as JsonArray)!.Count;
        var created = now.AddDays(-demo.DaysAgo);
        // 发布时间在建立与现在之间均匀摊开；有未发布修改的最后再改一次草稿
        var step = TimeSpan.FromTicks((now - created).Ticks / (demo.Versions + 2));
        var template = new SysFormTemplate
        {
            Id = ids.NewId(),
            TenantId = side,
            TemplateCode = demo.Code,
            TemplateName = demo.Name,
            Category = demo.Category,
            Description = demo.Description,
            Status = demo.Disabled ? FormTemplateStatus.Disabled : FormTemplateStatus.Active,
            DraftSchema = draft,
            PublishedVersion = demo.Versions,
            Order = demo.Order,
            CreatedAt = created,
            CreatedBy = author,
            ModifiedAt = demo.Versions == 0 && !demo.Dirty ? null : created + (step * (demo.Versions + (demo.Dirty ? 1 : 0))),
            ModifiedBy = author,
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
        };
        var versions = new List<SysFormTemplateVersion>();
        for (var version = 1; version <= demo.Versions; version++)
        {
            // 最新版本不带未发布修改时与草稿逐字相同，再点发布会提示没有可发布的修改
            var kept = fields - (demo.Versions - version) - (demo.Dirty ? 1 : 0);
            var schemaText = kept == fields ? draft : Trim(draft, kept);
            var parsed = FormSchema.Parse(schemaText);
            if (!parsed.TryGetValue(out var schema))
            {
                return parsed.Error!;
            }

            versions.Add(new SysFormTemplateVersion
            {
                Id = ids.NewId(),
                TenantId = side,
                TemplateId = template.Id,
                Version = version,
                Schema = schemaText,
                Fields = JsonSerializer.Serialize(schema.Summary(), FormsJsonContext.Default.IReadOnlyListFormFieldInfo),
                CreatedAt = created + (step * version),
                CreatedBy = author,
                ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            });
        }

        return (template, versions);
    }

    /// <summary>
    /// 只留文档顶层的前几个字段
    /// </summary>
    /// <param name="document">完整的文档</param>
    /// <param name="kept">留下的字段数</param>
    /// <returns>去掉末尾字段后的文档</returns>
    private static string Trim(string document, int kept)
    {
        var root = JsonNode.Parse(document)!.AsObject();
        var children = root["children"]!.AsArray();
        while (children.Count > kept)
        {
            children.RemoveAt(children.Count - 1);
        }

        return root.ToJsonString(_compact);
    }
}
