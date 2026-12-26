来源：https://basicapp.docs.xihanfun.com/engineering/schema

# 表结构升级

加表、加字段、加索引不用写 SQL。改好实体，新版本第一次启动时会自动把缺的补上，升级完才开始接请求。只有改名、改类型、删字段和搬数据，才需要写一个脚本。

## 加字段：只改实体

```csharp
[SugarColumn(ColumnName = "website", Length = 256, IsNullable = true, ColumnDescription = "官网")]
public string? Website { get; set; }
```

- 开发环境每次启动都会补上，重启后端就能看到新列。
- 正式环境在**应用版本号变了之后**第一次启动时补。发布前记得改 `backend/Directory.Build.props` 里的 `<Version>`，这是最容易漏的一步：版本号没变，新加的列不会建出来，页面打不开，日志里是 `42703: column … does not exist`。
- 表里已经有数据时，新加的字符串和日期字段要允许为空，否则加列会失败，日志里是 `contains null values`。
- 自动升级只加不减：从实体里删掉的字段，库里的列还在；改了长度或类型，库里也不会跟着变。

## 什么时候要写脚本

| 改动 | 要不要脚本 |
| --- | --- |
| 加表、加列、加索引 | 不要 |
| 改列名、改表名 | 要。不写的话会多出一个空的新列，原来的数据留在旧列里 |
| 改类型、改长度、可空改成必填 | 要 |
| 删列、删表、删索引 | 要 |
| 按规则填充或搬动已有数据 | 要 |

## 写一个脚本

以客户表的 `phone` 改名为 `mobile` 为例。在宿主工程的 `Schema` 目录里，按「版本号 / 库类型」建目录，版本号是这次要发布的版本：

```sql [Schema/<版本号>/postgresql/0001-customer-mobile.sql]
-- 客户表的 phone 改名为 mobile
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.columns
               WHERE table_schema = current_schema()
                 AND table_name = 'crm_customer' AND column_name = 'phone') THEN
        ALTER TABLE crm_customer RENAME COLUMN phone TO mobile;
    END IF;
END
$$;
```

写的时候记住这几点：

- **先判断再改。** 脚本可能因为中途失败被重新执行，已经改过的要能跳过。
- **每种在用的库各写一份**，目录名是 `postgresql`、`mysql`、`sqlserver`。只部署在一种库上时写一份就行。
- **脚本先跑，补表补列在后。** 所以可以在脚本里改名、填数据，剩下的新列和新索引交给自动补。
- **文件按文件名排序执行**，用 `0001-`、`0002-` 开头。
- **租户独立库的表**，脚本放在库类型目录下的 `tenant/` 里。

仓库里 `Schema` 目录下有现成的例子，加列、回填、改成必填、删索引都有，三种库的写法可以对照着看。

::: warning 版本号比库里低的脚本不会执行
升级时只执行比库里记录的结构版本更高的目录，这个版本在「版本管理」页上能看到。你的项目自己从 `1.0.0` 重新编号时要留意，目录名仍要比它大。新建的库直接按实体建成最新结构，不跑任何脚本。
:::

## 先预览，再执行

`schema plan` 只看不改，列出要执行的脚本、要建的表和要加的列：

```bash
dotnet XiHan.BasicApp.Host.dll schema plan      # 预览
dotnet XiHan.BasicApp.Host.dll schema upgrade   # 执行
```

执行成功会输出一行 JSON，`applied` 里列着这次做的每一步；没有可做的就是空的 `[]`。

也可以在「平台管理 › 系统服务 › 版本管理」里点「预览升级」。每一步执行了什么 SQL、花了多久、在哪台机器上，记在同一目录下的「升级记录」里。

大表改类型会锁表。上线前先把正式库的备份还原到测试环境，跑一遍看耗时。

## 升级时别的实例会怎样

多个实例同时启动时，只有一个执行升级，其余的等它，最多等 10 分钟。已经在运行的实例会暂停服务，对请求返回 503，升级完自动恢复，见[多实例集群](/engineering/cluster)。

## 失败了怎么办

- **平台库失败**：应用启动中断，日志里有 `Startup aborted: schema upgrade failed` 和具体原因。改好脚本或数据后重新启动，会从失败的那个版本接着跑。
- **某个租户的独立库失败**：应用照常启动，只有这个租户不可用。处理好原因后，在「版本管理」里点它的「重试升级」。
- **启动卡住，日志反复出现 `Another node is upgrading the database schema; waiting.`**：上次升级到一半进程被杀，锁还占着，30 分钟后自动失效。等不及就用下面的命令放锁。
- **提示库的版本比应用新**（`RUNTIME_VALIDATION_004`）：库已经被更新的版本升级过，换回那个版本，或还原升级前的备份。

平台库的锁没放开时，所有页面都返回 503，要用命令放。先看锁在谁手里，确认那个实例真的停了，再带上它的名字放开：

```bash
dotnet XiHan.BasicApp.Host.dll schema release-lock            # 只看，输出里的 node 是占着锁的实例
dotnet XiHan.BasicApp.Host.dll schema release-lock <实例名>   # 放开
```

名字对不上就不放，退出码 5：锁可能刚换了人，重新看一次。正在升级的实例不要放它的锁，两个实例一起改表会把结构改坏。

租户独立库的锁不影响别人，在「版本管理」里点「释放升级锁」就行。

PostgreSQL 和 SQL Server 的脚本出错会整个回滚；MySQL 改表结构没法回滚，已经执行的部分会留下，这也是脚本要先判断再改的原因。表结构只能往前升，没有降级，所以升级前一定要[备份](/engineering/backup)。

## 不想在启动时自动升级

数据库由专人管理时，关掉自动升级，由他们在发布前执行：

```ini
BasicApp__Schema__AutoUpgrade=false
```

关掉后应用启动时不再检查结构，忘了执行 `schema upgrade` 就会在用到新列时报错。执行升级的数据库账号要有建表、改表的权限；MySQL 的脚本如果用到临时存储过程，还要 `CREATE ROUTINE` 和 `ALTER ROUTINE`。

## 相关

- 换新版本的完整步骤：[版本升级](/engineering/upgrade)
- 从后端到页面加一个字段：[给现有功能加一个字段](/tutorial/add-field)
- 实体和列怎么写：[实体](/basics/entity)
