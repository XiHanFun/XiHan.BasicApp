来源：https://basicapp.docs.xihanfun.com/mastery/database

# 数据库

PostgreSQL、MySQL 和 SQL Server 都能用在正式环境。同一套代码、同一套集成测试，在这三种库上各跑一遍才算通过，所以换库只改连接配置，不用改业务代码。

没有特别的理由就用 PostgreSQL：它是缺省的，开发环境也用它。

## 换成 MySQL 或 SQL Server 要改什么

只改 `XiHan:Bindings:db` 里的两个值：`provider` 是库的类型，`value` 是连接串。本机开发改 `backend/src/XiHan.BasicApp.Host/appsettings.Development.json`：

```json [appsettings.Development.json]
"db": {
  "type": "connection:relational",
  "value": "Server=127.0.0.1;Port=3306;Database=xihan_basicapp;User ID=root;Password=<密码>;CharSet=utf8mb4",
  "provider": "mysql"
}
```

保存后重启后端。开发环境会自己建库、建表、写入内置账号，能用内置账号登录就换好了。

正式环境用环境变量写，三种库分别是：

::: code-group

```ini [PostgreSQL]
XiHan__Bindings__db__type=connection:relational
XiHan__Bindings__db__provider=postgresql
XiHan__Bindings__db__value=Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=xihan;Password=<密码>;Maximum Pool Size=200
```

```ini [MySQL]
XiHan__Bindings__db__type=connection:relational
XiHan__Bindings__db__provider=mysql
XiHan__Bindings__db__value=Server=127.0.0.1;Port=3306;Database=xihan_basicapp;User ID=xihan;Password=<密码>;CharSet=utf8mb4;Maximum Pool Size=200
```

```ini [SQL Server]
XiHan__Bindings__db__type=connection:relational
XiHan__Bindings__db__provider=sqlserver
XiHan__Bindings__db__value=Server=127.0.0.1,1433;Database=xihan_basicapp;User ID=xihan;Password=<密码>;TrustServerCertificate=True;Max Pool Size=200
```

:::

正式环境要先建一个账号和一个空库再启动，用数据库的管理员执行：

::: code-group

```sql [PostgreSQL]
CREATE USER xihan PASSWORD '<密码>';
CREATE DATABASE xihan_basicapp OWNER xihan;
```

```sql [MySQL]
CREATE DATABASE xihan_basicapp CHARACTER SET utf8mb4;
CREATE USER 'xihan'@'%' IDENTIFIED BY '<密码>';
GRANT ALL PRIVILEGES ON xihan_basicapp.* TO 'xihan'@'%';
```

```sql [SQL Server]
CREATE DATABASE xihan_basicapp;
ALTER DATABASE xihan_basicapp SET READ_COMMITTED_SNAPSHOT ON;
CREATE LOGIN xihan WITH PASSWORD = '<密码>';
GO
USE xihan_basicapp;
CREATE USER xihan FOR LOGIN xihan;
ALTER ROLE db_owner ADD MEMBER xihan;
```

:::

启动后表会自动建好，内置账号和菜单照[首次初始化](/engineering/deploy#首次初始化)写入。想让它自己建库，打开 `BasicApp:Schema:CreateDatabase`，连接用的账号要有建库权限。

换库是从空库重新开始，**已有的数据不会跟着过去**，要搬得自己用迁移工具。所以上线前就定好用哪一种。

## 换完启动不了

| 日志里写着 | 原因 |
| --- | --- |
| `Database provider '…' is not supported` | `provider` 写错了，只认 `postgresql`、`mysql`、`sqlserver`、`oracle`、`sqlite` |
| `Schema upgrade failed:` 后面是数据库自己的报错 | 照后面那句查：地址和端口、账号密码、库建了没有、账号有没有建表权限 |
| 同上，后面是 `Keyword not supported: …` | 连接串和 `provider` 不是同一种库，多半是只改了连接串。不写 `provider` 时一律按 PostgreSQL 去连 |

## 各种库要注意什么

- **账号一直要有建表权限。** 不只是升级时：审计日志按月分表，每个月第一次写入都会建新表。
- **PostgreSQL**：14 以上。服务器设的是什么时区都不影响，时间一律按 UTC 存。
- **MySQL**：8.0.13 以上，更早的版本建不出软删除表的唯一索引。字符集要用 `utf8mb4`，否则存不进表情。自动建库用的就是它，手工建库要自己选好。
- **SQL Server**：要打开快照读，否则读会等写，可能一直等到超时。空库会自动打开；库里已经有表又没打开时，启动失败并在日志里给出要执行的语句：

  ```sql
  ALTER DATABASE [xihan_basicapp] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE
  ```

- **SQLite**：只适合跑测试，不要用在正式环境。
- **Oracle**：`provider` 写 `oracle` 也能连，但它不在自动测试的范围里，要用得自己先完整测一遍。

## 数据多了变慢，先调哪里

按这个顺序，前面的见效快、代价小：

1. **找出慢的那条 SQL。** 超过 1 秒的缺省就写进运行日志，搜 `Slow SQL took`。想抓得更细，把 `BasicApp:Database:SlowSqlThresholdMilliseconds` 调小。
2. **给它加索引。** 租户条件是每次查询都带的，所以租户表的索引把 `TenantId` 放第一列，后面跟筛选的列，最后是排序的列。写法见[实体与建表](/basics/entity#唯一与索引)。
3. **看是不是在循环里查库。** 列表要显示关联的名称时，先收集这一页的 ID，用 `FindManyAsync` 一次取回。写很多行用 `AddRangeAsync`，不要逐条 `AddAsync`。
4. **少读一点。** 正文、JSON 这类长文本，列表里用 `Select` 只取要显示的列，照抄 `InboundWebhookQueries`。
5. **别在大表上模糊搜索。** `Contains` 用不上普通索引。要求先选时间范围，或者改成精确匹配。
6. **缓存读得多、改得少的。** 见[缓存](/advanced/caching)。
7. **还不够，再加从库**，见下一节。

一直在涨的多半是各类日志，它们已经按月分表，到期自动清理。库占的空间太大，就把[日志的保留天数](/advanced/auditing#日志太多怎么办)调短。

## 读的压力大，加从库

在平台库旁边加几个只读的从库，写进配置：

```json [appsettings.Production.json]
{
  "BasicApp": {
    "Database": {
      "Replicas": [
        { "ConnectionString": "Host=10.0.0.12;Database=xihan_basicapp;Username=xihan;Password=<密码>", "HitRate": 10 },
        { "ConnectionString": "Host=10.0.0.13;Database=xihan_basicapp;Username=xihan;Password=<密码>", "HitRate": 20 }
      ]
    }
  }
}
```

主库到从库的复制由数据库自己做，后端只负责分流：

- `list`、`get` 和标了 `ReadOnly` 的操作读从库，按 `HitRate` 的比例分，上面第二个从库分到的是第一个的两倍。
- 会写数据的操作，里面的读也走主库，所以刚写进去的读得到。
- 判断权限用的数据始终读主库，收回的权限不会因为复制慢而晚生效。
- 某个从库连不上时自动摘掉，剩下的继续分；全都不行就读主库。

::: warning 保存后列表可能还是旧的
用户点保存后页面会马上刷新列表，这次读的是从库。复制慢一点，他就看不到刚才的修改。让复制延迟稳定在几十毫秒以内，或者给延迟敏感的查询改用 `StoreScope.ReadPrimaryAsync`。
:::

租户独立库不配从库，它们的读写都在自己的库上。

## 租户独立库

<ArchDatabaseTopologyDiagram />

一个实体落在哪个库，由它的基类决定：用 `TenantScoped*` 基类的是租户数据，跟着租户走；其余的（账号、角色、菜单、字典等）始终在平台库。开通步骤和怎么选见[多租户](/advanced/multi-tenancy)。多出这些库之后要考虑的是：

- **两边的表不能联表**，也不在同一个事务里。先查业务数据，再按 ID 去平台库批量取名称。
- **跨租户统计要逐个租户去查**，一条 SQL 查不全。
- **连接数按库算。** 每个独立库各有一个连接池，租户多时在连接串里把 `Maximum Pool Size` 设小。
- **备份要逐个做**，见[备份与恢复](/engineering/backup)。

某个独立库连不上，只影响这个租户，其他租户照常使用。

## 自己写 SQL 时

仓储和 SqlSugar 的查询会按库生成各自的写法。手写 SQL 就得自己照顾三种库的差别，而且不带租户条件，尽量不写。非写不可时：

- 用 `client.CurrentConnectionConfig.DbType` 区分库，各写一份。
- 参数一律用 `SugarParameter` 传，不拼字符串。
- 事务锁 `TransactionLocks` 只在 PostgreSQL 上起作用，别的库靠唯一索引防重复。

改列名、改类型、搬数据的脚本也是每种库各一份，放在哪、怎么写见[表结构升级](/engineering/schema)。
