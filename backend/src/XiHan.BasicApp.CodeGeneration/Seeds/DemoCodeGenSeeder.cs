// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.CodeGeneration.Domain.Entities;
using XiHan.BasicApp.CodeGeneration.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Security;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.Abstractions.Schema;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.CodeGeneration.Seeds;

/// <summary>
/// 演示代码生成种子
/// </summary>
/// <remarks>
/// 号段 900 + 70，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，只在平台一侧。外部数据源覆盖四种库、启用与停用、测试成功、失败与从没测过，地址都是 <c>example.com</c> 下的占位、口令是占位串：
/// 只有用户点测试连接、导入表或零代码运行时才会去连，没有启动时或后台的连接
/// 表配置一部分从主库导入（读主库结构再按推断建出，含主从与树表），一部分是外部库的业务表（结构写在这里、不连库，按同一套推断建出），再按人工改过的样子绑上字典、常量、关联表与关联树
/// 生成结果都是未生成，由历史种子按它写的生成记录回写；创建时间按演示时间线回写，所以经工作单元的连接直接插入
/// 运营数据只首写：数据源按名称、表配置按表名（都含已删除的），写过就不再碰；数据源被删了，它名下的演示表也不再补
/// </remarks>
/// <param name="tables">表配置规则</param>
/// <param name="reader">框架的读库结构</param>
/// <param name="inference">推断</param>
/// <param name="users">用户仓储</param>
/// <param name="unitOfWork">工作单元</param>
/// <param name="secrets">密钥保护</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoCodeGenSeeder(
    CodeGenTableService tables,
    ISchemaReader reader,
    CodeGenInference inference,
    IRepository<SysUser, Guid> users,
    SqlSugarUnitOfWork unitOfWork,
    ISecretProtector secrets,
    SeedOptions options,
    TimeProvider clock,
    IIdGenerator<Guid> ids) : ISeeder
{
    private const string Crm = "CRM 业务库";
    private const string Erp = "ERP 报表库";
    private const string Warehouse = "数据仓库";
    private const string Oa = "旧 OA 库";
    private const string Pos = "门店 POS 库";

    // 口令与连接串里的占位密码：只为让测试连接有东西可发，任何库都不认
    private const string PlaceholderPassword = "demo-placeholder-0000";

    private const string CustomerSources = """[{"value":"web","label":"官网"},{"value":"referral","label":"转介绍"},{"value":"exhibition","label":"展会"},{"value":"cold_call","label":"电话拓客"}]""";
    private const string FollowTypes = """[{"value":"visit","label":"上门拜访"},{"value":"phone","label":"电话"},{"value":"wechat","label":"微信"},{"value":"email","label":"邮件"}]""";
    private const string Units = """[{"value":"pcs","label":"个"},{"value":"set","label":"套"},{"value":"unit","label":"台"},{"value":"year","label":"年"}]""";
    private const string LeaveTypes = """[{"value":"annual","label":"年假"},{"value":"sick","label":"病假"},{"value":"personal","label":"事假"}]""";

    private static readonly DemoSource[] _sources =
    [
        new(Crm, "客户、联系人与跟进记录所在的业务库（只读账号）", CodeGenDatabaseType.PostgreSql, "crm-pg.example.com", 5432, "crm", "codegen_reader", "SSL Mode=Require;Pooling=false", 15, IsDefault: true, CodeGenStatus.Active, 26, new(2, true, null), null, null),
        new(Erp, "采购与供应商报表库", CodeGenDatabaseType.SqlServer, "erp-sql.example.com", 1433, "ERP_Report", "report_ro", "Encrypt=True;TrustServerCertificate=False", 30, IsDefault: false, CodeGenStatus.Active, 22, new(1, false, "The probe did not finish within 30 seconds."), "最近一次测试超时，已联系 ERP 管理员确认防火墙", null),
        new(Warehouse, "数据组的分析库，等开通只读账号", CodeGenDatabaseType.MySql, "dw-mysql.example.com", 3306, "dw", "bi_reader", null, 30, IsDefault: false, CodeGenStatus.Disabled, 9, null, "账号未开通，先停用", null),
        new(Oa, "已下线的 OA 系统，只留历史表配置", CodeGenDatabaseType.Oracle, "oa-ora.example.com", 1521, "ORCLPDB1", "OA_READ", null, 30, IsDefault: false, CodeGenStatus.Disabled, 29, new(20, false, "ORA-12541: TNS:no listener"), "OA 已下线", null),
        new(Pos, "门店收银库，用显式连接串接入", CodeGenDatabaseType.MySql, "pos-db.example.com", 3306, "pos", "pos_reader", null, 15, IsDefault: false, CodeGenStatus.Active, 7, new(6, true, null), null, $"Server=pos-db.example.com;Port=3306;Database=pos;Uid=pos_reader;Pwd={PlaceholderPassword};SslMode=Required"),
    ];

    // 主库的表：结构读主库，推断出的配置再按演示改
    private static readonly DemoTable[] _primaryTables =
    [
        new("sys_dict", null, 19, "平台运维", t => t.Rename("字典").Actions("create,update,delete,export,status")),
        new("sys_dict_item", null, 19, "平台运维", t => t.Rename("字典项").Detail("sys_dict", "dict_id")),
        new("sys_config", null, 2, "平台运维", t => t.Rename("系统参数").Remark("刚导入，还没调列配置")),
        new("sys_menu", null, 5, "超级管理员", t => t.Rename("菜单")),
        new("sys_department", null, 12, "超级管理员", t => t.Rename("部门").Actions("create,update,delete,export,status")),
    ];

    // PostgreSQL 业务表共有的审计列：写在外部表之前，静态字段按书写顺序初始化
    private static readonly ColumnInfo[] _pgAudit =
    [
        Of("created_at", "timestamptz", "创建时间", required: true),
        Text("created_by", 64, "创建人"),
        Of("modified_at", "timestamptz", "修改时间"),
        Of("is_deleted", "bool", "是否删除", required: true),
    ];

    // 外部库的业务表：结构写在这里，不连库
    private static readonly DemoTable[] _externalTables =
    [
        new("crm_customer", Crm, 13, "超级管理员", t => t.Package("Customer", "Crm").Actions("create,update,delete,export,import,status,print")
            .Dict("level", "demo_customer_level", CodeGenHtmlType.Select)
            .Dict("region_code", "demo_region", CodeGenHtmlType.TreeSelect)
            .Tree("owner_department_id", "sys_department")
            .Const("source", CustomerSources, CodeGenHtmlType.Radio)
            .Unique("code"),
            "客户表",
            [Uuid("id", "主键", pk: true), Text("code", 32, "客户编号", required: true), Text("name", 100, "客户名称", required: true), Text("level", 20, "客户等级", required: true), Text("region_code", 20, "所在地区"), Uuid("owner_department_id", "负责部门"), Text("source", 20, "客户来源"), Text("contact_phone", 20, "联系电话"), Text("email", 100, "邮箱"), Text("address", 200, "地址"), Number("credit_limit", "numeric", 18, 2, "信用额度"), Of("status", "int2", "状态", required: true), Text("remark", 500, "备注"), .. _pgAudit]),
        new("crm_contact", Crm, 13, "超级管理员", t => t.Package("Contact", "Crm").Detail("crm_customer", "customer_id"),
            "联系人表",
            [Uuid("id", "主键", pk: true), Uuid("customer_id", "所属客户", required: true), Text("name", 50, "姓名", required: true), Text("mobile", 20, "手机号"), Text("email", 100, "邮箱"), Text("position", 50, "职务"), Of("is_primary", "bool", "主要联系人", required: true), Of("birthday", "date", "生日"), .. _pgAudit]),
        new("crm_followup", Crm, 11, "超级管理员", t => t.Package("Followup", "Crm")
            .Relation("customer_id", "crm_customer", "name")
            .Relation("contact_id", "crm_contact", "name")
            .Const("follow_type", FollowTypes, CodeGenHtmlType.Select),
            "跟进记录表",
            [Uuid("id", "主键", pk: true), Uuid("customer_id", "客户", required: true), Uuid("contact_id", "联系人"), Text("follow_type", 20, "跟进方式", required: true), Of("content", "text", "跟进内容", required: true), Of("next_follow_at", "timestamptz", "下次跟进时间"), .. _pgAudit]),
        new("crm_product_category", Crm, 4, "平台运维", t => t.Package("ProductCategory", "Crm"),
            "产品分类表",
            [Uuid("id", "主键", pk: true), Uuid("parent_id", "上级分类"), Text("name", 50, "分类名称", required: true), Of("order", "int4", "排序", required: true), .. _pgAudit]),
        new("crm_product", Crm, 4, "平台运维", t => t.Package("Product", "Crm")
            .Tree("category_id", "crm_product_category")
            .Const("unit", Units, CodeGenHtmlType.Select)
            .Unique("sku"),
            "产品表",
            [Uuid("id", "主键", pk: true), Uuid("category_id", "产品分类", required: true), Text("sku", 50, "SKU", required: true), Text("name", 100, "产品名称", required: true), Text("unit", 10, "单位", required: true), Number("price", "numeric", 18, 2, "单价", required: true), Of("stock", "int4", "库存", required: true), Text("image_url", 500, "产品图片"), Of("on_sale", "bool", "是否在售", required: true), Of("description", "text", "产品介绍"), .. _pgAudit]),
        new("crm_legacy_quote", Crm, 25, "超级管理员", t => t.Package("LegacyQuote", "Crm").Disable("旧报价表已迁到新系统，只留配置备查"),
            "旧报价单表",
            [Uuid("id", "主键", pk: true), Text("quote_no", 30, "报价单号", required: true), Text("customer_name", 100, "客户名称", required: true), Number("amount", "numeric", 18, 2, "报价金额", required: true), Of("quoted_at", "timestamptz", "报价时间", required: true)]),
        new("erp_purchase_order", Erp, 16, "平台运维", t => t.Package("PurchaseOrder", "Erp").Actions("create,update,delete,export,print")
            .Relation("supplier_id", "erp_supplier", "name"),
            "采购订单表",
            [Of("id", "uniqueidentifier", "主键", pk: true), Text("order_no", 30, "订单号", "nvarchar", required: true), Of("supplier_id", "uniqueidentifier", "供应商", required: true), Of("order_date", "date", "下单日期", required: true), Number("total_amount", "decimal", 18, 2, "订单金额", required: true), Of("status", "int", "状态", required: true), Text("approved_by", 50, "审批人", "nvarchar"), Text("remark", 500, "备注", "nvarchar"), Of("created_at", "datetime2", "创建时间", required: true), Text("created_by", 64, "创建人", "nvarchar")]),
        new("erp_purchase_order_line", Erp, 16, "平台运维", t => t.Package("PurchaseOrderLine", "Erp").Detail("erp_purchase_order", "order_id"),
            "采购订单明细表",
            [Of("id", "uniqueidentifier", "主键", pk: true), Of("order_id", "uniqueidentifier", "所属订单", required: true), Of("line_no", "int", "行号", required: true), Text("material_code", 30, "物料编码", "nvarchar", required: true), Text("material_name", 100, "物料名称", "nvarchar", required: true), Number("quantity", "decimal", 18, 3, "数量", required: true), Number("unit_price", "decimal", 18, 2, "单价", required: true), Number("amount", "decimal", 18, 2, "金额", required: true)]),
        new("erp_supplier", Erp, 21, "平台运维", t => t.Package("Supplier", "Erp").Scope(CodeGenScope.BackendOnly).Unique("code"),
            "供应商表",
            [Of("id", "uniqueidentifier", "主键", pk: true), Text("code", 20, "供应商编码", "nvarchar", required: true), Text("name", 100, "供应商名称", "nvarchar", required: true), Text("contact", 50, "联系人", "nvarchar"), Text("phone", 20, "联系电话", "nvarchar"), Of("rating", "tinyint", "评级"), Of("is_active", "bit", "是否合作中", required: true)]),
        new("OA_LEAVE_REQUEST", Oa, 28, "超级管理员", t => t.Package("LeaveRequest", "Oa").Const("LEAVE_TYPE", LeaveTypes, CodeGenHtmlType.Select).Disable("旧 OA 库已停用，只留配置备查"),
            "请假单表",
            [Number("ID", "NUMBER", 18, 0, "主键", pk: true), Text("APPLICANT", 50, "申请人", "VARCHAR2", required: true), Text("DEPT_NAME", 100, "所在部门", "VARCHAR2"), Text("LEAVE_TYPE", 20, "请假类型", "VARCHAR2", required: true), Of("START_DATE", "DATE", "开始日期", required: true), Of("END_DATE", "DATE", "结束日期", required: true), Number("DAYS", "NUMBER", 4, 1, "天数", required: true), Text("REASON", 500, "事由", "VARCHAR2"), Number("STATUS", "NUMBER", 2, 0, "状态", required: true)]),
        new("pos_store", Pos, 6, "平台运维", t => t.Package("Store", "Pos").Unique("store_code"),
            "门店表",
            [Of("id", "bigint", "主键", pk: true, identity: true), Text("store_code", 20, "门店编码", required: true), Text("store_name", 100, "门店名称", required: true), Text("city", 50, "所在城市"), Text("manager", 50, "店长"), Text("phone", 20, "联系电话"), Of("opened_on", "date", "开业日期"), Of("is_open", "bit", "营业中", required: true), Of("created_at", "datetime", "创建时间", required: true)]),
    ];

    /// <inheritdoc />
    public string Name => "codegeneration.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 70;

    /// <summary>
    /// 演示的全部表名
    /// </summary>
    public static IReadOnlyList<string> TableNames { get; } = [.. _primaryTables.Concat(_externalTables).Select(static t => t.Name)];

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
        // taken 含已删除的，写过的表不再写；tableIds 只留没删的，供关联与主从查找
        var client = unitOfWork.ConnectionFor(typeof(SysCodeGenTable));
        var existingTables = await client.Queryable<SysCodeGenTable>().Select(t => new { t.Id, t.TableName, t.IsDeleted }).ToListAsync(ct).ConfigureAwait(false);
        var taken = existingTables.Select(static t => t.TableName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tableIds = existingTables.Where(static t => !t.IsDeleted).GroupBy(static t => t.TableName, StringComparer.OrdinalIgnoreCase).ToDictionary(static g => g.Key, static g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        // 先读主库结构，再写库
        var schemas = new Dictionary<string, TableSchema>(StringComparer.OrdinalIgnoreCase);
        var primaryNames = _primaryTables.Select(static t => t.Name).Where(n => !taken.Contains(n)).ToList();
        var primary = await tables.SourceOfAsync(null, ct).ConfigureAwait(false);
        if (primaryNames.Count > 0 && primary.TryGetValue(out var primarySource))
        {
            var read = await reader.GetTablesAsync(null, primaryNames, ct).ConfigureAwait(false);
            if (read.TryGetValue(out var found))
            {
                for (var i = 0; i < primaryNames.Count; i++)
                {
                    // 按部署方式不在主库的表（如租户独立库的表）跳过
                    if (found[i].TryGetValue(out var schema) && schema.Columns.Count > 0)
                    {
                        schemas[primaryNames[i]] = schema;
                    }
                }
            }
        }

        // 下面直接经连接写库，先确保在事务里
        await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
        // 创建人按显示名对应到平台账号
        var people = (await users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(static u => u.HomeTenantId == TenantIds.Platform)), ct).ConfigureAwait(false))
            .GroupBy(static u => u.DisplayName, StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.First().Id.ToString(), StringComparer.Ordinal);
        var sourceIds = await WriteSourcesAsync(now, people, ct).ConfigureAwait(false);

        var plans = new List<(DemoTable Demo, SysCodeGenTable Table, List<SysCodeGenTableColumn> Columns)>();
        var primaryType = primary.TryGetValue(out var p) ? p.DatabaseType : CodeGenDatabaseType.PostgreSql;
        // 主库的表按读到的结构建，外部库的表按写在这里的结构建
        foreach (var demo in _primaryTables.Where(t => schemas.ContainsKey(t.Name)))
        {
            plans.Add(await BuildAsync(demo, schemas[demo.Name], null, primaryType, now, people, ct).ConfigureAwait(false));
        }

        foreach (var demo in _externalTables.Where(t => !taken.Contains(t.Name)))
        {
            if (!sourceIds.TryGetValue(demo.Source!, out var source))
            {
                // 数据源被删了，它名下的表也不再补
                continue;
            }

            var schema = new TableSchema(new TableInfo { Name = demo.Name, Comment = demo.Comment, PhysicalTables = [demo.Name] }, [.. demo.Columns!.Select(static (c, i) => c with { Ordinal = i + 1 })]);
            plans.Add(await BuildAsync(demo, schema, source.Id, source.Type, now, people, ct).ConfigureAwait(false));
        }

        // 全部建好、ID 都登记之后再套人工改动，互相关联的表才都找得到
        foreach (var plan in plans)
        {
            tableIds[plan.Table.TableName] = plan.Table.Id;
        }

        // 关联与主从按表名找表配置，找不到（没写成或被删了）就不绑
        foreach (var plan in plans)
        {
            var shape = new Shape(plan.Table, plan.Columns, tableIds);
            var beforeTable = CodeGenModifiedFields.Snapshot(plan.Table, CodeGenTableService.TrackedTableFields);
            var beforeColumns = plan.Columns.ToDictionary(static c => c.ColumnName, static c => CodeGenModifiedFields.Snapshot(c, CodeGenTableService.TrackedColumnFields), StringComparer.Ordinal);
            plan.Demo.Configure(shape);
            // 套用之后变了的字段照真实保存的做法记为人工改过
            plan.Table.UserModifiedFields = CodeGenModifiedFields.Merge(null, plan.Table, beforeTable);
            foreach (var column in plan.Columns)
            {
                column.UserModifiedFields = CodeGenModifiedFields.Merge(null, column, beforeColumns[column.ColumnName]);
                if (column.UserModifiedFields is not null)
                {
                    column.ModifiedAt = plan.Table.ModifiedAt;
                }
            }
        }

        if (plans.Count > 0)
        {
            await client.Insertable(plans.Select(static p => p.Table).ToList()).ExecuteCommandAsync(ct).ConfigureAwait(false);
            await unitOfWork.ConnectionFor(typeof(SysCodeGenTableColumn)).Insertable(plans.SelectMany(static p => p.Columns).ToList()).ExecuteCommandAsync(ct).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 新的并发戳
    /// </summary>
    /// <returns>32 位十六进制</returns>
    private static string Stamp() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// 一列的结构
    /// </summary>
    /// <param name="name">列名</param>
    /// <param name="type">库里的类型名</param>
    /// <param name="comment">列注释</param>
    /// <param name="required">是否不可空</param>
    /// <param name="pk">是否主键，主键一律不可空</param>
    /// <param name="identity">是否自增</param>
    /// <returns>列的结构</returns>
    private static ColumnInfo Of(string name, string type, string comment, bool required = false, bool pk = false, bool identity = false)
        => new() { Name = name, DataType = type, Comment = comment, IsNullable = !required && !pk, IsPrimaryKey = pk, IsIdentity = identity };

    /// <summary>
    /// 一个 uuid 列
    /// </summary>
    /// <param name="name">列名</param>
    /// <param name="comment">列注释</param>
    /// <param name="required">是否不可空</param>
    /// <param name="pk">是否主键</param>
    /// <returns>列的结构</returns>
    private static ColumnInfo Uuid(string name, string comment, bool required = false, bool pk = false) => Of(name, "uuid", comment, required, pk);

    /// <summary>
    /// 一个带长度的字符列
    /// </summary>
    /// <param name="name">列名</param>
    /// <param name="length">长度</param>
    /// <param name="comment">列注释</param>
    /// <param name="type">库里的类型名</param>
    /// <param name="required">是否不可空</param>
    /// <returns>列的结构</returns>
    private static ColumnInfo Text(string name, int length, string comment, string type = "varchar", bool required = false)
        => Of(name, type, comment, required) with { Length = length };

    /// <summary>
    /// 一个带精度的数值列
    /// </summary>
    /// <param name="name">列名</param>
    /// <param name="type">库里的类型名</param>
    /// <param name="precision">精度</param>
    /// <param name="scale">小数位</param>
    /// <param name="comment">列注释</param>
    /// <param name="required">是否不可空</param>
    /// <param name="pk">是否主键</param>
    /// <returns>列的结构</returns>
    private static ColumnInfo Number(string name, string type, int precision, int scale, string comment, bool required = false, bool pk = false)
        => Of(name, type, comment, required, pk) with { Precision = precision, Scale = scale };

    /// <summary>
    /// 首写演示数据源
    /// </summary>
    /// <remarks>
    /// 按名称判断写没写过，已删除的也算写过
    /// </remarks>
    /// <param name="now">当前时间，各条时间由它往回推</param>
    /// <param name="people">显示名到用户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>没删的数据源（原有的与新写的），按名称索引</returns>
    private async Task<Dictionary<string, (Guid Id, CodeGenDatabaseType Type)>> WriteSourcesAsync(DateTimeOffset now, IReadOnlyDictionary<string, string> people, CancellationToken cancellationToken)
    {
        var client = unitOfWork.ConnectionFor(typeof(SysCodeGenDataSource));
        var existing = await client.Queryable<SysCodeGenDataSource>().Select(s => new { s.Id, s.SourceName, s.DatabaseType, s.IsDeleted }).ToListAsync(cancellationToken).ConfigureAwait(false);
        // 已经有缺省数据源就不抢
        var hasDefault = await client.Queryable<SysCodeGenDataSource>().AnyAsync(s => s.IsDefault && !s.IsDeleted, cancellationToken).ConfigureAwait(false);
        var names = existing.Select(static s => s.SourceName).ToHashSet(StringComparer.Ordinal);
        var result = existing.Where(static s => !s.IsDeleted).GroupBy(static s => s.SourceName, StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => (g.First().Id, g.First().DatabaseType), StringComparer.Ordinal);
        var rows = new List<SysCodeGenDataSource>();
        // 没写过的才建；最近一次测试的结果直接写上，不真去连
        foreach (var demo in _sources.Where(s => !names.Contains(s.Name)))
        {
            var id = ids.NewId();
            var created = now.AddDays(-demo.CreatedDaysAgo);
            rows.Add(new SysCodeGenDataSource
            {
                Id = id,
                ConcurrencyStamp = Stamp(),
                CreatedAt = created,
                CreatedBy = people.GetValueOrDefault("超级管理员"),
                ModifiedAt = demo.Test is null ? null : now.AddDays(-demo.Test.DaysAgo),
                SourceName = demo.Name,
                SourceDescription = demo.Description,
                DatabaseType = demo.Type,
                Host = demo.Host,
                Port = demo.Port,
                DatabaseName = demo.Database,
                UserName = demo.User,
                // 用显式连接串的不另存口令，两样都加密
                Password = demo.ConnectionString is null ? secrets.Protect(CodeGenDataSourceService.PasswordPurpose, PlaceholderPassword) : null,
                ConnectionString = demo.ConnectionString is null ? null : secrets.Protect(CodeGenDataSourceService.ConnectionStringPurpose, demo.ConnectionString),
                ExtraParams = demo.ExtraParams,
                ConnectionTimeout = demo.Timeout,
                IsDefault = demo.IsDefault && !hasDefault,
                LastTestAt = demo.Test is null ? null : now.AddDays(-demo.Test.DaysAgo),
                LastTestResult = demo.Test?.Succeeded ?? false,
                LastTestMessage = demo.Test switch
                {
                    null => null,
                    { Succeeded: true } => "连接成功。",
                    var failed => $"无法连接数据源 '{CodeGenDataSourceService.RegistryName(id)}'：{failed.Reason}",
                },
                Status = demo.Status,
                Order = (Array.IndexOf(_sources, demo) + 1) * 10,
                Remark = demo.Remark,
            });
            result[demo.Name] = (id, demo.Type);
        }

        if (rows.Count > 0)
        {
            await client.Insertable(rows).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// 建出一张演示表的表配置与列配置
    /// </summary>
    /// <remarks>
    /// 照导入的做法按推断建，人工改动由调用方再套
    /// </remarks>
    /// <param name="demo">演示表的定义</param>
    /// <param name="schema">表结构，主库的读来、外部库的写在这里</param>
    /// <param name="dataSourceId">数据源 ID，为空即主库</param>
    /// <param name="database">数据库类型</param>
    /// <param name="now">当前时间，创建时间由它往回推</param>
    /// <param name="people">显示名到用户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>演示表、表配置与列配置，还没落库</returns>
    private async Task<(DemoTable, SysCodeGenTable, List<SysCodeGenTableColumn>)> BuildAsync(DemoTable demo, TableSchema schema, Guid? dataSourceId, CodeGenDatabaseType database, DateTimeOffset now, IReadOnlyDictionary<string, string> people, CancellationToken cancellationToken)
    {
        var suggestion = await inference.InferAsync(schema, database, dataSourceId is null, demo.Author, cancellationToken).ConfigureAwait(false);
        var created = now.AddDays(-demo.CreatedDaysAgo);
        var author = people.GetValueOrDefault(demo.Author);
        var table = new SysCodeGenTable
        {
            Id = ids.NewId(),
            ConcurrencyStamp = Stamp(),
            CreatedAt = created,
            CreatedBy = author,
            // 导入后约二十分钟配好
            ModifiedAt = created.AddMinutes(20),
            ModifiedBy = author,
            TableName = schema.Table.Name,
            TableComment = schema.Table.Comment,
            ClassName = suggestion.ClassName,
            Namespace = suggestion.Namespace,
            ModuleName = suggestion.ModuleName,
            BusinessName = suggestion.BusinessName,
            FunctionName = suggestion.FunctionName,
            Author = suggestion.Author,
            DatabaseType = database,
            DataSourceId = dataSourceId,
            PrimaryKeyColumn = suggestion.PrimaryKeyColumn,
            TemplateType = suggestion.TemplateType,
            TreeParentColumn = suggestion.TreeParentColumn,
            TreeNameColumn = suggestion.TreeNameColumn,
            Target = suggestion.FromRegisteredEntity ? CodeGenTarget.ExistingPackage : CodeGenTarget.NewPackage,
        };
        var columns = suggestion.Columns.Select(c => new SysCodeGenTableColumn
        {
            Id = ids.NewId(),
            ConcurrencyStamp = Stamp(),
            CreatedAt = created,
            CreatedBy = author,
            TableId = table.Id,
            ColumnName = c.ColumnName,
            ColumnComment = c.ColumnComment,
            ColumnType = c.ColumnType,
            CSharpType = c.CSharpType,
            CSharpProperty = c.CSharpProperty,
            TsType = c.TsType,
            HtmlType = c.HtmlType,
            QueryType = c.QueryType,
            DictSelectorType = c.DictSelectorType,
            EnumTypeName = c.EnumTypeName,
            ColumnLength = c.Length,
            DecimalDigits = c.DecimalDigits,
            IsPrimaryKey = c.IsPrimaryKey,
            IsIdentity = c.IsIdentity,
            IsNullable = c.IsNullable,
            IsRequired = c.IsRequired,
            IsList = c.IsList,
            IsInsert = c.IsInsert,
            IsEdit = c.IsEdit,
            IsQuery = c.IsQuery,
            Order = c.Order,
        }).ToList();
        return (demo, table, columns);
    }

    /// <summary>
    /// 一个演示数据源
    /// </summary>
    /// <param name="Name">名称</param>
    /// <param name="Description">描述</param>
    /// <param name="Type">数据库类型</param>
    /// <param name="Host">主机</param>
    /// <param name="Port">端口</param>
    /// <param name="Database">库名</param>
    /// <param name="User">账号</param>
    /// <param name="ExtraParams">附加参数</param>
    /// <param name="Timeout">连接超时（秒）</param>
    /// <param name="IsDefault">是否缺省，库里已有缺省数据源时不生效</param>
    /// <param name="Status">启停状态</param>
    /// <param name="CreatedDaysAgo">多少天前建的</param>
    /// <param name="Test">最近一次测试，从没测过为空</param>
    /// <param name="Remark">备注</param>
    /// <param name="ConnectionString">显式连接串，为空即按主机、端口等拼</param>
    private sealed record DemoSource(string Name, string Description, CodeGenDatabaseType Type, string Host, int Port, string Database, string User, string? ExtraParams, int Timeout, bool IsDefault, CodeGenStatus Status, int CreatedDaysAgo, DemoTest? Test, string? Remark, string? ConnectionString);

    /// <summary>
    /// 最近一次测试连接
    /// </summary>
    /// <param name="DaysAgo">多少天前测的</param>
    /// <param name="Succeeded">是否连上</param>
    /// <param name="Reason">连不上的原因，连上为空</param>
    private sealed record DemoTest(int DaysAgo, bool Succeeded, string? Reason);

    /// <summary>
    /// 一张演示表
    /// </summary>
    /// <remarks>
    /// 数据源为空即主库，结构从主库读；外部库的表带上结构
    /// </remarks>
    /// <param name="Name">表名</param>
    /// <param name="Source">数据源名称，为空即主库</param>
    /// <param name="CreatedDaysAgo">多少天前导入的</param>
    /// <param name="Author">导入的人（显示名）</param>
    /// <param name="Configure">推断之后的人工改动</param>
    /// <param name="Comment">表注释，主库的表从库里读</param>
    /// <param name="Columns">列的结构，主库的表从库里读</param>
    private sealed record DemoTable(string Name, string? Source, int CreatedDaysAgo, string Author, Action<Shape> Configure, string? Comment = null, ColumnInfo[]? Columns = null);

    /// <summary>
    /// 推断之后人工改配置的写法
    /// </summary>
    /// <param name="table">表配置</param>
    /// <param name="columns">列配置</param>
    /// <param name="tableIds">表名到表配置 ID</param>
    private sealed class Shape(SysCodeGenTable table, IReadOnlyList<SysCodeGenTableColumn> columns, IReadOnlyDictionary<string, Guid> tableIds)
    {
        /// <summary>
        /// 改业务名与功能名
        /// </summary>
        /// <param name="business">名称</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Rename(string business)
        {
            table.BusinessName = business;
            table.FunctionName = business;
            return this;
        }

        /// <summary>
        /// 改类名与所属的包
        /// </summary>
        /// <param name="className">类名</param>
        /// <param name="module">包短名，命名空间由它得出</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Package(string className, string module)
        {
            table.ClassName = className;
            table.ModuleName = module;
            table.Namespace = "XiHan.BasicApp." + module;
            return this;
        }

        /// <summary>
        /// 改勾选的操作
        /// </summary>
        /// <param name="actions">逗号分隔的操作</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Actions(string actions)
        {
            table.EnabledActions = actions;
            return this;
        }

        /// <summary>
        /// 改生成范围
        /// </summary>
        /// <param name="scope">生成范围</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Scope(CodeGenScope scope)
        {
            table.Scope = scope;
            return this;
        }

        /// <summary>
        /// 写备注
        /// </summary>
        /// <param name="remark">备注</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Remark(string remark)
        {
            table.Remark = remark;
            return this;
        }

        /// <summary>
        /// 停用并写明原因
        /// </summary>
        /// <param name="remark">备注</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Disable(string remark)
        {
            table.Status = CodeGenStatus.Disabled;
            table.Remark = remark;
            return this;
        }

        /// <summary>
        /// 改成明细表并指向主表
        /// </summary>
        /// <remarks>
        /// 主从模式写在明细表上；主表没写成或被删了就不改
        /// </remarks>
        /// <param name="masterTable">主表的表名</param>
        /// <param name="foreignKey">本表里指向主表的外键列</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Detail(string masterTable, string foreignKey)
        {
            if (!tableIds.TryGetValue(masterTable, out var master))
            {
                return this;
            }

            // 生成模式只有一种：改成主从，推断出的树表两列一并清掉
            table.TemplateType = CodeGenTemplateType.MasterDetail;
            table.TreeParentColumn = null;
            table.TreeNameColumn = null;
            table.MasterTableId = master;
            table.MasterForeignKey = foreignKey;
            return this;
        }

        /// <summary>
        /// 列绑上系统字典
        /// </summary>
        /// <remarks>
        /// 同时改成可查询、按相等查
        /// </remarks>
        /// <param name="column">列名</param>
        /// <param name="dictCode">字典码</param>
        /// <param name="html">表单控件</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Dict(string column, string dictCode, CodeGenHtmlType html)
        {
            var target = Column(column);
            target.DictSelectorType = CodeGenDictSelectorType.DictSelector;
            target.DictCode = dictCode;
            target.HtmlType = html;
            target.QueryType = CodeGenQueryType.Equal;
            target.IsQuery = true;
            return this;
        }

        /// <summary>
        /// 列绑上常量选项
        /// </summary>
        /// <remarks>
        /// 同时改成可查询、按相等查
        /// </remarks>
        /// <param name="column">列名</param>
        /// <param name="values">选项 JSON</param>
        /// <param name="html">表单控件</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Const(string column, string values, CodeGenHtmlType html)
        {
            var target = Column(column);
            target.DictSelectorType = CodeGenDictSelectorType.ConstSelector;
            target.ConstValues = values;
            target.HtmlType = html;
            target.QueryType = CodeGenQueryType.Equal;
            target.IsQuery = true;
            return this;
        }

        /// <summary>
        /// 列关联到另一张表
        /// </summary>
        /// <param name="column">列名</param>
        /// <param name="relatedTable">关联的表名</param>
        /// <param name="label">下拉里显示的列</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Relation(string column, string relatedTable, string label) => Relate(column, relatedTable, CodeGenDictSelectorType.TableSelector, CodeGenHtmlType.Select, label);

        /// <summary>
        /// 列关联到一张树表
        /// </summary>
        /// <param name="column">列名</param>
        /// <param name="relatedTable">关联的树表表名，显示它的名称列</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Tree(string column, string relatedTable) => Relate(column, relatedTable, CodeGenDictSelectorType.TreeSelector, CodeGenHtmlType.TreeSelect, null);

        /// <summary>
        /// 列标为唯一
        /// </summary>
        /// <param name="column">列名</param>
        /// <returns>自身，接着往下改</returns>
        public Shape Unique(string column)
        {
            Column(column).IsUnique = true;
            return this;
        }

        /// <summary>
        /// 列绑上关联来源
        /// </summary>
        /// <remarks>
        /// 关联的表没写成或被删了就不绑；绑上的同时改成可查询、按相等查
        /// </remarks>
        /// <param name="column">列名</param>
        /// <param name="relatedTable">关联的表名</param>
        /// <param name="selector">选项来源，关联表或关联树</param>
        /// <param name="html">表单控件</param>
        /// <param name="label">显示的列，关联树为空，取目标树表的名称列</param>
        /// <returns>自身，接着往下改</returns>
        private Shape Relate(string column, string relatedTable, CodeGenDictSelectorType selector, CodeGenHtmlType html, string? label)
        {
            if (!tableIds.TryGetValue(relatedTable, out var related))
            {
                return this;
            }

            var target = Column(column);
            target.DictSelectorType = selector;
            target.RelationTableId = related;
            target.RelationLabelColumn = label;
            target.HtmlType = html;
            target.QueryType = CodeGenQueryType.Equal;
            target.IsQuery = true;
            return this;
        }

        /// <summary>
        /// 按列名取列配置
        /// </summary>
        /// <param name="name">列名，不分大小写，必须在这张表里</param>
        /// <returns>列配置</returns>
        private SysCodeGenTableColumn Column(string name) => columns.First(c => string.Equals(c.ColumnName, name, StringComparison.OrdinalIgnoreCase));
    }
}
