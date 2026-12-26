来源：https://basicapp.docs.xihanfun.com/basics/entity

# 实体与建表

一个实体类对应一张表。表名、列名、长度都写在类上，开发时启动后端就会自动建表、补列，不用写建表脚本。

## 写一个实体

放在包的 `Domain/Entities/` 下：

```csharp [Domain/Entities/Widget.cs]
[SugarTable(TableName = "mypackage_widget", TableDescription = "小部件")]
[EntityIndex(nameof(TenantId), nameof(Code), IsUnique = true, Name = "ux_mypackage_widget_tenant_id_code")]
public sealed class Widget : TenantScopedAuditedEntity
{
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false, ColumnDescription = "编码")]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "name", Length = 512, IsNullable = false, ColumnDescription = "名称")]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public WidgetStatus Status { get; set; } = WidgetStatus.Active;

    [LongText]
    [SugarColumn(ColumnName = "remark", IsNullable = true, ColumnDescription = "备注")]
    public string? Remark { get; set; }
}

// 只有这个实体用的枚举写在同一个文件里
public enum WidgetStatus
{
    Active = 0,
    Disabled = 1,
}
```

主键、创建人、修改人、软删除这些列来自基类，不用自己写。启动后端，库里就有这张表。示例省略了 `using` 和 XML 文档注释，实际要写。

可照抄的真实例子是 `XiHan.BasicApp.Settings/Domain/Entities/SysDict.cs`。

写错会被架构测试 `EntityMappingTests` 拦下来：

- 表名、列名用小写下划线，每个属性都写 `[SugarColumn]`，说明不能空。
- `IsNullable` 和 C# 类型一致：`string?` 写 `true`，`string` 写 `false`。
- 字符串写 `Length`，内容不限长的标 `[LongText]`，两个只用一个；长度校验写在请求上，不写在实体上。
- 金额用 `decimal`，`Length` 和 `DecimalDigits` 一起写。

## 选哪个基类

先定数据归谁，再定要不要改：

| 数据 | 基类 |
| --- | --- |
| 业务数据，每个租户各有一份 | `TenantScopedAuditedEntity` |
| 同上，但只增不改，如流水、日志 | `TenantScopedRecord` |
| 平台自己的数据，如租户、套餐 | `AppAuditedEntity` |
| 平台和租户都能建，如字典、参数 | `AppAuditedEntity`，再实现 `IOwnedByTenant` |

业务数据基本都是第一种。它带 `tenant_id` 列，读写自动限定在当前租户，忘写条件也不会串数据；租户用独立数据库时，表也跟着建过去。

::: warning 平台账号看不到租户数据
`superadmin` 在平台一侧，不属于任何租户。用它查租户数据，结果总是空；新建则报 `PERSISTENCE_VALIDATION_001`。先在「租户管理 › 租户列表」开通一个租户，再用租户里的账号试，见[多租户](/advanced/multi-tenancy)。
:::

第四种的 `OwnerTenantId` 由你自己填和过滤：新增时写 `SideRows.SideOf(context)`，按 ID 取出后先核对归属再改。漏了核对，租户就能改到别人的数据，照 `UpdateDict.cs` 的写法做。

各基类带哪些列：

| 列 | `…Entity` | `…Record` | `…AuditedEntity` |
| --- | --- | --- | --- |
| `id`、`concurrency_stamp` | 有 | 有 | 有 |
| `created_at`、`created_by` | | 有 | 有 |
| `modified_at`、`modified_by` | | | 有 |
| `is_deleted`、`deleted_at`、`deleted_by` | | | 有 |

要在实体里发领域事件，用 `…AggregateRoot`，列和 `…AuditedEntity` 相同，见[事件](/advanced/events)。

## 哪些值不用自己填

- **主键**：注入 `IIdGenerator<Guid>`，新增时 `Id = ids.NewId()`。它按时间递增，但同一毫秒里生成的几个先后不定，一次写多行又要保持顺序的，自己加一列行号。
- **创建与修改的时间、操作人、租户**：保存时自动填，更新时也改不了创建信息和租户。
- **删除**：`RemoveAsync` 只打删除标记，之后普通查询查不到它。
- **变更记录**：`…AuditedEntity` 的每次写入都记进数据变更日志。写得很频繁或含敏感内容的表，类上加 `[DiffLogIgnored]`。

## 唯一与索引

有软删除的实体，唯一约束用 `[EntityIndex(…, IsUnique = true)]`。它只管没删除的行，所以删掉编码为 `A01` 的记录后，还能再建一条 `A01`。

::: warning 不要给软删除的表写普通唯一索引
用 `[SugarIndex]` 建的唯一索引把已删除的行也算进去，用户删了再建同名的会一直报重复。
:::

普通索引用 `[SugarIndex]`，名字以 `ix_` 开头、唯一的以 `ux_` 开头，后面接表名和列名，总长不超过 63：

```csharp
[SugarIndex("ix_mypackage_widget_tenant_id_status", nameof(TenantId), OrderByType.Asc, nameof(Status), OrderByType.Asc)]
```

保存时撞上唯一约束会得到 `PERSISTENCE_CONFLICT_003`。想给用户一句明白话，先查一次再保存，返回自己的错误，见[错误处理](/basics/error)。

## 主单和明细

明细单独一张表，用一列存主单的主键，再加一列行号：

```csharp [Domain/Entities/WidgetPart.cs]
[SugarTable(TableName = "mypackage_widget_part", TableDescription = "小部件的零件")]
[EntityIndex(nameof(TenantId), nameof(WidgetId), nameof(LineNo), IsUnique = true, Name = "ux_mypackage_widget_part_tenant_id_widget_id_line_no")]
public sealed class WidgetPart : TenantScopedAuditedEntity
{
    [SugarColumn(ColumnName = "widget_id", IsNullable = false, ColumnDescription = "所属小部件")]
    public Guid WidgetId { get; set; }

    [SugarColumn(ColumnName = "line_no", IsNullable = false, ColumnDescription = "行号")]
    public int LineNo { get; set; }

    [SugarColumn(ColumnName = "name", Length = 512, IsNullable = false, ColumnDescription = "名称")]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "quantity", IsNullable = false, ColumnDescription = "数量")]
    public int Quantity { get; set; }
}
```

两张表之间不建外键，也不用导航属性。一起保存见[事务与并发](/basics/transaction)，查主单时带出明细见[仓储与查询](/basics/query)。

## 改了实体之后

| 改动 | 开发环境 | 正式环境 |
| --- | --- | --- |
| 加表、加列 | 重启后端就有 | 升级启动时自动补上 |
| 改名、改类型、删列、搬数据 | 写升级脚本；数据不要紧就删库重启 | 随版本执行同一份脚本，见[表结构升级](/engineering/schema) |

表里已经有数据时，新加的字符串列和日期列要声明成可空，不然旧行没有值，加列会失败。

开发环境自动建表靠 `XiHan:Persistence:SqlSugar:InitTables`，`appsettings.Development.json` 里已经打开。

## 表或列没有出来

| 现象 | 多半是 |
| --- | --- |
| 库里没有这张表 | 包没装进宿主，或 `Feature` 里没有 `AddGeneratedRepositories()` |
| 启动报 `Unable to resolve service`，后面是 `IRepository<…>` | 同上 |
| 加了列，库里没有 | 没重启后端，或启动时用的不是 `Development` 环境 |
| 保存报 `PERSISTENCE_VALIDATION_001` | 用平台账号写了租户数据 |

## 相关

- 给现有功能加一列的完整过程：[给现有功能加一个字段](/tutorial/add-field)
