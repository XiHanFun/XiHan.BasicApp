// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Forms.Domain.Entities;
using XiHan.BasicApp.Forms.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Seeds;

/// <summary>
/// 一张演示表单模板的登记
/// </summary>
/// <param name="Code">模板编码，也是嵌入资源 <c>Seeds/Demo/&lt;编码&gt;.json</c> 的文件名</param>
/// <param name="Name">模板名称</param>
/// <param name="Category">分类</param>
/// <param name="Description">说明</param>
public sealed record FormsDemoTemplate(string Code, string Name, string Category, string Description);

/// <summary>
/// 演示表单模板的种子
/// </summary>
/// <remarks>
/// 号段 900 + 30 - 1，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，排在流程演示之前（演示流程绑定这里的模板）：
/// 在演示租户 <c>demo</c> 里建模板并发布第 1 版，文档是嵌入的表单设计器 JSON（前端用例核对它能通过设计器的完整校验）
/// 按编码只首写（含已删除的行）：已有的不改，删掉的不补回。模板在租户分区，经 <see cref="ITenantScopeRunner"/> 以 <c>demo</c> 另起一次调用写入
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
public sealed class DemoFormTemplateSeeder(ITenantScopeRunner runner, SeedOptions options) : ISeeder
{
    /// <summary>
    /// 演示租户（Tenancy 的演示租户种子写入）
    /// </summary>
    public const string DemoTenantId = "demo";

    /// <summary>
    /// 演示模板，按排序先后
    /// </summary>
    public static IReadOnlyList<FormsDemoTemplate> Templates { get; } =
    [
        new("demo.leave-form", "请假申请单", "演示", "演示数据：请假类型、日期、天数与事由，主管意见只在审批时填写"),
    ];

    /// <inheritdoc />
    public string Name => "forms.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 3) - 1;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没开演示数据就不写
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        return await runner.RunAsync(DemoTenantId, SeedTenantAsync, context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 读一张嵌入的演示模板
    /// </summary>
    /// <param name="code">模板编码</param>
    /// <returns>表单设计器的文档 JSON</returns>
    /// <exception cref="InvalidOperationException">资源缺失</exception>
    public static string Load(string code)
    {
        using var stream = typeof(DemoFormTemplateSeeder).Assembly.GetManifestResourceStream($"Demo/{code}.json")
            ?? throw new InvalidOperationException($"The demo form template '{code}' is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// 给演示租户补上还没写过的模板
    /// </summary>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>哪张模板发布失败就返回那个失败</returns>
    private static async ValueTask<Result> SeedTenantAsync(InvocationContext context)
    {
        var service = context.Services.GetRequiredService<FormTemplateService>();
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        var ids = context.Services.GetRequiredService<IIdGenerator<Guid>>();
        var side = SideRows.SideOf(context);
        var codes = Templates.Select(static t => t.Code).ToList();
        // 清掉过滤器，连已软删除的一起查：写过一次就不再写，删掉的不补回
        var existing = (await unitOfWork.ConnectionFor(typeof(SysFormTemplate)).Queryable<SysFormTemplate>().ClearFilter()
                .Where(t => t.TenantId == side && codes.Contains(t.TemplateCode))
                .Select(t => t.TemplateCode)
                .ToListAsync(context.CancellationToken).ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var (demo, index) in Templates.Select(static (t, i) => (t, i)))
        {
            if (existing.Contains(demo.Code))
            {
                continue;
            }

            var template = new SysFormTemplate
            {
                Id = ids.NewId(),
                TemplateCode = demo.Code,
                TemplateName = demo.Name,
                Category = demo.Category,
                Description = demo.Description,
                Status = FormTemplateStatus.Active,
                DraftSchema = Load(demo.Code),
                Order = (index + 1) * 10,
            };
            await service.InsertAsync(side, template, context.CancellationToken).ConfigureAwait(false);
            // 建完接着发布第 1 版，后面的演示流程才绑定得上
            var published = await service.PublishAsync(template, template.ConcurrencyStamp, ids.NewId(), context.CancellationToken).ConfigureAwait(false);
            if (published.IsFailure)
            {
                return published.Error!;
            }
        }

        return Result.Success();
    }
}
