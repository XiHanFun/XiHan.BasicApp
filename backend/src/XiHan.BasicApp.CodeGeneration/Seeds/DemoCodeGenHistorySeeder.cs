// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.CodeGeneration.Domain.Entities;
using XiHan.BasicApp.CodeGeneration.Domain.Generation;
using XiHan.BasicApp.CodeGeneration.Domain.Services;
using XiHan.BasicApp.CodeGeneration.Operations.CodegenHistories;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.CodeGeneration.Seeds;

/// <summary>
/// 演示代码生成历史种子
/// </summary>
/// <remarks>
/// 号段 900 + 71，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，排在表配置种子之后。成功的都是打包下载、都在 7 天之前，产物包已按到期清掉（历史行照常保留文件 ID），所以不出可下载的包；
/// 失败的按真实会报的错写（状态切换缺列、关联显示列不对、关联树不是树表、命名空间不合法、非开发环境写进项目），7 天内的只有失败的
/// 表配置的生成结果与最近生成时间按成功的那几条回写：只有失败记录的表仍是未生成
/// 运营数据只首写：按表配置算，已经有生成历史的表（演示写的或真实生成的）不再补，被删掉的表配置也不补
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="unitOfWork">工作单元</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoCodeGenHistorySeeder(
    IRepository<SysUser, Guid> users,
    SqlSugarUnitOfWork unitOfWork,
    SeedOptions options,
    TimeProvider clock,
    IIdGenerator<Guid> ids) : ISeeder
{
    private const string StatusMissing = "CODEGENERATION_VALIDATION_007: 表「crm_customer」勾了状态切换，但没有选了启停枚举（有 Active 与 Disabled）的列。新建实体时，属性名为 Status、没选枚举的整数列也可以，启停枚举由生成器出。";
    private const string LabelInvalid = "CODEGENERATION_VALIDATION_007: 关联列「contact_id」的显示列「contact_name」没选、不在关联的表里或不是文本。";
    private const string TreeInvalid = "CODEGENERATION_VALIDATION_007: 列「category_id」选了关联树，但「crm_product_category」不是配好 Guid 父级列的树表。";
    private const string NamespaceInvalid = "CODEGENERATION_VALIDATION_007: 命名空间「XiHan.BasicApp.Oa.」不是合法的 C# 命名空间。";
    private const string ProjectDisabled = "CODEGENERATION_VALIDATION_010: 写进项目只在开发环境、且打开 BasicApp:CodeGeneration:EnableGenerateToProject 时可用；其余环境请改用打包下载。";

    // 按时间先后：天数、分钟偏移、交付方式、失败原因（为空即成功）、操作人登录名与来源地址
    private static readonly DemoRun[] _runs =
    [
        new("OA_LEAVE_REQUEST", 27, 0, CodeGenDeliveryType.Zip, NamespaceInvalid, SeedOptions.SuperAdminUserName, "10.0.12.34", 46),
        new("OA_LEAVE_REQUEST", 26, 0, CodeGenDeliveryType.Zip, null, SeedOptions.SuperAdminUserName, "10.0.12.34", 1180),
        new("erp_supplier", 20, 0, CodeGenDeliveryType.Zip, null, "platform.ops", "10.0.12.51", 640),
        new("sys_dict", 18, 0, CodeGenDeliveryType.Zip, null, "platform.ops", "10.0.12.51", 520),
        new("sys_dict_item", 18, 4, CodeGenDeliveryType.Zip, null, "platform.ops", "10.0.12.51", 488),
        new("erp_purchase_order", 15, 0, CodeGenDeliveryType.Zip, null, "platform.ops", "10.0.12.51", 1320),
        new("erp_purchase_order_line", 15, 3, CodeGenDeliveryType.Zip, null, "platform.ops", "10.0.12.51", 702),
        new("crm_customer", 12, 0, CodeGenDeliveryType.Zip, null, SeedOptions.SuperAdminUserName, "10.0.12.34", 1460),
        new("sys_department", 11, 0, CodeGenDeliveryType.Zip, null, SeedOptions.SuperAdminUserName, "10.0.12.34", 905),
        new("crm_customer", 10, 30, CodeGenDeliveryType.Zip, StatusMissing, SeedOptions.SuperAdminUserName, "10.0.12.34", 38),
        new("crm_followup", 10, 0, CodeGenDeliveryType.Zip, null, SeedOptions.SuperAdminUserName, "10.0.12.34", 870),
        new("crm_customer", 9, 0, CodeGenDeliveryType.Zip, null, SeedOptions.SuperAdminUserName, "10.0.12.34", 1515),
        new("crm_contact", 9, 2, CodeGenDeliveryType.Zip, null, SeedOptions.SuperAdminUserName, "10.0.12.34", 760),
        new("sys_department", 8, 0, CodeGenDeliveryType.Zip, null, SeedOptions.SuperAdminUserName, "10.0.12.34", 884),
        new("crm_followup", 5, 0, CodeGenDeliveryType.Zip, LabelInvalid, SeedOptions.SuperAdminUserName, "10.0.12.34", 41),
        new("sys_menu", 4, 0, CodeGenDeliveryType.Project, ProjectDisabled, SeedOptions.SuperAdminUserName, "10.0.12.34", 57),
        new("crm_product", 3, 0, CodeGenDeliveryType.Zip, TreeInvalid, "platform.ops", "10.0.12.51", 44),
        new("crm_product", 2, 40, CodeGenDeliveryType.Zip, TreeInvalid, "platform.ops", "10.0.12.51", 39),
    ];

    /// <inheritdoc />
    public string Name => "codegeneration.demo-histories";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 71;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没打开演示数据就什么也不写
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var ct = context.CancellationToken;
        var now = clock.GetUtcNow();
        await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
        var client = unitOfWork.ConnectionFor(typeof(SysCodeGenTable));
        // 挑出要补的表：没被删的演示表配置里，还一条生成历史都没有的
        string[] names = [.. DemoCodeGenSeeder.TableNames];
        var demoTables = (await client.Queryable<SysCodeGenTable>().Where(t => names.Contains(t.TableName) && !t.IsDeleted).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(static t => t.TableName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static g => g.Key, static g => g.First(), StringComparer.OrdinalIgnoreCase);
        var tableIds = demoTables.Values.Select(static t => t.Id).ToList();
        var generated = (await unitOfWork.ConnectionFor(typeof(SysCodeGenHistory)).Queryable<SysCodeGenHistory>().Where(h => tableIds.Contains(h.TableId)).Select(h => h.TableId).ToListAsync(ct).ConfigureAwait(false))
            .ToHashSet();
        var pending = demoTables.Values.Where(t => !generated.Contains(t.Id)).ToDictionary(static t => t.TableName, StringComparer.OrdinalIgnoreCase);
        if (pending.Count == 0)
        {
            return Result.Success();
        }

        // 操作人按登录名对应到平台账号
        var people = (await users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(static u => u.HomeTenantId == TenantIds.Platform)), ct).ConfigureAwait(false))
            .ToDictionary(static u => u.UserName, static u => u.Id.ToString(), StringComparer.Ordinal);
        var histories = new List<SysCodeGenHistory>();
        // 按时间先后补历史；这张表已有历史或已被删就跳过它的全部记录
        foreach (var run in _runs)
        {
            if (!pending.TryGetValue(run.TableName, out var table))
            {
                continue;
            }

            var at = now.AddDays(-run.DaysAgo).AddMinutes(run.Minutes);
            var history = new SysCodeGenHistory
            {
                Id = ids.NewId(),
                CreatedAt = at,
                CreatedBy = people.GetValueOrDefault(run.Operator),
                TableId = table.Id,
                TableName = table.TableName,
                BatchNumber = $"CG{at:yyyyMMddHHmmssfff}{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                DeliveryType = run.Delivery,
                GeneratedAt = at,
                Duration = run.DurationMs,
                TableSnapshot = JsonSerializer.Serialize(
                    new CodegenTableSnapshot(table.TableName, table.TableComment, table.ClassName, table.Namespace, table.ModuleName, table.BusinessName, table.TemplateType, table.Scope, table.Target, table.EnabledActions),
                    CodeGenerationJsonContext.Default.CodegenTableSnapshot),
                OperatorId = people.GetValueOrDefault(run.Operator),
                OperatorName = run.Operator,
                OperatorIp = run.Ip,
            };
            // 成功的记下产物清单，并把表配置改成已生成；失败的只记原因，不动表配置
            if (run.Error is null)
            {
                var files = FilesOf(table);
                history.GenerationStatus = CodeGenGenerationStatus.Generated;
                history.FileCount = files.Count;
                // 没有真的渲染，大小按路径长度凑出来
                history.TotalSize = files.Sum(static f => 900L + (f.Path.Length * 97 % 3000));
                history.GeneratedFiles = JsonSerializer.Serialize(files.Select(static f => f.Path).ToList(), CodeGenerationJsonContext.Default.ListString);
                history.UsedTemplates = JsonSerializer.Serialize(files.Select(static f => f.Template).Distinct(StringComparer.Ordinal).ToList(), CodeGenerationJsonContext.Default.ListString);
                // 包已过 7 天到期被清掉，历史行仍记着当时的文件
                history.FileId = ids.NewId();
                table.GenerationStatus = CodeGenGenerationStatus.Generated;
                table.LastGeneratedAt = at;
            }
            else
            {
                history.GenerationStatus = CodeGenGenerationStatus.Failed;
                history.ErrorMessage = run.Error;
            }

            histories.Add(history);
        }

        if (histories.Count == 0)
        {
            return Result.Success();
        }

        await unitOfWork.ConnectionFor(typeof(SysCodeGenHistory)).Insertable(histories).ExecuteCommandAsync(ct).ConfigureAwait(false);
        // 有成功记录的表配置才回写，只写生成结果与最近生成时间两列
        var regenerated = pending.Values.Where(static t => t.GenerationStatus == CodeGenGenerationStatus.Generated).ToList();
        if (regenerated.Count > 0)
        {
            await client.Updateable(regenerated).UpdateColumns(static t => new { t.GenerationStatus, t.LastGeneratedAt }).ExecuteCommandAsync(ct).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 排出这张表会生成的文件
    /// </summary>
    /// <remarks>
    /// 按内建模板的分组、生成模式、范围与目标挑选，不真的渲染
    /// </remarks>
    /// <param name="table">表配置</param>
    /// <returns>模板编码与产物在包里的路径</returns>
    private static List<(string Template, string Path)> FilesOf(SysCodeGenTable table)
    {
        var module = table.ModuleName ?? table.ClassName;
        var ns = table.Namespace ?? "XiHan.BasicApp." + module;
        var resource = CodeGenContextBuilder.ResourceOf(table.ClassName);
        var actions = CodeGenActions.Normalize(table.EnabledActions);
        var newPackage = table.Target == CodeGenTarget.NewPackage;
        var files = new List<(string, string)>();
        foreach (var template in BuiltInTemplates.All)
        {
            var backend = template.Group is BuiltInTemplates.BackendCrud or BuiltInTemplates.BackendPackage;
            // 都满足才出：在生成范围里、包级文件与实体只给新建包、生成模式对得上、启停与打印要勾了才有
            var wanted = (backend ? table.Scope != CodeGenScope.FrontendOnly : table.Scope != CodeGenScope.BackendOnly)
                && (template.Group is not (BuiltInTemplates.BackendPackage or BuiltInTemplates.FrontendPackage) || newPackage)
                && (template.TemplateType == CodeGenTemplateType.Universal || template.TemplateType == table.TemplateType)
                && (!template.Code.StartsWith("backend.entity", StringComparison.Ordinal) || newPackage)
                && (template.Code != "backend.operation.set-status" || actions.Contains(CodeGenActions.Status))
                && (template.Code != "backend.print-data-source" || actions.Contains(CodeGenActions.Print));
            if (!wanted)
            {
                continue;
            }

            // 路径表达式里的变量换成这张表的名字
            var path = $"{template.FilePath}/{template.FileName}"
                .Replace("{{ Namespace }}", ns, StringComparison.Ordinal)
                .Replace("{{ ResourcePascal }}", CodeGenNaming.Pascalize(resource), StringComparison.Ordinal)
                .Replace("{{ Resource }}", resource, StringComparison.Ordinal)
                .Replace("{{ ModuleCode }}", module.ToLowerInvariant(), StringComparison.Ordinal)
                .Replace("{{ ModuleName }}", module, StringComparison.Ordinal)
                .Replace("{{ ClassName }}", table.ClassName, StringComparison.Ordinal);
            files.Add((template.Code, (backend ? "backend/" : "frontend/") + path));
        }

        return files;
    }

    /// <summary>
    /// 一次演示生成
    /// </summary>
    /// <param name="TableName">表名</param>
    /// <param name="DaysAgo">多少天之前</param>
    /// <param name="Minutes">在那一刻之后再偏移多少分钟</param>
    /// <param name="Delivery">交付方式</param>
    /// <param name="Error">失败原因，为空即成功</param>
    /// <param name="Operator">操作人的登录名</param>
    /// <param name="Ip">来源地址</param>
    /// <param name="DurationMs">耗时（毫秒）</param>
    private sealed record DemoRun(string TableName, int DaysAgo, int Minutes, CodeGenDeliveryType Delivery, string? Error, string Operator, string Ip, long DurationMs);
}
