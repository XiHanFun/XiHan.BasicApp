来源：https://basicapp.docs.xihanfun.com/getting-started

# 快速开始

用最短的命令在本机跑起后端与前端，并以初始超级管理员登录。想先看清每个工具与端口的来龙去脉，读[开发环境](./dev-environment)；想直接用容器起一套，见[容器一体部署](./deployment/docker-compose)。

## 环境要求

| 工具 | 要求 |
| --- | --- |
| .NET SDK | .NET 10 |
| Node.js | 24+ |
| pnpm | 11+（`frontend/package.json` 的 `packageManager` 写了确切版本，pnpm 会自动切换） |
| PostgreSQL | 14+，本机或容器均可 |
| Redis | 可选：开发配置绑了本机 Redis，没有时按下文关掉这项绑定 |

后端以 NuGet 包引用 XiHan.Framework，不需要检出框架源码。

## 命令清单

先看全貌，逐步说明在后面：

```bash
git clone -b dev https://github.com/XiHanFun/XiHan.BasicApp.git
cd XiHan.BasicApp

# 后端：还原并以 Development 启动（建库、建表、写种子都在这一步）
dotnet restore backend/XiHan.BasicApp.slnx
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development

# 前端：另开一个终端
cd frontend
pnpm install --no-frozen-lockfile
pnpm dev
```

浏览器打开 `http://localhost:9100`，租户留空，用 `superadmin` / `SuperAdmin@123` 登录。

<StartBootSequenceDiagram />

## 准备数据库与缓存

开发配置 `backend/src/XiHan.BasicApp.Host/appsettings.Development.json` 写了两项连接绑定：

| 绑定 | 开发配置里的值 | 说明 |
| --- | --- | --- |
| `XiHan:Bindings:db` | `Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=postgres;Password=postgres` | 必需。库不存在时启动先建库（开发配置打开了 `BasicApp:Schema:CreateDatabase`），账号要有建库权限 |
| `XiHan:Bindings:cache` | `127.0.0.1:6379,user=redis,password=redis,defaultDatabase=0` | 可选。配了值就装 Redis 缓存，连不上即启动失败，不会退回进程内缓存 |

本机的地址、端口或账号不一样时，用环境变量覆盖，不要改 `appsettings.Development.json`，也不要把真实密码提交进仓库。配置键里的 `:` 在环境变量里写成两个下划线：

::: code-group

```bash [Bash]
# 数据库在 15432 端口、密码不同
export XiHan__Bindings__db__value='Host=127.0.0.1;Port=15432;Database=xihan_basicapp;Username=postgres;Password=<密码>'
# 本机没有 Redis：把缓存绑定置空，缓存改走进程内实现
export XiHan__Bindings__cache__value=
```

```powershell [PowerShell]
$env:XiHan__Bindings__db__value = 'Host=127.0.0.1;Port=15432;Database=xihan_basicapp;Username=postgres;Password=<密码>'
# PowerShell 赋空串等于删掉变量，这里写一个空格：空白值同样算没配
$env:XiHan__Bindings__cache__value = ' '
```

:::

环境变量只对当前终端生效，之后的 `dotnet run` 要在同一个终端里执行。没有现成的 PostgreSQL 时，可以临时起一个容器（镜像与 `docker-compose.yml` 一致）：

```bash
docker run -d --name xihan-pg -e POSTGRES_PASSWORD=postgres -p 5432:5432 postgres:19-alpine
```

## 启动后端

在仓库根执行：

```bash
dotnet restore backend/XiHan.BasicApp.slnx
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development
```

`Development` 启动配置把环境设成 `Development`，宿主依次做这几件事：

1. 装配框架与全部能力包，读取配置与绑定；没有数据库连接即以 `RUNTIME_VALIDATION_001` 中断。
2. 表结构升级：库不存在先建库，按实体建表补列，执行比版本台账新的升级脚本并记账；平台库失败即中断启动（`BasicApp:Schema:AutoUpgrade`，缺省开）。
3. 开始监听 `http://localhost:9710`（HTTP）与 `http://127.0.0.1:9711`（gRPC，只监听本机）。开发配置打开了 `XiHan:Persistence:SqlSugar:InitTables`，改了实体重启即补表补列。
4. 执行一遍种子（开发配置打开了 `BasicApp:Seed:RunOnStartup`），失败即停止；成功后日志输出 `Startup seeding completed.`。

端点在种子之前就开始服务，看到 `Startup seeding completed.` 再登录。浏览器打开 `http://localhost:9710/scalar` 是接口文档（只在 Development 缺省映射）。

## 写入种子

开发环境每次启动都跑一遍种子，首次启动后即可登录。别的环境缺省不随启动执行，用 `seed` 命令。命令模式用同一套装配但不监听端口，可以和正在运行的宿主同时执行，标准输出只有一行 JSON 结果：

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- seed
```

种子按号段顺序执行、可重复执行。`seed --list` 只列出不执行，`seed --only identity.platform` 只跑指定的种子；可选模块关掉时，它的种子不登记。

| 种子 | 写入 |
| --- | --- |
| `identity.platform` | 平台账号 `superadmin`，密码取 `BasicApp:Seed:SuperAdminPassword` |
| `access.platform` | 平台内置角色 `admin`（通配授予 `*`），并把 `superadmin` 指派进去 |
| `access.menus` | 从各包的页面登记对齐菜单，另写帮助中心等内置目录（只首写） |
| `tenancy.editions` | 套餐：免费版（新租户缺省）、基础版、专业版、企业版 |
| `files.storage-configs` | 平台的本地存储配置 |
| `settings.configs` | 各包登记的内建参数（如 `identity.password`）：元数据每次对齐，值只首写 |
| `notification.templates` | 平台消息模板：验证码、重置密码、注册欢迎与系统通知 |
| `settings.dicts` | 各包登记的内建字典 |
| `access.policies` | 平台侧的六条访问策略（拒绝类停用、只记录类启用） |
| `codegeneration.templates` | 代码生成的内置模板（每次对齐正文） |
| `settings.demo` `tenancy.demo` `organization.demo` `access.demo` `access.demo-policies` `workflow.demo` `notification.demo` `printing.demo` | 演示数据，只在 `BasicApp:Seed:EnableDemoData` 为真时写（开发配置打开）：演示租户 `demo` 及其管理员与成员、部门与岗位、角色与访问策略、四个演示流程、草稿通知、演示打印模板、平台演示字典与示例外部主体类别 |

## 启动前端

另开一个终端：

```bash
cd frontend
pnpm install --no-frozen-lockfile
pnpm dev
```

前端没有锁文件，安装一律带 `--no-frozen-lockfile`。开发服务器监听 `http://localhost:9100`，把 `/api`、`/openapi.json`、`/mcp`、`/health`、`/blobs` 与 `/hubs`（WebSocket）代理到后端，浏览器只和 `9100` 打交道，没有跨域。

代理目标写在 `frontend/.env.development` 的 `VITE_DEV_PROXY_TARGET`（`http://localhost:9710`）。后端改了端口时，在同目录建 `.env.development.local` 覆盖它（这个文件不提交）；写进 `.env.local` 不生效，因为 `.env.development` 的优先级比它高：

```ini
# frontend/.env.development.local
VITE_DEV_PROXY_TARGET=http://localhost:19710
```

## 登录

| 项 | 值 |
| --- | --- |
| 租户 | 留空（平台账号） |
| 用户名 | `superadmin` |
| 密码 | `SuperAdmin@123` |

::: warning 只在开发环境用这个密码
`SuperAdmin@123` 只写在 `appsettings.Development.json` 的 `BasicApp:Seed:SuperAdminPassword` 里。别的环境必须自己配这一项，否则首次 `seed` 以 `IDENTITY_VALIDATION_026` 失败；首次登录后请修改密码。
:::

登录后落到工作台（`frontend/.env` 的 `VITE_HOME_PATH=/workbench/dashboard`）。要体验租户一侧，有三条路：

- 从控制中心切换到演示租户 `demo`：演示种子已把 `superadmin` 加为 `demo` 的成员，`auth.switch-tenant` 沿用同一个会话、换一对令牌。
- 用租户 `demo` 的管理员登录：租户填 `demo`，用户名 `admin`，密码 `Demo@123456`。演示账号的密码标记为「由他人设置」，系统参数 `identity.password` 打开 `forceChange` 后，首次登录要先改密。
- 在用户管理里对租户用户发起模仿登录（`impersonation.start`）。

开发配置还打开了自助注册（`BasicApp:Auth:SelfRegistrationEnabled`），登录页有「立即注册」入口，注册出的是不带角色的平台账号。

## 用命令行调第一个接口

图形验证码缺省开启（`BasicApp:Auth:CaptchaEnabled`），`auth.login` 要带 `captchaId` 与 `captchaCode`。命令行调试时，在启动后端的终端里临时关掉它：

```bash
export BasicApp__Auth__CaptchaEnabled=false
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development
```

然后：

```bash
# 登录方式、是否要求验证码、密码规则
curl http://localhost:9710/api/auth:login-config

# 密码登录
curl -X POST http://localhost:9710/api/auth:login \
  -H 'Content-Type: application/json' \
  -d '{"userName":"superadmin","password":"SuperAdmin@123"}'
```

成功的响应正文直接是 `LoginResponse`，没有信封：

```json
{
  "token": {
    "accessToken": "<JWT>",
    "accessExpiresAt": "2026-12-03T10:10:39.3150309+00:00",
    "refreshToken": "<刷新令牌>",
    "refreshExpiresAt": "2026-12-10T08:10:39.1438443+00:00",
    "sessionId": "01a23af4-…",
    "tenantId": null,
    "mustChangePassword": false,
    "user": { "id": "01a23af0-…", "userName": "superadmin", "…": "…" },
    "tenantName": null,
    "impersonatorUserName": null,
    "twoFactorEnrollmentRequired": false
  },
  "twoFactor": null
}
```

带上访问令牌调一个分页操作：

```bash
curl -X POST http://localhost:9710/api/users:list \
  -H 'Authorization: Bearer <JWT>' \
  -H 'Content-Type: application/json' \
  -d '{"page":{"index":1,"size":20}}'
```

响应是 `{ "items": [ … ], "total": …, "page": { "index": 1, "size": 20 } }`。失败时返回 `application/problem+json`，按 `code` 判断原因；令牌刷新、切换租户与错误码的完整说明见[接口对接指南](./api-guide)。

## 常见问题

- **启动即退出，日志里有 `RUNTIME_VALIDATION_001`**：没有数据库连接串，检查 `XiHan:Bindings:db:value` 与环境变量拼写。
- **启动报连不上数据库或密码认证失败**：开发配置指向 `127.0.0.1:5432`、账号 `postgres` / `postgres`，与本机不一致时按上文用环境变量覆盖。
- **启动日志有 `Failed to connect to Redis` 随即退出**：开发配置绑了 `127.0.0.1:6379`（带账号 `redis` / `redis`），本机没有 Redis 就把 `XiHan__Bindings__cache__value` 置空；有不带账号的 Redis 时改成 `127.0.0.1:6379`。
- **登录提示验证码错误**：验证码缺省开启，前端登录页会显示图片；命令行调试时按上文关掉。
- **登录提示账号或密码错误**：非 Development 环境要先跑 `seed`；Development 下等日志出现 `Startup seeding completed.` 再登录。
- **前端页面空白、接口 404 或 502**：后端没起来，或代理目标与后端地址不一致，检查 `VITE_DEV_PROXY_TARGET`。
- **用 `XiHanFun.Local.slnx` 构建时 `FrameworkPinTests` 失败**：同级 XiHan.Framework 没有检出在锁定提交上，见[框架引用](./dev-environment#框架引用)。

更多见[常见问题](./faq)。

## 下一步

- 按[新手路线](./guide/beginner)把项目结构过一遍，再照[第一个业务功能](./guide/first-feature)动手写一个。
- 想知道每个目录放什么，读[目录结构](./project-structure)；对接接口读[接口对接指南](./api-guide)。
- 部署到服务器见[部署](./deployment)。
