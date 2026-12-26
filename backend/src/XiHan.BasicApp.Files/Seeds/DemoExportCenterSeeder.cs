// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Files.Infrastructure;
using XiHan.BasicApp.Files.Operations.ExportTasks;
using XiHan.BasicApp.Files.Operations.ImportTasks;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Files.Seeds;

/// <summary>
/// 一条演示导出任务
/// </summary>
/// <param name="Requester">发起人的登录名</param>
/// <param name="BusinessType">导出的列表操作</param>
/// <param name="TaskName">任务名称（同一发起人按它判断写没写过）</param>
/// <param name="Scope">范围</param>
/// <param name="Format">格式</param>
/// <param name="Status">状态</param>
/// <param name="HoursAgo">提交距今的小时数</param>
/// <param name="Columns">导出的列</param>
/// <param name="Rows">结果的数据行；成功且未到期的写成真实的临时文件</param>
/// <param name="Total">总行数（没有结果行时用）</param>
/// <param name="Processed">已处理行数（执行中用）</param>
/// <param name="Error">失败原因</param>
/// <param name="Query">查询快照</param>
internal sealed record DemoExportTask(
    string Requester,
    string BusinessType,
    string TaskName,
    ExportScope Scope,
    ExportFormat Format,
    ExportTaskStatus Status,
    double HoursAgo,
    IReadOnlyList<ExportColumnSnapshot> Columns,
    Func<IReadOnlyList<string[]>>? Rows = null,
    long Total = 0,
    long Processed = 0,
    string? Error = null,
    string? Query = null);

/// <summary>
/// 一条演示导入记录
/// </summary>
/// <param name="User">导入人的登录名</param>
/// <param name="PageCode">页面码</param>
/// <param name="ResourceCode">资源码（服务端导入才有）</param>
/// <param name="FileName">文件名（同一导入人同一页按它判断写没写过）</param>
/// <param name="HoursAgo">导入距今的小时数</param>
/// <param name="Total">总行数</param>
/// <param name="Errors">失败的行</param>
internal sealed record DemoImportHistory(string User, string PageCode, string? ResourceCode, string FileName, double HoursAgo, int Total, IReadOnlyList<ImportRowError> Errors);

/// <summary>
/// 导出中心与导入记录的演示种子
/// </summary>
/// <remarks>
/// 号段 900 + 30 + 6，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，排在演示文件之后：
/// 导出任务：平台与 <c>demo</c> 两侧、名册里几个人各自的任务（导出中心只列本人的），覆盖排队中、执行中、成功、失败四种状态；
/// 成功且 7 天内的结果按导出的写法存成真实的临时文件（能下载，到期由清理作业删），超过 7 天的只留文件名与大小、没有文件；
/// 失败原因有重启中断（<c>interrupted</c>）、已取消、权限不足与查询超时。排队与执行中的两条不在内存队列里、不会被执行，也没有进程替它们报活，后台收尾时（约两分钟一次）按中断记为失败
/// 导入记录：导入弹窗里「最近导入」读的留痕，覆盖全部成功、部分失败（带错误行）与全部失败
/// 运营数据只首写：任务按侧、发起人与任务名称，导入记录按侧、导入人、页面码与文件名，写过就不碰；发起人找不到即跳过
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
public sealed class DemoExportCenterSeeder(ITenantScopeRunner runner, SeedOptions options) : ISeeder
{
    private static readonly Dictionary<string, string> _personStates = new(StringComparer.Ordinal)
    {
        [nameof(DemoPersonState.Active)] = "正常",
        [nameof(DemoPersonState.Disabled)] = "停用",
        [nameof(DemoPersonState.Locked)] = "锁定",
    };

    private static readonly IReadOnlyList<ExportColumnSnapshot> _userColumns =
    [
        new("userName", "登录名", null, ExportValueType.Text),
        new("realName", "姓名", null, ExportValueType.Text),
        new("departmentName", "主部门", null, ExportValueType.Text),
        new("positionName", "岗位", null, ExportValueType.Text),
        new("status", "状态", _personStates, ExportValueType.Text),
    ];

    private static readonly IReadOnlyList<ExportColumnSnapshot> _logColumns =
    [
        new("occurredAt", "发生时间", null, ExportValueType.DateTime),
        new("userName", "操作人", null, ExportValueType.Text),
        new("operationId", "操作", null, ExportValueType.Text),
        new("succeeded", "结果", new Dictionary<string, string>(StringComparer.Ordinal) { ["true"] = "成功", ["false"] = "失败" }, ExportValueType.Text),
        new("durationMs", "耗时（毫秒）", null, ExportValueType.Text),
    ];

    /// <inheritdoc />
    public string Name => "files.demo-export-center";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 3) + 6;

    /// <summary>
    /// 各侧的导出任务
    /// </summary>
    internal static IReadOnlyDictionary<string, IReadOnlyList<DemoExportTask>> ExportTasks { get; } = new Dictionary<string, IReadOnlyList<DemoExportTask>>(StringComparer.Ordinal)
    {
        [DemoRoster.TenantId] =
        [
            new(DemoRoster.AdminUserName, "users.list", "全员名册", ExportScope.All, ExportFormat.Xlsx, ExportTaskStatus.Success, 7, _userColumns, Rows: () => Roster(_ => true)),
            new(DemoRoster.AdminUserName, "operation-logs.list", "近 7 天操作日志", ExportScope.SearchResult, ExportFormat.Csv, ExportTaskStatus.Success, 26, _logColumns, Rows: OperationLogs, Query: Search(("occurredAt", "between", "last-7-days"))),
            new(DemoRoster.AdminUserName, "roles.list", "角色与数据范围", ExportScope.All, ExportFormat.Xlsx, ExportTaskStatus.Success, 58, [new("code", "编码", null, ExportValueType.Text), new("name", "名称", null, ExportValueType.Text), new("dataScope", "数据范围", null, ExportValueType.Text)], Rows: Roles),
            new(DemoRoster.AdminUserName, "positions.list", "岗位列表", ExportScope.CurrentPage, ExportFormat.Csv, ExportTaskStatus.Success, 101, [new("code", "编码", null, ExportValueType.Text), new("name", "名称", null, ExportValueType.Text), new("isActive", "状态", new Dictionary<string, string>(StringComparer.Ordinal) { ["true"] = "启用", ["false"] = "停用" }, ExportValueType.Text)], Rows: Positions, Query: Page(1)),
            new(DemoRoster.AdminUserName, "login-logs.list", "11 月登录日志", ExportScope.SearchResult, ExportFormat.Xlsx, ExportTaskStatus.Success, 290, _logColumns, Total: 286, Query: Search(("occurredAt", "between", "2026-11"))),
            new(DemoRoster.AdminUserName, "users.list", "离职人员名单", ExportScope.SearchResult, ExportFormat.Csv, ExportTaskStatus.Success, 430, _userColumns, Total: 2, Query: Search(("status", "eq", "Disabled"))),
            new(DemoRoster.AdminUserName, "operation-logs.list", "全部操作日志", ExportScope.All, ExportFormat.Xlsx, ExportTaskStatus.Failed, 122, _logColumns, Total: 5820, Processed: 2400, Error: "interrupted"),
            new(DemoRoster.AdminUserName, "notifications.list", "通知公告汇总", ExportScope.SearchResult, ExportFormat.Xlsx, ExportTaskStatus.Failed, 75, [new("title", "标题", null, ExportValueType.Text), new("notificationType", "类型", null, ExportValueType.Text), new("publishedAt", "发布时间", null, ExportValueType.DateTime)], Error: "已取消", Query: Search(("isPublished", "eq", "true"))),
            new(DemoRoster.AdminUserName, "access-logs.list", "近 30 天访问日志", ExportScope.SearchResult, ExportFormat.Csv, ExportTaskStatus.Failed, 200, [new("occurredAt", "访问时间", null, ExportValueType.DateTime), new("path", "路径", null, ExportValueType.Text), new("statusCode", "状态码", null, ExportValueType.Text)], Error: "查询超时：时间范围内的访问日志太多，请缩小到 7 天以内再导出。", Query: Search(("occurredAt", "between", "last-30-days"))),
            new(DemoRoster.AdminUserName, "files.list", "文件清单", ExportScope.All, ExportFormat.Csv, ExportTaskStatus.Processing, 0.2, [new("originalName", "文件名", null, ExportValueType.Text), new("kind", "类型", null, ExportValueType.Text), new("size", "大小", null, ExportValueType.Text)], Total: 120, Processed: 54),
            new(DemoRoster.AdminUserName, "dict-items.list", "字典项备份", ExportScope.All, ExportFormat.Xlsx, ExportTaskStatus.Pending, 0.1, [new("dictCode", "字典", null, ExportValueType.Text), new("label", "标签", null, ExportValueType.Text), new("value", "值", null, ExportValueType.Text)]),
            new("hr", "users.list", "在职员工花名册", ExportScope.SearchResult, ExportFormat.Xlsx, ExportTaskStatus.Success, 20, _userColumns, Rows: () => Roster(p => p.State == DemoPersonState.Active), Query: Search(("status", "eq", "Active"))),
            new("hr", "positions.list", "岗位编制表", ExportScope.All, ExportFormat.Csv, ExportTaskStatus.Success, 150, [new("code", "编码", null, ExportValueType.Text), new("name", "名称", null, ExportValueType.Text), new("isActive", "状态", null, ExportValueType.Text)], Rows: Positions),
            new("denghui", "files.list", "财务部文件清单", ExportScope.SearchResult, ExportFormat.Xlsx, ExportTaskStatus.Success, 44, [new("originalName", "文件名", null, ExportValueType.Text), new("tags", "标签", null, ExportValueType.Text), new("createdAt", "上传时间", null, ExportValueType.DateTime)], Rows: FinanceFiles, Query: Search(("tags", "contains", "财务"))),
            new("songtao", "users.list", "销售部成员", ExportScope.SearchResult, ExportFormat.Xlsx, ExportTaskStatus.Failed, 36, _userColumns, Error: "权限不足：导出按发起人的身份执行，缺少 identity.users.read。", Query: Search(("departmentId", "eq", "sales"))),
        ],
        [TenantIds.Platform] =
        [
            new(SeedOptions.SuperAdminUserName, "tenants.list", "租户清单", ExportScope.All, ExportFormat.Xlsx, ExportTaskStatus.Success, 10, [new("tenantId", "租户编码", null, ExportValueType.Text), new("name", "名称", null, ExportValueType.Text), new("edition", "套餐", null, ExportValueType.Text), new("status", "状态", null, ExportValueType.Text)], Rows: Tenants),
            new(SeedOptions.SuperAdminUserName, "editions.list", "套餐清单", ExportScope.All, ExportFormat.Csv, ExportTaskStatus.Success, 72, [new("code", "编码", null, ExportValueType.Text), new("name", "名称", null, ExportValueType.Text)], Rows: () => [["free", "免费版"], ["basic", "基础版"], ["pro", "专业版"], ["enterprise", "企业版"]]),
            new(SeedOptions.SuperAdminUserName, "login-logs.list", "平台登录日志（11 月）", ExportScope.SearchResult, ExportFormat.Xlsx, ExportTaskStatus.Success, 360, _logColumns, Total: 412, Query: Search(("occurredAt", "between", "2026-11"))),
            new(SeedOptions.SuperAdminUserName, "exception-logs.list", "异常日志", ExportScope.SearchResult, ExportFormat.Csv, ExportTaskStatus.Failed, 140, [new("occurredAt", "发生时间", null, ExportValueType.DateTime), new("exceptionType", "异常类型", null, ExportValueType.Text), new("message", "消息", null, ExportValueType.Text)], Total: 960, Processed: 300, Error: "interrupted", Query: Search(("occurredAt", "between", "last-7-days"))),
            new(SeedOptions.SuperAdminUserName, "jobs.list", "定时任务清单", ExportScope.All, ExportFormat.Xlsx, ExportTaskStatus.Pending, 0.15, [new("name", "作业", null, ExportValueType.Text), new("schedule", "计划", null, ExportValueType.Text)]),
            new("platform.audit", "permission-change-logs.list", "第四季度权限变更", ExportScope.SearchResult, ExportFormat.Xlsx, ExportTaskStatus.Success, 30, [new("occurredAt", "变更时间", null, ExportValueType.DateTime), new("operator", "操作人", null, ExportValueType.Text), new("summary", "变更内容", null, ExportValueType.Text)], Rows: PermissionChanges, Query: Search(("occurredAt", "between", "2026-Q4"))),
            new("platform.audit", "operation-logs.list", "平台操作日志", ExportScope.All, ExportFormat.Csv, ExportTaskStatus.Failed, 220, _logColumns, Error: "已取消"),
        ],
    };

    /// <summary>
    /// 各侧的导入记录
    /// </summary>
    internal static IReadOnlyDictionary<string, IReadOnlyList<DemoImportHistory>> ImportHistories { get; } = new Dictionary<string, IReadOnlyList<DemoImportHistory>>(StringComparer.Ordinal)
    {
        [DemoRoster.TenantId] =
        [
            new(DemoRoster.AdminUserName, "identity.users", "users", "12 月新员工.xlsx", 14, 6, []),
            new(DemoRoster.AdminUserName, "identity.users", "users", "实习生批量导入.csv", 76, 8,
            [
                new(2, "手机号", "必填项为空"),
                new(5, "性别", "无效选项「未填」（可选值: 男、女、未知）"),
                new(7, null, "登录名 zhaolei 已存在"),
            ]),
            new(DemoRoster.AdminUserName, "identity.users", "users", "外包顾问.xlsx", 228, 3,
            [
                new(1, "主部门", "部门「外包中心」不存在"),
                new(2, "主部门", "部门「外包中心」不存在"),
                new(3, "入职日期", "无法识别的日期「2026/13/01」"),
            ]),
            new(DemoRoster.AdminUserName, "organization.positions", null, "岗位体系 2027.xlsx", 120, 10, [new(9, "编码", "岗位编码 intern 已存在")]),
            new(DemoRoster.AdminUserName, "settings.dicts", null, "业务字典.csv", 330, 4, []),
            new(DemoRoster.AdminUserName, "settings.dict-items", null, "客户行业.csv", 328, 12, [new(4, "值", "必填项为空"), new(11, "排序", "无法识别的数字「十」")]),
            new("hr", "identity.users", "users", "校招入职名单.xlsx", 40, 5, []),
            new("hr", "identity.users", "users", "通讯录更新.csv", 190, 9, [new(3, "邮箱", "邮箱格式不正确"), new(8, "主部门", "部门「行政部」不存在")]),
        ],
        [TenantIds.Platform] =
        [
            new(SeedOptions.SuperAdminUserName, "identity.users", "users", "平台运营人员.xlsx", 460, 4, []),
            new(SeedOptions.SuperAdminUserName, "identity.users", "users", "客服外包账号.csv", 96, 2, [new(1, "登录名", "登录名 platform.support 已存在"), new(2, "邮箱", "必填项为空")]),
            new(SeedOptions.SuperAdminUserName, "settings.configs", null, "通知参数.csv", 300, 3, [new(2, "数据类型", "无效选项「text」（可选值: String、Number、Boolean、Json）")]),
        ],
    };

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没打开演示数据就什么都不写
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 平台与演示租户各起一次独立的调用，哪一侧失败就停下报出来
        foreach (var side in new[] { TenantIds.Platform, DemoRoster.TenantId })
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
    /// 写一侧的演示导出任务与导入记录
    /// </summary>
    /// <param name="context">这一侧的调用上下文</param>
    /// <returns>写入失败时返回那个失败</returns>
    private static async ValueTask<Result> SeedSideAsync(InvocationContext context)
    {
        var side = SideRows.SideOf(context);
        var users = await DemoFilesSeeder.UsersOfAsync(context).ConfigureAwait(false);
        var now = context.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var exported = await SeedExportsAsync(context, side, users, now).ConfigureAwait(false);
        return exported.IsFailure ? exported : await SeedImportsAsync(context, side, users, now).ConfigureAwait(false);
    }

    /// <summary>
    /// 写一侧的演示导出任务
    /// </summary>
    /// <remarks>
    /// 按发起人与任务名称判断写没写过，写过（含已删除的）就不碰
    /// </remarks>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="side">侧</param>
    /// <param name="users">登录名到用户 ID</param>
    /// <param name="now">种子开始的时刻，各任务的时间由它往前推</param>
    /// <returns>结果文件存不进时返回那个失败</returns>
    private static async Task<Result> SeedExportsAsync(InvocationContext context, string side, Dictionary<string, Guid> users, DateTimeOffset now)
    {
        var plan = ExportTasks.TryGetValue(side, out var listed) ? listed : [];
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        var ids = context.Services.GetRequiredService<IIdGenerator<Guid>>();
        var cancellationToken = context.CancellationToken;
        // 名字是中文，IN 的值走参数：SqlSugar 拼成字面量时不带 N 前缀，SQL Server 的非中文排序规则下匹配不到
        var names = plan.Select(static t => t.TaskName).Distinct().ToList();
        var db = unitOfWork.ConnectionFor(typeof(SysExportTask));
        var written = (await db.Queryable<SysExportTask>().ClearFilter().Where(t => t.TenantId == side && SqlFunc.ContainsArrayUseSqlParameters(names, t.TaskName)).Select(t => new { t.RequesterId, t.TaskName }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(static t => (t.RequesterId, t.TaskName))
            .ToHashSet();
        var tasks = new List<SysExportTask>();
        foreach (var demo in plan)
        {
            // 发起人的账号已被删掉，或这条任务写过了，都跳过
            if (!users.TryGetValue(demo.Requester, out var requester) || written.Contains((requester, demo.TaskName)))
            {
                continue;
            }

            var task = await BuildAsync(context, demo, ids.NewId(), requester, now).ConfigureAwait(false);
            if (!task.TryGetValue(out var built))
            {
                return task.Error!;
            }

            tasks.Add(built);
        }

        // 直接用连接写库，先开事务，跟这次调用一起提交
        if (tasks.Count > 0)
        {
            await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
            await db.Insertable(tasks).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 把一条演示任务拼成任务行，成功的连同结果文件
    /// </summary>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="demo">演示任务</param>
    /// <param name="id">任务 ID</param>
    /// <param name="requester">发起人的用户 ID</param>
    /// <param name="now">种子开始的时刻</param>
    /// <returns>还没入库的任务行；结果文件存不进时返回那个失败</returns>
    private static async Task<Result<SysExportTask>> BuildAsync(InvocationContext context, DemoExportTask demo, Guid id, Guid requester, DateTimeOffset now)
    {
        var at = now.AddHours(-demo.HoursAgo);
        var rows = demo.Rows?.Invoke();
        var total = rows?.Count ?? demo.Total;
        // 排队中的与排队时就取消的从没开始执行，没有开始时间；完成时间按行数估一个耗时
        var started = demo.Status == ExportTaskStatus.Pending || demo.Error == "已取消" ? (DateTimeOffset?)null : at.AddSeconds(2);
        var finished = demo.Status is ExportTaskStatus.Success or ExportTaskStatus.Failed ? (started ?? at).AddSeconds(3 + (total / 400)) : (DateTimeOffset?)null;
        // 成功的处理完全部行，执行中与失败的停在中途
        var processed = demo.Status switch
        {
            ExportTaskStatus.Success => total,
            ExportTaskStatus.Processing or ExportTaskStatus.Failed => demo.Processed,
            _ => 0,
        };
        var task = new SysExportTask
        {
            Id = id,
            TenantId = SideRows.SideOf(context),
            BusinessType = demo.BusinessType,
            TaskName = demo.TaskName,
            Scope = demo.Scope,
            Format = demo.Format,
            Status = demo.Status,
            Progress = total > 0 ? (int)(processed * 100 / total) : demo.Status == ExportTaskStatus.Success ? 100 : 0,
            TotalCount = demo.Status == ExportTaskStatus.Pending || started is null ? 0 : total,
            ProcessedCount = processed,
            QuerySnapshot = demo.Query ?? (demo.Scope == ExportScope.All ? null : Page(1)),
            FieldsSnapshot = JsonSerializer.Serialize(demo.Columns.ToList(), FilesJsonContext.Default.ListExportColumnSnapshot),
            ErrorMessage = demo.Error,
            StartedAt = started,
            FinishedAt = finished,
            RequesterId = requester,
            CreatedAt = at,
            CreatedBy = requester.ToString(),
            ModifiedAt = finished,
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
        };
        // 没成功的没有结果文件，到这里就够了
        if (demo.Status != ExportTaskStatus.Success)
        {
            return task;
        }

        var fileName = demo.TaskName + ExportSinks.ExtensionOf(demo.Format);
        task.FileName = fileName;
        var expiresAt = finished!.Value.Add(ExportRunner.ResultLifetime);
        if (rows is null || expiresAt <= now)
        {
            // 过了 7 天的结果已被清理作业删掉，只留文件名与大约的大小
            task.FileSize = 2048 + (total * 96);
            return task;
        }

        var content = await DemoFileContents.TableAsync(demo.Format, [demo.Columns.Select(static c => c.Title).ToArray(), .. rows], context.CancellationToken).ConfigureAwait(false);
        var details = new FileDetails(FileAccessLevel.Authenticated, IsTemporary: true, expiresAt, "export", $"导出结果：{demo.TaskName}");
        var saved = await DemoFilesSeeder.UploadAsync(context, requester, fileName, content, details, source: "export").ConfigureAwait(false);
        if (!saved.TryGetValue(out var file))
        {
            return saved.Error!;
        }

        // 结果文件的时间跟着完成时间走；一天以前的算发起人下载过一次
        await DemoFilesSeeder.BackdateAsync(context, file.Id, finished.Value, demo.HoursAgo > 24 ? 1 : 0, demo.HoursAgo > 24 ? finished.Value.AddHours(1) : null, FileStatus.Normal).ConfigureAwait(false);
        task.FileId = file.Id;
        task.FileSize = file.Size;
        return task;
    }

    /// <summary>
    /// 写一侧的演示导入记录
    /// </summary>
    /// <remarks>
    /// 按导入人、页面码与文件名判断写没写过，写过就不碰；只有记录，没有源文件与结果文件
    /// </remarks>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="side">侧</param>
    /// <param name="users">登录名到用户 ID</param>
    /// <param name="now">种子开始的时刻，各记录的时间由它往前推</param>
    /// <returns>总是成功，写库出错即抛出</returns>
    private static async Task<Result> SeedImportsAsync(InvocationContext context, string side, Dictionary<string, Guid> users, DateTimeOffset now)
    {
        var plan = ImportHistories.TryGetValue(side, out var listed) ? listed : [];
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        var ids = context.Services.GetRequiredService<IIdGenerator<Guid>>();
        var cancellationToken = context.CancellationToken;
        // 文件名也是中文，IN 的值同样走参数
        var names = plan.Select(static h => h.FileName).Distinct().ToList();
        var db = unitOfWork.ConnectionFor(typeof(SysImportHistory));
        var written = (await db.Queryable<SysImportHistory>().ClearFilter().Where(h => h.TenantId == side && SqlFunc.ContainsArrayUseSqlParameters(names, h.FileName)).Select(h => new { h.UserId, h.PageCode, h.FileName }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(static h => (h.UserId, h.PageCode, h.FileName))
            .ToHashSet();
        var histories = new List<SysImportHistory>();
        foreach (var demo in plan)
        {
            // 导入人的账号已被删掉，或这条记录写过了，都跳过
            if (!users.TryGetValue(demo.User, out var user) || written.Contains((user, demo.PageCode, demo.FileName)))
            {
                continue;
            }

            // 一行可能有几条错误，按行号去重才是失败的行数
            var failed = demo.Errors.Select(static e => e.Row).Distinct().Count();
            histories.Add(new SysImportHistory
            {
                Id = ids.NewId(),
                TenantId = side,
                UserId = user,
                PageCode = demo.PageCode,
                ResourceCode = demo.ResourceCode,
                FileName = demo.FileName,
                TotalCount = demo.Total,
                SuccessCount = demo.Total - failed,
                FailCount = failed,
                ErrorSummary = demo.Errors.Count == 0 ? null : JsonSerializer.Serialize(demo.Errors.ToList(), FilesJsonContext.Default.ListImportRowError),
                CreatedAt = now.AddHours(-demo.HoursAgo),
                CreatedBy = user.ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            });
        }

        if (histories.Count > 0)
        {
            await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
            await db.Insertable(histories).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 没有筛选的查询快照
    /// </summary>
    /// <param name="index">页码</param>
    /// <returns>分页请求 JSON</returns>
    private static string Page(int index) => $$"""{"page":{"index":{{index}},"size":20},"filters":[],"keyword":null,"sorts":[]}""";

    /// <summary>
    /// 带筛选条件的查询快照
    /// </summary>
    /// <param name="filters">筛选条件：字段、操作符与值</param>
    /// <returns>分页请求 JSON</returns>
    private static string Search(params (string Field, string Operator, string Value)[] filters)
    {
        var conditions = new JsonArray();
        foreach (var (field, op, value) in filters)
        {
            conditions.Add(new JsonObject { ["field"] = field, ["operator"] = op, ["value"] = value });
        }

        return new JsonObject
        {
            ["page"] = new JsonObject { ["index"] = 1, ["size"] = 20 },
            ["filters"] = conditions,
            ["keyword"] = null,
            ["sorts"] = new JsonArray(),
        }.ToJsonString();
    }

    /// <summary>
    /// 名册里的人，列与 <c>_userColumns</c> 对应
    /// </summary>
    /// <param name="predicate">要哪些人</param>
    /// <returns>登录名、姓名、主部门、岗位与状态</returns>
    private static IReadOnlyList<string[]> Roster(Func<DemoPerson, bool> predicate)
    {
        var departments = DemoRoster.Departments.ToDictionary(static d => d.Code, static d => d.Name, StringComparer.Ordinal);
        var positions = DemoRoster.Positions.ToDictionary(static p => p.Code, static p => p.Name, StringComparer.Ordinal);
        return [.. DemoRoster.People.Where(predicate).Select(p => new[] { p.UserName, p.RealName, departments.GetValueOrDefault(p.Department, p.Department), positions.GetValueOrDefault(p.Position, p.Position), _personStates[p.State.ToString()] })];
    }

    /// <summary>
    /// 名册里的岗位
    /// </summary>
    /// <returns>编码、名称与状态</returns>
    private static IReadOnlyList<string[]> Positions() => [.. DemoRoster.Positions.Select(static p => new[] { p.Code, p.Name, p.Active ? "启用" : "停用" })];

    /// <summary>
    /// 演示租户的角色与数据范围
    /// </summary>
    /// <returns>编码、名称与数据范围</returns>
    private static IReadOnlyList<string[]> Roles() =>
    [
        [DemoRoster.EmployeeRole, "普通员工", "仅本人"],
        [DemoRoster.DepartmentManagerRole, "部门经理", "本部门及下级"],
        [DemoRoster.HrSpecialistRole, "人事专员", "自定义"],
        [DemoRoster.FinanceRole, "财务", "本部门"],
        [DemoRoster.SalesRole, "销售", "仅本人"],
        [DemoRoster.AuditorRole, "审计员", "全部"],
        [DemoRoster.InternRole, "实习生", "仅本人"],
    ];

    /// <summary>
    /// 演示租户与名册里的其他租户
    /// </summary>
    /// <returns>租户编码、名称、套餐与状态</returns>
    private static IReadOnlyList<string[]> Tenants() =>
    [
        [DemoRoster.TenantId, "演示租户", "enterprise", "Active"],
        .. DemoRoster.OtherTenants.Select(static t => new[] { t.TenantId, t.Name, t.Edition, t.State.ToString() }),
    ];

    /// <summary>
    /// 操作日志的示例行，列与 <c>_logColumns</c> 对应
    /// </summary>
    /// <remarks>
    /// 内容由序号算出，每次生成的都一样
    /// </remarks>
    /// <returns>发生时间、操作人、操作、结果与耗时</returns>
    private static IReadOnlyList<string[]> OperationLogs()
    {
        string[] operations = ["users.update", "roles.update", "files.upload", "notifications.create", "workflow-instances.start", "users.reset-password", "departments.update", "reports.publish"];
        var people = DemoRoster.People.Where(static p => p.State == DemoPersonState.Active).Take(10).ToList();
        var start = new DateTimeOffset(2026, 12, 3, 9, 12, 0, TimeSpan.FromHours(8));
        // 16 行：时间依次往后排，操作人与操作轮着取，每 7 行有一行失败
        return [.. Enumerable.Range(0, 16).Select(i => new[]
        {
            start.AddMinutes(i * 197).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            people[i % people.Count].UserName,
            operations[i % operations.Length],
            i % 7 == 3 ? "失败" : "成功",
            (35 + (i * 23 % 180)).ToString(CultureInfo.InvariantCulture),
        })];
    }

    /// <summary>
    /// 演示文件里带「财务」标签的
    /// </summary>
    /// <returns>文件名、标签与上传时间</returns>
    private static IReadOnlyList<string[]> FinanceFiles() =>
    [
        .. DemoFilesSeeder.Files[DemoRoster.TenantId]
            .Where(static f => f.Tags?.Contains("财务", StringComparison.Ordinal) == true)
            .Select(static f => new[] { f.Name, f.Tags!, $"{Math.Round(f.DaysAgo)} 天前" }),
    ];

    /// <summary>
    /// 第四季度权限变更的示例行
    /// </summary>
    /// <returns>变更时间、操作人与变更内容</returns>
    private static IReadOnlyList<string[]> PermissionChanges() =>
    [
        ["2026-10-09 10:21", "superadmin", "演示租户：新增角色「审计员」，数据范围全部"],
        ["2026-10-22 15:03", "platform.ops", "平台：平台运维角色授予存储配置的维护权限"],
        ["2026-11-04 09:47", "superadmin", "演示租户：实习生角色停用"],
        ["2026-11-18 17:30", "platform.ops", "示例科技：客户支持成员加入，授予租户管理员"],
        ["2026-12-02 11:12", "superadmin", "平台：外包开发账号停用并收回全部角色"],
    ];
}
