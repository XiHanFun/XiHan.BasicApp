来源：https://basicapp.docs.xihanfun.com/backend/upgrade

# 表结构升级

本页讲库的表结构怎样建出来、怎样随程序一起升级：哪些改动要写升级脚本、脚本怎么写，升级在多个节点下怎样安全执行，失败了怎么恢复，以及版本与升级记录在哪里看。适用于部署人员和修改实体的后端开发者。

表结构由 ORM 按实体建出、补齐，各种库走同一条路径；升级脚本只做 ORM 做不了的事。执行这一切的是 Runtime 包的表结构升级器（`SchemaUpgrader`），它可以在启动时自动运行，也可以用 `schema upgrade` 命令单独运行。

## 概念

### 表结构跟着程序走

每个版本的程序都知道自己要什么样的表：实体上的 `[SugarTable]`、`[SugarColumn]` 和索引声明写明了表、列和索引应当是什么样子。库的结构与程序对得上，程序才能正常读写，所以升级库是部署新版本的一部分，不是另外一件事。这类做法统称[模式迁移](https://en.wikipedia.org/wiki/Schema_migration)。

迁移通常有两种写法。一种是每次改动手写一份迁移，按顺序逐份执行；另一种是声明期望的结构，由工具比对现状后补齐。BasicApp 两种都用，各管一类改动：

- **只增不改的变化**，比如加表、加列、加索引，由 ORM 按实体比对后补齐，不用写任何东西；
- **ORM 推断不出意图的变化**，比如改名、改类型、删除和搬数据，写成升级脚本，按版本顺序执行。

每个库都有自己的**版本台账**，记着它当前处在哪个结构版本、执行过哪些步骤。程序带的脚本目录里，最高的那个版本就是程序要的结构版本。升级器把两者一比，只做中间差的那部分。

### 为什么脚本要能重复执行

每个脚本都在一个事务里执行，但事务挡不住所有半途而废的情况：

- MySQL 与 Oracle 的 DDL 会[隐式提交](https://dev.mysql.com/doc/refman/8.4/en/implicit-commit.html)。脚本前面的 `ALTER TABLE` 已经生效，后面失败时回滚不了。
- 台账按**版本**推进。同一个版本目录里的脚本全部成功，台账才推进到这个版本。`0002` 失败时，下一次升级会从 `0001` 重新执行，见下文的[演练](#一次完整的演练)。
- 修好后重跑、多个节点先后执行、平台库与各租户独立库分别执行，同一个脚本都可能遇上已经改过一部分的库。

所以脚本要写成[幂等](https://zh.wikipedia.org/wiki/%E5%86%AA%E7%AD%89)的：每一步先判断表、列、索引在不在，数据有没有改过，执行一次和执行多次结果相同。

### 为什么要升级锁与维护模式

多个节点共用一个库时，新版本的节点滚动上线，可能有好几个同时想升级同一个库，也可能有旧节点还在按旧结构读写。升级器用两样东西把这件事变成串行的：

- **升级锁**。它写在台账行上，带开始时间，是一种[租约](https://en.wikipedia.org/wiki/Lease_(computer_science))：谁先把台账行改成「升级中」谁就持锁，别的节点等它升完再看还有没有要做的。锁过期即作废，持锁节点中途退出，库也不会被永远锁住。
- **维护模式**。已经在运行的节点定时读台账，看到有节点持着没过期的锁，就暂停业务请求，等升级完再放行，免得在正在修改的表上读写。

## 机制

| 库 | 建表方式 |
| --- | --- |
| 开发库 | Development 打开 `XiHan:Persistence:SqlSugar:InitTables`：每次启动按实体建缺的表、加缺的列，另补软删除实体的部分唯一索引，改了实体重启即生效 |
| 正式库 | 表结构升级器在开始监听之前执行。新库按实体建全部表；已有库先执行比台账新的升级脚本，再按实体补缺的表与列。`InitTables` 保持关闭 |

<ToolUpgradeFlowDiagram />

| 项 | 说明 |
| --- | --- |
| 按实体建表（`orm-sync`） | 新库建出全部已登记实体的表，包括框架 Provider 的 `tenant_record`、`permission_grant_record`、`audit_record`、`message_translation`、`outbox_message`，以及调度与工作流的表；再补软删除实体的部分唯一索引。已有库只建缺的表、加缺的列，已有的列不改也不删。只在三种情况下做：新库、这次执行了脚本、台账记的应用版本与当前程序不同。同一版本的节点重启时不再逐表核对 |
| 升级脚本 | `backend/src/XiHan.BasicApp.Host/Schema/<版本>/<库类型>/*.sql`，构建时复制到程序目录的 `Schema/` 下。每个子目录是一个版本（`主.次.修订`），其下按库类型分目录：`postgresql`、`mysql`、`sqlserver`、`oracle`，测试用 `sqlite`。租户独立库的脚本在库类型目录下的 `tenant/` 里 |
| 结构版本 | 程序要的结构版本是脚本目录里最高的版本与 `6.0.0` 中较大的那个。新库建好即登记为这个版本；已有库每执行完一个版本的脚本，就推进到那个版本 |
| 台账 | 每个库自己的两张表：`sys_version` 一行，记结构版本、应用版本、是否升级中、持锁节点与开始时间、最近一次成功与失败；`sys_migration_history` 每一步一行，记批次、版本、脚本名或 `orm-sync`、执行的 SQL、节点、成败、耗时与错误 |
| 执行器 | Runtime 的 `SchemaUpgrader`；租户独立库由 `TenantSchemas` 升级，台账在各自的库里 |

### 执行顺序

1. **发现脚本**。读脚本目录，先核对目录结构：子目录名不是 `主.次.修订`、库类型目录名写错、`.sql` 直接放在版本目录下，都报 `RUNTIME_VALIDATION_003`，什么都不做。目录不存在等于没有脚本。脚本按文件名的序数顺序执行，文件名前面用 `0001-` 这样定长的编号。
2. **准备库**。打开了 `BasicApp:Schema:CreateDatabase` 时（开发环境打开，缺省关），平台库不存在就先建库；Oracle 的库是 DBA 事先建好的用户，不建。库是 SQL Server 时，核对 `READ_COMMITTED_SNAPSHOT`：还没有表的新库由升级器打开，已有表的库没打开即失败，错误里带着要执行的 `ALTER DATABASE` 语句，原因见[数据库配置](./database)。然后按实体建好台账两张表；多个节点同时建表撞上时，隔 5 秒再试，最多三次。
3. **抢升级锁**。对台账行做一次条件更新：没有节点持锁，或持锁已超过 `BasicApp:Schema:LockExpiryMinutes`（缺省 30 分钟），就把锁记在本节点名下。锁在别的节点手里时，每 5 秒再抢一次，最多等 `LockWaitMinutes`（缺省 10 分钟），等不到即 `RUNTIME_UNAVAILABLE_002`。锁的时间取各节点自己的时钟，只要节点间的偏差远小于失效时间即可。
4. **按台账升级平台库**：
   - 台账没有结构版本，说明是新库：按实体建全部表（记一步 `orm-sync`），登记为当前结构版本，不执行任何脚本；
   - 台账的结构版本比程序要的还新：`RUNTIME_VALIDATION_004`，旧版本的程序不能连新库；
   - 其余情况：按版本从低到高，执行比台账新的、本库类型的脚本。每个脚本一个事务，成功与失败都记一步，失败即停；一个版本的脚本全部成功才把台账推进到这个版本。然后在需要时按实体补缺的表与列。

   成功后在台账登记结构版本、应用版本与升级时间，清空失败记录。
5. **升级租户独立库**。平台库升完后，在同一把锁里逐个升级已就绪的租户独立库，详见[租户独立库](#租户独立库)。
6. **收尾**。释放升级锁，输出报告。

一次升级在各库记下的步骤共用一个批次号（`runId`），无论这次升级来自一次启动、一次 `schema upgrade` 还是一次重试。脚本记原文；按实体补表补列，记实际发出的建表、加列和建索引语句。失败时，原因与时间写进这个库的台账（`last_error`、`last_failed_at`），下一次成功即清空。

平台库失败，整次升级就算失败。只有租户独立库失败时，升级照样算成功，失败的库进报告的 `failures`。

### 执行时机

| 方式 | 说明 |
| --- | --- |
| 启动时 | `BasicApp:Schema:AutoUpgrade`（缺省 `true`）。在开始监听之前执行，升完前这个节点不接请求。平台库失败即以日志 `Startup aborted: schema upgrade failed` 中断启动；只有租户独立库失败时照常启动 |
| 命令 | `XiHan.BasicApp.Host schema upgrade`。不启动应用：各能力包一启动就要读写自己的表，新库上的升级要排在它们前面。执行完向 stdout 输出 JSON 报告（`from`、`to`、`applied`、`runId`、`failures`）。平台库失败即非零退出；只有租户独立库失败时照样输出报告，再以失败退出。关掉 `AutoUpgrade` 时，由运维先跑它再启动 |
| 预览 | `XiHan.BasicApp.Host schema plan`。不启动应用、不抢锁、只读，以 JSON 输出每个库要执行的脚本（带原文）、要建的表、要加的列和要建的索引，以及这次会不会按实体补表补列（`syncDue`）；有读不到的租户库即非零退出 |
| 维护页 | 版本管理页的「重试升级」只升级一个租户独立库，见[版本与升级记录](#版本与升级记录) |

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- schema plan
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- schema upgrade
```

两条命令的参数、输出和退出码见[命令行](./cli#schema-upgrade)。新库按「`schema upgrade`（或带 `AutoUpgrade` 启动一次）→ `seed`」初始化，见[初始化](../deployment/initialization)。脚本由升级器按台账执行，不要手工对库跑。

发一个带脚本的新版本，建议按这个顺序：

1. 备份库，见[备份与恢复](../deployment/backup)。升级只往前走，没有回退脚本；要回到旧程序，库也要一起从备份恢复。
2. 用新版本的程序对旧库跑一遍 `schema plan`，看要执行哪些脚本，要建哪些表、列和索引。
3. 二选一：
   - 保持 `AutoUpgrade` 开启，滚动上线新节点。第一个新节点在启动时升级，其余节点在这段时间里处于维护模式；
   - 关掉 `AutoUpgrade`，在维护窗口里先跑 `schema upgrade`，确认报告后再启动新节点。
4. 到版本管理页确认每个库都是「最新」。

部署侧的完整升级步骤（换镜像、滚动重启）见[版本升级](../deployment/upgrade)。

### 租户独立库

`tenants.initialize-database` 在租户的分片上建库，只按实体建租户库实体的表，在该库自己的台账登记当前结构版本，然后在租户目录里给这个租户标上 `BasicApp.DatabaseReady=true`。标上之前这个租户的调用一律 503（`RUNTIME_UNAVAILABLE_008`），后台也不往这个库里写日志。之后它随平台一起升级，见[多租户 SaaS](./multi-tenancy#开通三步)。

| 项 | 说明 |
| --- | --- |
| 升级范围 | 租户目录里标了已就绪的独立库，停用的租户也升 |
| 脚本 | 各库类型目录下的 `tenant/`。独立库的库类型可以与平台库不同，脚本按它自己的类型取 |
| 锁 | 平台库的锁之外，每个独立库升级期间还锁它自己的台账行，启动升级与维护页的重试不会同时升同一个库 |
| 失败 | 记下原因，接着升下一个。这个租户在升级成功之前不可用：它的操作调用一律 503（`RUNTIME_UNAVAILABLE_007`），健康项 `basicapp.schema` 降级，数据里带不可用的库数（`unavailableTenants`）与租户 ID（`tenants`）。别的租户与平台照常 |
| 命令的退出 | `schema upgrade` 照样把报告写到 stdout，再向 stderr 写一行 `RUNTIME_UNAVAILABLE_005`（「N tenant database(s) failed: …」），以退出码 6 结束 |
| 核对与放行 | 节点进入服务状态后，把已就绪的独立库逐个核对一遍：读不到、没有台账、上次升级失败、结构版本不是程序要的版本，都标为不可用。关掉 `AutoUpgrade`、由运维先跑命令时，节点也知道哪些库落后。读不到租户目录就每分钟再试，直到核对过一遍。之后每 60 秒复查不可用的库，别的节点重试成功后，本节点随之放行 |
| 恢复 | 修好原因，在版本管理页对这个库点「重试升级」。重试只锁这个库，平台与别的节点不进维护模式；有别的节点正在升级它时直接返回 `RUNTIME_UNAVAILABLE_002`，不等 |

### 多节点与维护模式

| 项 | 说明 |
| --- | --- |
| 节点名 | `机器名:进程号`，写在台账的 `upgrade_node` 与每一步记录的 `node_name` 里 |
| 抢锁 | 台账行上一次条件更新：没人持锁，或锁开始的时间早于「现在减 `LockExpiryMinutes`」，即记在本节点名下 |
| 等锁 | 每 5 秒再抢，日志每次一行 `Another node is upgrading the database schema; waiting.`；等满 `LockWaitMinutes` 即 `RUNTIME_UNAVAILABLE_002`，启动随之中断 |
| 过期接手 | 持锁节点崩溃后，锁满 `LockExpiryMinutes` 即失效，下一个节点直接接手；不想等时，用版本管理页的「释放升级锁」 |
| 维护模式 | 在跑的节点每 10 秒读一次台账，看到有节点持着没过期的锁，就进入维护模式，读到锁已释放即退出 |
| 维护模式的响应 | 宿主里排在转发头、安全响应头与跨域之后的中间件挡住其余一切请求，包括普通端点与 Hub，只放行 `/health` 开头与 `/.well-known/` 开头的路径。返回 503、`application/problem+json`、错误码 `RUNTIME_UNAVAILABLE_003`，带 `Retry-After: 30`（轮询间隔的 3 倍）。这条 503 不经调用管道，正文不随区域翻译 |
| 前端 | 请求层遇到 `RUNTIME_UNAVAILABLE_003` 即调用 `onMaintenance` 钩子，管理端弹出「稍后重试」的提示，短时间内不重复弹 |

用一个已在运行的节点实测：在台账上把锁记在另一个节点名下，9 秒后业务请求变成这样，健康检查照常 200：

```text
HTTP/1.1 503 Service Unavailable
Content-Type: application/problem+json
Retry-After: 30

{"type":"about:blank","title":"Service Unavailable","status":503,"code":"RUNTIME_UNAVAILABLE_003","detail":"The database is being upgraded; please retry shortly."}
```

锁释放后，节点在下一次读台账时退出维护模式，最迟一个轮询间隔（10 秒）恢复 200，这次实测 5 秒。锁开始时间改成 31 分钟前（已过期）时，节点不进维护模式，`schema upgrade` 直接接手，不等。

锁还在时，另起一个 `schema upgrade`，把等待时间设成 1 分钟：

```bash
BasicApp__Schema__LockWaitMinutes=1 XiHan.BasicApp.Host schema upgrade
# 63 秒后退出码 6，期间 12 行 waiting 日志
# {"code":"RUNTIME_UNAVAILABLE_002","detail":"Another node is still upgrading the database schema after 1 minutes."}
```

::: warning 释放锁之前确认节点真的不在了
「释放升级锁」只在锁仍由你指定的那个节点持有时才释放，避免抢走别的节点刚拿到的锁。但如果那个节点其实还在升级，释放后另一个节点会接着改同一个库。先按台账上的节点名确认它已经退出。
:::

## 一次完整的演练

下面的输出来自一个 PostgreSQL 临时库，用发布后的程序在命令行逐步执行。stdout 只有 JSON；日志在 stderr，这里只摘关键行。

**1. 新库升级。**没有台账即是新库，按实体建全部表，不执行脚本：

```bash
XiHan.BasicApp.Host schema upgrade
```

```json
{"from":null,"to":"6.0.1","applied":["6.0.1/orm-sync"],"runId":"01a23af5-0186-7a1a-9135-f8f971cb1d1b","failures":[]}
```

stderr 依次有 `Schema step 6.0.1/orm-sync applied.` 和 `Database schema upgraded from (new) to 6.0.1 (1 steps).`。

**2. 再跑一次**，什么都不做（`applied` 为空），退出码 0：

```json
{"from":"6.0.1","to":"6.0.1","applied":[],"runId":"01a23af5-c4a5-7813-9c18-d6c258c7bfba","failures":[]}
```

**3. 加一个版本的脚本，先预览。**用 `BasicApp:Schema:Directory` 指向一份带 `6.0.2/postgresql/0001-demo-widen.sql` 的目录，`schema plan` 列出要执行的脚本及其原文，`syncDue` 为 `true`：

```json
{"plans":[{"database":"platform","provider":"postgresql","from":"6.0.1","to":"6.0.2","syncDue":true,
  "scripts":[{"version":"6.0.2","script":"postgresql/0001-demo-widen.sql","sql":"-- …\nALTER TABLE sys_not_there …"}],
  "tables":[],"indexes":[]}],"failures":[]}
```

**4. 脚本失败。**这份脚本故意引用了不存在的表，`schema upgrade` 以退出码 6 结束：

```json
{"code":"RUNTIME_UNAVAILABLE_001","detail":"Schema script 6.0.2/postgresql/0001-demo-widen.sql failed: 42P01: relation "sys_not_there" does not exist"}
```

台账停在 `6.0.1`，`last_error` 记着同一句话，锁已释放；升级记录多了一条失败的步骤，带错误与耗时。

**5. 同一版本的前一个脚本会重跑。**另一个版本目录放两个脚本，`0001` 能成功、`0002` 失败，连跑两次：两次都是 `0001` 成功、`0002` 失败，升级记录里 `0001` 出现两次。这就是脚本必须能重复执行的原因：

```text
 version |          script_name           | success
---------+--------------------------------+---------
 6.0.3   | postgresql/0001-add-note.sql   | t
 6.0.3   | postgresql/0002-broken.sql     | f
 6.0.3   | postgresql/0001-add-note.sql   | t
 6.0.3   | postgresql/0002-broken.sql     | f
```

**6. 修好再跑。**把第 4 步的脚本改成先判断再改的写法（见下文），执行脚本后按实体补表补列：

```json
{"from":"6.0.1","to":"6.0.2","applied":["6.0.2/postgresql/0001-demo-widen.sql","6.0.2/orm-sync"],"runId":"01a23b02-9b19-7fff-9c14-cb041b1dc261","failures":[]}
```

**7. 旧程序连新库。**换回只带 `6.0.1` 的脚本目录，`schema upgrade` 以退出码 2 拒绝：

```json
{"code":"RUNTIME_VALIDATION_004","detail":"The database schema version '6.0.2' is newer than this application (6.0.1)."}
```

这时 `schema plan` 不报错，只输出 `from` 比 `to` 高的预览；要判断能不能升，看 `schema upgrade` 或版本管理页的状态。

## 写升级脚本

加表、加列、加索引都不用写脚本，ORM 会补。只有 ORM 做不了的改动才要写：

- 改列名、改表名：ORM 会把新名字当成新列、新表；
- 改列的类型或长度，或把可空改成非空：ORM 不改已有的列；
- 删列、删表、删索引；
- 搬数据：新列要从旧列算出来、拆表合表、给已有行回填非空的字符串或日期时间列。

写法：

1. 每个版本一个新目录，脚本放进各库类型的目录：`Schema/<新版本>/postgresql/0001-xxx.sql`、`…/mysql/…`、`…/sqlserver/…`、`…/oracle/…`，每种可能已有旧库的库类型各写一份。新库按实体建表后直接登记为当前版本，一个脚本都不执行，所以不会有旧库的库类型不用写。某个库类型在一个版本目录里没有脚本，它的库照样推进到这个版本。影响租户库实体的，另在各库类型目录的 `tenant/` 里写一份。
2. 脚本在按实体补表补列之前执行：要往新列搬数据的，在脚本里先把列加上。
3. 写成可重复执行：先判断表、列、索引在不在，数据是不是已经改过，理由见[为什么脚本要能重复执行](#为什么脚本要能重复执行)。
4. Oracle 不能一次执行多条语句：语句之间用只有 `/` 的一行隔开，普通语句末尾不写分号，PL/SQL 块照常写。别的库整份脚本一次执行；SQL Server 的脚本不要写 `GO`。
5. 已经发出去的版本目录里的脚本，执行成功后不会再执行；要再改结构，放到新的版本目录里。

仓库里的 PostgreSQL 脚本就是这种写法：表不在时什么都不做，加列用 `IF NOT EXISTS`，回填只填还没填的行，删索引用 `IF EXISTS`：

```sql
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = 'sys_user_passkey') THEN
        ALTER TABLE sys_user_passkey ADD COLUMN IF NOT EXISTS credential_hash varchar(64);
        UPDATE sys_user_passkey SET credential_hash = encode(sha256(convert_to(credential_id, 'UTF8')), 'hex') WHERE credential_hash IS NULL;
        ALTER TABLE sys_user_passkey ALTER COLUMN credential_hash SET NOT NULL;
        DROP INDEX IF EXISTS ux_sys_user_passkey_credential_id;
    END IF;
END
$$;
```

演练第 6 步改好的脚本也是同一个思路，只在列还不够长时才改：

```sql
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.columns
               WHERE table_schema = current_schema() AND table_name = 'sys_dict' AND column_name = 'description'
                 AND character_maximum_length < 1024) THEN
        ALTER TABLE sys_dict ALTER COLUMN description TYPE varchar(1024);
    END IF;
END
$$;
```

别的库用各自的系统视图做同样的判断：MySQL 查 `information_schema.columns` 与 `information_schema.statistics`，SQL Server 查 `sys.columns`、`sys.indexes` 或 `COL_LENGTH`，Oracle 查 `user_tab_columns` 与 `user_indexes`。

::: tip 给已有行的表加列
InitTables 与升级器补列时，只能给已有行的表加可空列，或数值、枚举、布尔、`Guid` 这类能按 CLR 缺省值回填的非可空列。非可空的字符串与日期时间列，要么在实体里声明成可空，要么写脚本先加列并回填。
:::

::: tip 新的唯一索引建不出来
实体或框架的表多了唯一索引时，库里已有的重复数据会让建索引失败，升级随之中断。按报错的表去掉重复行再启动；开发库也可以重建后重新 `seed`。
:::

## 配置

都在 `BasicApp:Schema` 节下，环境变量写成 `BasicApp__Schema__AutoUpgrade` 这样。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `AutoUpgrade` | `true` | 启动时是否自动升级。关掉时由运维先跑 `schema upgrade` 再启动 |
| `CreateDatabase` | `false`（Development 为 `true`） | 升级前平台库不存在时是否先建库。缺省关，库名写错时不会悄悄建出一个空库；建库经各库的维护库，连接账号要有建库权限；Oracle 不建 |
| `Directory` | 程序目录下的 `Schema` | 脚本目录，相对路径按程序目录解析 |
| `LockExpiryMinutes` | `30` | 升级锁的失效时间（分钟） |
| `LockWaitMinutes` | `10` | 等别的节点升级完的最长时间（分钟） |

两个开关只认 `true` 或 `false`；两个分钟数只认 1 到 1440 的整数。写错了启动即失败，错误里带着键名和写错的值。

## 错误码

| 错误码 | 退出码 | 什么时候 |
| --- | --- | --- |
| `RUNTIME_VALIDATION_003` | 2 | 脚本目录不合规：子目录名不是版本号、库类型目录名写错、脚本没放进库类型目录 |
| `RUNTIME_VALIDATION_004` | 2 | 库的结构版本比程序要的新 |
| `RUNTIME_UNAVAILABLE_001` | 6 | 平台库升级失败：连不上、库不存在且没打开 `CreateDatabase`、SQL Server 没打开快照读、脚本或按实体建表出错 |
| `RUNTIME_UNAVAILABLE_002` | 6 | 等别的节点升级超时；维护页重试独立库时它正被别的节点升级 |
| `RUNTIME_UNAVAILABLE_003` | — | 维护模式下的请求（HTTP 503） |
| `RUNTIME_UNAVAILABLE_005` | 6 | 租户独立库初始化、读取或升级失败；`schema upgrade` 与 `schema plan` 有独立库失败时以它退出 |
| `RUNTIME_UNAVAILABLE_007` | — | 租户独立库没有升到当前结构版本，这个租户的调用暂不可用（HTTP 503） |
| `RUNTIME_UNAVAILABLE_008` | — | 租户配了独立库还没初始化，这个租户的调用暂不可用（HTTP 503） |
| `MAINTENANCE_VALIDATION_007` | — | 在版本管理页对平台库点「重试升级」：平台库只在节点启动时或用命令升级 |
| `MAINTENANCE_CONFLICT_005` | — | 释放升级锁时，锁已不在指定的节点手里 |

退出码是命令行的约定，见[命令行](./cli#输出与退出码)。

## 版本与升级记录

Maintenance 包提供管理面（平台侧，页面在「平台管理 › 系统服务」下）：

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `versions.list` / `get` | `maintenance.versions.read` | 每个库一行：平台库为 `platform`，另加各独立库的租户，按库名取。列出库类型、结构状态、结构版本与程序要的版本、最近一次升级的应用版本与时间、升级锁、最近一次失败的原因；读不到的库带错误说明 |
| `versions.plan` | `maintenance.versions.read` | `GET /api/versions/{id}:plan`：只读预览这个库要执行的脚本，要建的表、列与索引，与 `schema plan` 同一份 |
| `versions.upgrade` | `maintenance.versions.upgrade` | `POST /api/versions/{id}:upgrade`：重试升级一个租户独立库，只锁这个库，别的调用不受影响；成功后这个租户恢复可用。平台库不在这里重试（`MAINTENANCE_VALIDATION_007`） |
| `versions.release-lock` | `maintenance.versions.release-lock` | `POST /api/versions/{id}:release-lock`：持锁的节点已经退出时手动释放锁，不用等它过期。锁仍在指定的节点手里才释放，否则 `MAINTENANCE_CONFLICT_005` |
| `migrations.list` / `get` | `maintenance.migrations.read` | 一个库的升级记录，用筛选 `database` 选库，不给即平台库：批次、版本、脚本或 `orm-sync`、节点、成败、耗时；取单条时带执行的 SQL |

结构状态：读不到这个库的台账即「不可达」；读到了按下表从上往下判断，先满足哪条就是哪条。

| 状态 | 含义 |
| --- | --- |
| 升级中（`Upgrading`） | 有节点持着没过期的升级锁 |
| 升级失败（`Failed`） | 台账记着最近一次升级失败的原因 |
| 最新（`Current`） | 结构版本等于程序要的版本 |
| 待升级（`Behind`） | 结构版本与程序要的不同，还没有升级 |

## 常见问题

**启动停在 `Another node is upgrading the database schema; waiting.`**

别的节点正持着升级锁。等它升完即可；持锁节点已经崩溃时，等锁过期，或在版本管理页释放锁。等满 `LockWaitMinutes` 还没轮到，启动以 `RUNTIME_UNAVAILABLE_002` 中断。

**升级失败了，怎么恢复**

看版本管理页这一行的失败原因，或升级记录里失败的那一步与它的 SQL。修好原因（改脚本、清理数据、补权限），再启动或再跑 `schema upgrade`。没有执行成功的脚本会再执行一次，同一版本里已经成功的脚本也会再执行一次。

**新库上 `schema plan` 报 `MULTITENANCY_UNAVAILABLE_003`**

新库还没有租户目录的表，预览读不到租户目录。新库直接 `schema upgrade`，它会先建出全部表。

**能不能退回旧版本的程序**

库已经升级后不能：旧程序看到比自己新的结构版本即拒绝启动（`RUNTIME_VALIDATION_004`）。要退回，连同库一起从升级前的备份恢复。

**脚本已经执行成功了，发现写错了**

已经成功的版本不会再执行。在新的版本目录里写一个修正脚本。

## 延伸阅读

- [命令行](./cli)：`schema upgrade`、`schema plan` 与 `seed` 的完整用法
- [数据库配置](./database)：支持的库、连接与 SQL Server 的快照读
- [多租户 SaaS](./multi-tenancy)：租户独立库的开通
- [初始化](../deployment/initialization) · [版本升级](../deployment/upgrade) · [备份与恢复](../deployment/backup) · [多实例集群](../deployment/cluster) · [健康与可观测性](./health-observability)
