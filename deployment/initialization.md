来源：https://basicapp.docs.xihanfun.com/deployment/initialization

# 首次初始化与表结构升级

新库上线前要做两件事：按实体建出全部表（表结构升级），再写入初始数据（种子）。以后每次升级版本，表结构也由同一个升级器跟上。本页讲部署时这几步怎么执行、按什么顺序、失败了怎么办；升级器的机制与升级脚本的写法见[表结构升级](../backend/upgrade)，命令的完整参数见[命令行](../backend/cli)。

## 三个动作

| 动作 | 做什么 | 怎么触发 |
| --- | --- | --- |
| 表结构升级 | 新库按实体建全部表并登记结构版本；已有库先执行比台账新的升级脚本，再按实体补缺的表与列；平台库之后逐个升级已就绪的租户独立库 | `schema upgrade` 命令，或 `BasicApp:Schema:AutoUpgrade`（缺省开）时启动自动执行 |
| 种子 | 按号段顺序执行各包登记的种子：平台账号 `superadmin` 与它的全部授予、权限与菜单、套餐、存储配置、系统参数、通知模板、字典、访问策略等；打开演示数据时另写演示租户 | `seed` 命令，或 `BasicApp:Seed:RunOnStartup=true` 时启动后自动执行 |
| 只读预览 | 列出每个库要执行的脚本、要建的表、列与索引，什么都不改 | `schema plan` 命令 |

`schema plan` 用来预览已有库的升级；在一个还没建过表的空库上执行会以 `MULTITENANCY_UNAVAILABLE_003` 失败（租户表还不存在），首次初始化直接执行 `schema upgrade`。

`schema upgrade` 与 `seed` 都可以重复执行：表结构已是最新时升级什么也不做，种子已写过的不会重复写。`superadmin` 的密码只在第一次写入时取 `BasicApp:Seed:SuperAdminPassword`，之后改这个配置不会改库里的密码。

## 首次初始化

<DeploySingleInitSequenceDiagram />

1. **建空库**：在数据库里建好平台库与连接账号。也可以打开 `BasicApp:Schema:CreateDatabase`（缺省关），让升级器在库不存在时经维护库先建库，这要求连接账号有建库权限；Oracle 的库是 DBA 事先建好的用户，不会自动建。缺省关是为了库名写错时不悄悄建出一个空库。
2. **升级表结构**：执行 `schema upgrade`。新库上按实体建全部表，登记当前结构版本，报告形如 `{"from":null,"to":"<结构版本>","applied":["<结构版本>/orm-sync"],…,"failures":[]}`。
3. **写种子**：执行 `seed`，成功时输出 `{"status":"completed","seeders":[…]}`。第一次执行必须配了 `BasicApp:Seed:SuperAdminPassword`，否则失败（`IDENTITY_VALIDATION_026`）。
4. **启动服务**：`AutoUpgrade` 开着时启动前还会核对一次，台账已是最新即跳过，随后开始监听。
5. **登录并改密码**：用 `superadmin` 登录（租户留空），立即修改密码，再建租户与租户管理员。

只开 `AutoUpgrade`、不单独执行第 2 步也可以：第一次启动时升级器会在开始监听之前建好全部表。种子则缺省不随启动执行，要么单独执行 `seed`，要么打开 `BasicApp:Seed:RunOnStartup`。

::: tip 演示数据
`BasicApp:Seed:EnableDemoData=true` 时种子另写六个演示租户、成员与各页面的业务数据（演示账号的密码都是 `Demo@123456`），搭公开演示站点见[公开演示站点](./demo-site)。正式环境保持缺省的 `false`。
:::

## 在各形态里执行命令

命令模式用与服务相同的装配启动宿主，但不监听端口，所以可以在服务运行时执行，不会和它抢 9710 / 9711。日志写到标准错误，标准输出只有命令结果（成功是 JSON，失败是 `{"code","detail"}`），失败时退出码不为 0。命令要读到与服务**完全相同的配置**：同一个库、同一组密钥、同一个数据保护密钥目录。

::: code-group

```bash [Docker Compose]
# init 服务在每次 up 时自动执行 schema upgrade 与 seed；也可以在运行中的后端容器里执行
docker compose exec backend dotnet XiHan.BasicApp.Host.dll schema plan
docker compose exec backend dotnet XiHan.BasicApp.Host.dll seed --list
```

```bash [Linux 原生]
# 用服务账号、服务的环境文件，在程序目录里执行（内容根目录是当前目录，appsettings.json 从这里读）
sudo -u basicapp bash -c 'set -a; . /etc/xihan-basicapp/basicapp.env; set +a; cd /opt/xihan-basicapp && dotnet XiHan.BasicApp.Host.dll schema upgrade'
sudo -u basicapp bash -c 'set -a; . /etc/xihan-basicapp/basicapp.env; set +a; cd /opt/xihan-basicapp && dotnet XiHan.BasicApp.Host.dll seed'
```

```powershell [Windows]
# 在站点目录里执行，用与应用池相同的配置目录（见 Windows 部署）
cd D:\xihan-basicapp\site
$env:XIHAN_CONFIG_PATH = "D:\xihan-basicapp\config"
dotnet .\XiHan.BasicApp.Host.dll schema upgrade
dotnet .\XiHan.BasicApp.Host.dll seed
```

```bash [单独的容器]
# 镜像的入口是 dotnet XiHan.BasicApp.Host.dll，参数直接接在镜像名后面
docker run --rm --env-file basicapp.env -v basicapp-data:/app/data \
  ghcr.io/xihanfun/xihan-basicapp:<版本号> schema upgrade
```

:::

在 Kubernetes 里同理，把 `schema upgrade` 与 `seed` 做成 Job 或 init 容器，挂同一个 Secret 与数据卷，见[多实例集群](./cluster)。

## 版本升级时表结构怎么跟上

程序升级后，库的结构版本落在旧版本上，升级器负责把它推到新版本：

1. **先备份**：平台库、独立库租户的库与数据目录在同一时间点一起备份（见[备份与恢复](./backup)）。结构版本一旦推进，旧版本的程序再连这个库会以 `RUNTIME_VALIDATION_004` 拒绝启动，回退只能靠还原备份。
2. **预览**：用新版本的程序执行 `schema plan`，看要执行哪些脚本、要补哪些表与列。
3. **升级**：
   - `AutoUpgrade` 开着（缺省）：直接用新版本启动，开始监听之前自动升级，升完前这个节点不接请求；
   - 关掉了 `AutoUpgrade`：先执行 `schema upgrade`，成功后再启动新版本。
4. **核对**：在「平台管理」的版本管理页看每个库的结构状态与升级记录（见[表结构升级](../backend/upgrade)）。

升级脚本随程序发布，放在程序目录的 `Schema/<版本>/<库类型>/` 下，库类型目录是 `postgresql`、`mysql`、`sqlserver`、`oracle`，租户独立库的脚本在库类型目录下的 `tenant/` 里。升级器按台账只执行比库新的、本库类型的脚本，**不要手工对库执行这些脚本**。目录可以用 `BasicApp:Schema:Directory` 改，相对路径按程序目录解析。

版本升级的完整步骤（换程序、前端、配置变更与回退）见[版本升级](./upgrade)。

## 维护模式

多个节点共用一个库时，同一时刻只有一个节点能升级：升级器经版本台账上的升级锁互斥，别的节点最多等 `BasicApp:Schema:LockWaitMinutes`（缺省 10 分钟），等不到即升级失败、中断启动。

升级期间，**已经在运行**的其他节点每 10 秒读一次台账，看到有节点持着没过期的锁就进入维护模式：

- 除 `/health` 与 `/.well-known/` 开头的路径外，所有请求（包括实时推送的 Hub）都返回 `503`；
- 响应是 `application/problem+json`，错误码 `RUNTIME_UNAVAILABLE_003`，带 `Retry-After: 30`；
- 锁释放后的下一次轮询退出维护模式。

正在升级的节点自己还没开始监听，反向代理连它会得到 `502`。单机部署升级时会有一小段时间不可用；要不停服升级，按[多实例集群](./cluster)滚动替换节点。

## 失败了怎么办

| 现象 | 原因 | 处理 |
| --- | --- | --- |
| 启动日志 `Startup aborted: schema upgrade failed (<错误码>): …`，进程退出；或 `schema upgrade` 以非零退出码结束 | 平台库升级失败：连不上库、脚本出错、新唯一索引遇到重复数据等 | 按错误信息修好原因，再执行一次。每一步都记在库的升级记录 `sys_migration_history` 里，失败原因也写进台账 `sys_version` |
| `RUNTIME_VALIDATION_003` | 脚本目录不合规：目录名不是 `主.次.修订`、库类型目录名写错、脚本没放进库类型目录 | 检查程序目录下的 `Schema/`（或 `BasicApp:Schema:Directory` 指向的目录） |
| `RUNTIME_VALIDATION_004` | 库的结构版本比程序还新 | 用不低于库版本的程序；要回到旧版本只能还原升级前的备份 |
| 等了约 10 分钟后升级失败 | 别的节点持着升级锁：正在升级，或中途崩溃留下了锁 | 确认那个节点确实还在升级就继续等；它已经不在了，等锁过期（`LockExpiryMinutes`，缺省 30 分钟），或在还能访问的节点上从版本管理页释放锁 |
| 启动成功，但某个租户的调用全是 `503`（`RUNTIME_UNAVAILABLE_007`），健康项 `basicapp.schema` 降级 | 平台库升好了，只有这个租户的独立库失败 | 别的租户与平台照常。修好原因后在版本管理页重试这个库；`schema upgrade` 命令此时会输出报告（`failures` 列出失败的库）并以失败退出 |
| `seed` 失败，或打开 `RunOnStartup` 后启动即停止 | 某个种子执行失败，如没配 `SuperAdminPassword` | 按 `{"code","detail"}` 修好后重新执行 `seed`，可以用 `--only <名>` 只跑某几个 |

## 延伸阅读

- [表结构升级](../backend/upgrade)：升级器的执行顺序、写升级脚本、版本管理页与权限码。
- [命令行](../backend/cli)：`schema plan`、`schema upgrade`、`seed --only`、`seed --list` 等。
- [版本升级](./upgrade) · [备份与恢复](./backup) · [多实例集群](./cluster)
