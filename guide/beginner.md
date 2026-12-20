来源：https://basicapp.docs.xihanfun.com/guide/beginner

# 新手路线

本页给第一次用 BasicApp、要做一个小型项目的开发者：一个团队、一个数据库、单实例部署。先把系统在本机跑起来，再亲手加一个功能，最后按需要往下读。每一步写清做什么、做完应看到什么、卡住先查什么；具体命令与参数在[快速开始](../getting-started)和[开发环境](../dev-environment)，这里只在必要处给出。

<GuideBeginnerRouteDiagram />

## 准备工具

| 工具 | 要求 | 获取 |
| --- | --- | --- |
| .NET SDK | .NET 10 | [下载页](https://dotnet.microsoft.com/download/dotnet/10.0) |
| Node.js | 24+ | [下载页](https://nodejs.org/en/download) |
| pnpm | 11+ | [安装说明](https://pnpm.io/installation) |
| Git | 任意 | [下载页](https://git-scm.com/downloads/) |
| Docker | 可选，用来起 PostgreSQL | [安装说明](https://docs.docker.com/get-docker/) |

**应看到**：`dotnet --version` 的主版本是 10，`node --version` 不低于 24，`pnpm --version` 不低于 11。`frontend/package.json` 的 `packageManager` 写了确切的 pnpm 版本，在 `frontend/` 下执行时 pnpm 会自动切到这个版本。

后端以 NuGet 包引用 XiHan.Framework，不需要检出框架源码。克隆仓库的命令见[快速开始](../getting-started)；克隆后仓库根有 `backend/`、`frontend/`、`docs/` 与 `docker-compose.yml`，各目录放什么见[目录结构与代码地图](../project-structure)。

## 准备数据库

BasicApp 要一个 PostgreSQL 14+。开发配置连 `127.0.0.1:5432`，账号与密码都是 `postgres`，库名 `xihan_basicapp`；库不存在时启动会自己建，所以这个账号要有建库权限。两种准备方式任选其一。

**用容器**：一条命令起一个与开发配置完全对得上的实例，不用改任何配置：

```bash
docker run -d --name xihan-pg -e POSTGRES_PASSWORD=postgres -p 5432:5432 postgres:19-alpine
```

**本机安装**：从 [PostgreSQL 官网](https://www.postgresql.org/download/)装 14 或更高版本。安装时给 `postgres` 账号设的密码不是 `postgres`，或者端口不是 5432，就用环境变量 `XiHan__Bindings__db__value` 覆盖连接串，写法见[快速开始](../getting-started)。不要把真实密码写进 `appsettings.Development.json`。

**应看到**：`pg_isready -h 127.0.0.1 -p 5432` 输出 `accepting connections`（容器里执行 `docker exec xihan-pg pg_isready`）。

**卡住先查**：

- 5432 已被别的实例占用：容器换一个主机端口（如 `-p 15432:5432`），连接串里的端口跟着改。
- 认证失败：连接串里的账号、密码与实例不一致。

Redis 不是必需的。开发配置绑了本机 Redis（带账号 `redis` / `redis`），本机没有时把缓存绑定置空，缓存改走进程内实现，单实例开发完全够用；置空的写法同样在快速开始里。

## 启动后端

在仓库根还原并以 `Development` 启动配置运行宿主（命令见[快速开始](../getting-started)）。这一步会依次建库、按实体建表、执行种子，然后监听 `http://localhost:9710`。

**应看到**：日志最后出现 `Startup seeding completed.`；浏览器打开 `http://localhost:9710/scalar` 是接口文档。看到这一行之前不要去登录，端点在种子跑完之前就开始服务了。

**卡住先查**：

- 启动即退出、日志有 `RUNTIME_VALIDATION_001`：没有数据库连接串，检查环境变量的拼写（配置键里的 `:` 在环境变量里写成两个下划线）。
- 日志有 `Failed to connect to Redis` 随即退出：本机没有 Redis，按上一步把缓存绑定置空。配了 Redis 却连不上时宿主直接失败，不会悄悄退回进程内缓存。
- 数据库认证失败或连不上：回到上一步核对连接串。

非 Development 环境启动时不自动写种子，要单独执行 `seed` 命令，见[命令行](../backend/cli)。

## 启动前端

另开一个终端，在 `frontend/` 下安装依赖并启动开发服务器（命令见[快速开始](../getting-started)）。前端没有锁文件，安装一律带 `--no-frozen-lockfile`。

**应看到**：`http://localhost:9100` 出现登录页。开发服务器把 `/api`、`/hubs` 等路径代理到后端 `9710`，浏览器只和 `9100` 打交道。

**卡住先查**：

- 页面空白、接口 404 或 502：后端没起来，或者后端改了端口而代理目标没跟着改。代理目标写在 `frontend/.env.development` 的 `VITE_DEV_PROXY_TARGET`，本机覆盖写进 `.env.development.local`。
- 安装报 pnpm 或 Node 版本不满足：回到「准备工具」。

## 登录

| 身份 | 租户 | 用户名 | 密码 | 进去后看到 |
| --- | --- | --- | --- | --- |
| 平台超级管理员 | 留空 | `superadmin` | `SuperAdmin@123` | 工作台，平台侧的全部菜单 |
| 租户管理员 | 开通时填的租户 ID | 开通时填的登录名 | 开通时填的初始密码 | 租户侧菜单：用户、组织、角色等 |

`superadmin` 的密码只写在开发环境的配置里，别的环境必须自己配。种子不建租户：先用 `superadmin` 在「租户列表」点「开通租户」（套餐选「企业版」），接着填管理员的登录名与初始密码，再用这个管理员登录。

平台侧管租户、套餐、菜单与系统运维，租户侧管本租户的成员与业务数据，两侧看到的菜单不同；概念见[多租户 SaaS 概念](../concepts/multi-tenancy)。

**卡住先查**：

- 提示账号或密码错误：种子还没跑完，等后端日志出现 `Startup seeding completed.`。
- 命令行调登录提示验证码错误：图形验证码缺省开启，前端登录页会显示图片；命令行调试时按快速开始临时关掉。
- 登录后要求先改密码：管理员的初始密码由别人设置，系统参数 `identity.password` 打开了强制改密时会这样，改完即可。

## 加一个功能

照[动手加一个业务功能](./first-feature)做一遍：新建一个能力包，带实体、增删改查五个操作、权限码、页面登记、10 种区域的文案，导出契约后在前端补一个列表页。这一页的代码在一份副本上完整构建、测试并调通过，照抄就能跑。

**应看到**：`dotnet build backend/XiHan.BasicApp.slnx -c Release --no-restore` 0 警告，架构测试与前端 `pnpm check` 通过；重启后端，用租户管理员登录，菜单出现「仓库管理」。

**卡住先查**：

- 架构测试报区域文件的键不一致：10 个 `Localization/<区域>.json` 要有同一组键，且与消息键常量对得上。
- 前端编译报找不到 `warehouses` 或 `ResponseOf<'warehouses.list'>`：后端改完没重新执行 `contracts export` 与 `pnpm gen:contracts`。
- 租户侧没有菜单、调用返回 403 `SECURITY_DENIED_004`：库是在加这个包之前初始化的，新权限码不在套餐白名单里，要用 `superadmin` 在套餐页放行。

## 小型项目可以先不要的

小型项目一个实例、一个库就够，下面这些可以先不动，需要时再加或再关：

| 项 | 缺省 | 什么时候动 |
| --- | --- | --- |
| Redis | 不配：缓存与分布式锁在进程内 | 跑多个实例时再配，见[多实例集群](../deployment/cluster) |
| RabbitMQ 或 Redis Streams | 不配：消息在进程内分发 | 同上 |
| 可选模块 | 全部启用 | 用不到的把 `BasicApp:Modules:<名>:Enabled` 设为 `false`：后端不装配，菜单与权限码不下发，它的表也不建（已建的保留）。可关的有 Workbench、Workflow、Forms、Printing、Reporting、CodeGeneration、Chat、AI、Plugins |
| 租户独立库 | 所有租户共用主库 | 个别租户要求数据物理隔离时，见[多租户 SaaS](../backend/multi-tenancy) |

部署一个实例，最省事的是用仓库根的 `docker-compose.yml` 一体部署，见 [Docker Compose 一体部署](../deployment/docker-compose)；不用容器见 [Linux 原生部署](../deployment/linux)或 [Windows 部署](../deployment/windows)。

## 往下读

- 后端：[开发流程](../backend/development) → [权限管理](../backend/permission) → [多租户 SaaS](../backend/multi-tenancy)。
- 前端：[开发流程](../frontend/development) → [Schema 驱动页面](../frontend/schema-page)。
- 对接接口：[接口对接指南](../api-guide)。
- 项目会长大、团队会变多时读[大型项目路线](./large-project)；要换主题、换库、换存储时读[二次开发路线](./customization)。
