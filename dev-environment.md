来源：https://basicapp.docs.xihanfun.com/dev-environment

# 开发环境

本页说明参与后端或前端开发要装哪些工具、框架怎么引用、本机要起哪些中间件，以及端口与常用命令。只想先跑起来，直接看[快速开始](./getting-started)。

<StartDevTopologyDiagram />

## 运行环境要求

| 工具 | 要求 | 用途 |
| --- | --- | --- |
| .NET SDK | .NET 10（目标框架 `net10.0`） | 后端构建、测试与运行；仓库根的 `global.json` 只指定测试运行器，不锁 SDK 版本 |
| Node.js | 24+ | 前端与文档站 |
| pnpm | 11+ | 前端包管理；`frontend/package.json` 的 `packageManager` 写了确切版本，pnpm 会自动切换。前端没有锁文件，安装一律带 `--no-frozen-lockfile` |
| Git | 近期版本即可 | 检出 BasicApp；以源码联调框架时再检出 XiHan.Framework |
| PostgreSQL | 14+ | 平台库；独立库租户另建库。CI 与编排用 `postgres:19-alpine` |
| Docker | 可选 | 本机起 PostgreSQL、Redis 等中间件，或用 `docker-compose.yml` 起整套 |

## IDE

| 区域 | 建议 |
| --- | --- |
| 后端 | 支持 `.slnx` 解决方案格式的 Visual Studio 或 JetBrains Rider；VS Code 装 C# Dev Kit 也可以。打开 `backend/XiHan.BasicApp.slnx`，联调框架源码时打开 `backend/XiHanFun.Local.slnx` |
| 前端 | VS Code 装 Vue 官方扩展、ESLint 与 Stylelint；打开 `frontend/` 目录。仓库自带 i18n Ally 的文案目录设置（`.vscode/settings.json`） |

后端的编码风格写在 `backend/.editorconfig`，构建期执行（`EnforceCodeStyleInBuild`），警告即错误。IDE 里出现的风格提示，Release 构建同样会报。

## 框架引用

后端以哪种方式引用 XiHan.Framework，由打开或构建的解决方案决定，开关集中在 `backend/props/framework.props`：

<StartFrameworkRefDiagram />

| 解决方案 | 引用方式 | 什么时候用 |
| --- | --- | --- |
| `backend/XiHan.BasicApp.slnx` | NuGet 包，版本取 `XiHanFrameworkPackageVersion` | 日常开发、CI 与镜像；克隆本仓库即可还原与构建 |
| `backend/XiHanFun.Local.slnx` | 同级 `XiHan.Framework/framework/src` 的源码（ProjectReference） | 要连框架源码一起调试、或改框架；解决方案里另登记了框架的工程 |

不经解决方案直接构建单个工程（如 `dotnet run --project backend/src/XiHan.BasicApp.Host`）时同样用 NuGet 包。

::: details 用源码联调框架
把框架检出到与 BasicApp 同级、`XiHanFrameworkCommit` 锁定的提交上：

```text
<工作目录>/
├─ XiHan.BasicApp/          # 打开 backend/XiHanFun.Local.slnx
└─ XiHan.Framework/         # 检出 backend/props/framework.props 锁定的提交
   └─ framework/src/
```

```bash
git clone https://github.com/XiHanFun/XiHan.Framework.git
commit=$(grep -oP '(?<=<XiHanFrameworkCommit>)[0-9a-f]+' XiHan.BasicApp/backend/props/framework.props)
git -C XiHan.Framework checkout "$commit"
```

| 属性 | 作用 |
| --- | --- |
| `XiHanFrameworkPackageVersion` | 框架 NuGet 包的确切版本；与锁定提交是同一份框架代码，升级框架时两处一起改 |
| `XiHanFrameworkCommit` | 源码模式锁定的框架提交；以源码构建时，架构测试 `FrameworkPinTests` 要求同级检出的 HEAD 是它 |
| `XiHanFrameworkSrc` | 框架源码目录，缺省是仓库同级的 `XiHan.Framework/framework/src/`；显式指定 `-p:XiHanFrameworkSrc=<检出>/framework/src/` 时也改用源码 |
| `UseXiHanFrameworkSource` | 缺省按解决方案判定：名字以 `XiHanFun` 开头且同级有框架源码才用源码；`-p:UseXiHanFrameworkSource=true` / `false` 强制指定 |

源码模式下被引用的框架工程必须在解决方案里，否则 Visual Studio 还原报 NU1105，所以框架工程只登记在 `XiHanFun.Local.slnx`。BasicApp 新建包时两份解决方案都要登记；框架新增的包要补进 `XiHanFun.Local.slnx`，否则 IDE 不还原它。

同级检出停在别的提交、又不想切换时，用 `git archive` 把锁定提交导出成快照，再以 `-p:XiHanFrameworkSrc=<快照>/framework/src/` 构建（做法见后端技能 `.agents/skills/backend-development/references/backend.md`）；快照没有 Git 历史，只有 `FrameworkPinTests` 失败属预期。
:::

## 本地中间件

开发配置 `backend/src/XiHan.BasicApp.Host/appsettings.Development.json` 叠加在 `appsettings.json` 之上，连接都写成 `XiHan:Bindings` 下的绑定：

| 中间件 | 开发配置 | 不装会怎样 |
| --- | --- | --- |
| PostgreSQL | 绑定 `db`：`127.0.0.1:5432`，库 `xihan_basicapp`，账号 `postgres` / `postgres`；打开了 `BasicApp:Schema:CreateDatabase`，库不存在先建库 | 启动以 `RUNTIME_VALIDATION_001` 中断，必需 |
| Redis | 绑定 `cache`：`127.0.0.1:6379`，账号 `redis` / `redis` | 配了连不上即启动失败；把绑定置空即改走进程内缓存 |
| RabbitMQ | 绑定 `queue` 已注释 | 消息走进程内实现 |
| Qdrant | `BasicApp:AI:Qdrant` 已注释 | 知识库不可用（`AI_UNAVAILABLE_002`），其余功能不受影响 |
| OpenTelemetry 收集器 | `XiHan:Observability:OpenTelemetry:Otlp` 已注释 | 不导出遥测 |

配了值才装对应的 Provider，值为空白即视为没配；配了而连不上，启动时报错中断，不会悄悄退回内存实现。`queue` 绑定的类型写 `cache:distributed` 时用 Redis Streams 做消息代理，写 `queue` 时用 RabbitMQ，两者只能选一个。完整的键见[配置参考](./configuration)，多实例为什么必须配 Redis 见[集群部署](./deployment/cluster)。

本机的地址或账号与开发配置不同时，用环境变量或用户机密覆盖，不要改 `appsettings.Development.json`，也不要提交真实密码。环境变量里配置键的 `:` 写成两个下划线（[ASP.NET Core 配置](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/configuration/)）：

::: code-group

```bash [Bash]
export XiHan__Bindings__db__value='Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=<用户>;Password=<密码>'
# 不带账号的本机 Redis
export XiHan__Bindings__cache__value='127.0.0.1:6379'
# 不用 Redis
export XiHan__Bindings__cache__value=
```

```powershell [PowerShell]
$env:XiHan__Bindings__db__value = 'Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=<用户>;Password=<密码>'
$env:XiHan__Bindings__cache__value = '127.0.0.1:6379'
# 不用 Redis：PowerShell 赋空串会删掉变量，写一个空格
$env:XiHan__Bindings__cache__value = ' '
```

:::

长期使用的个人设置可以写进[用户机密](https://learn.microsoft.com/zh-cn/aspnet/core/security/app-secrets)（宿主工程的 `UserSecretsId` 是 `xihan-basicapp-next`），只对本机的 Development 生效：

```bash
cd backend/src/XiHan.BasicApp.Host
dotnet user-secrets set "XiHan:Bindings:db:value" "Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=<用户>;Password=<密码>"
```

用容器起中间件时，镜像与仓库根的 `docker-compose.yml` 保持一致：

```bash
docker run -d --name xihan-pg -e POSTGRES_PASSWORD=postgres -p 5432:5432 postgres:19-alpine
docker run -d --name xihan-redis -p 6379:6379 redis   # 不带账号，连接串用 127.0.0.1:6379
```

开发配置打开了 `XiHan:Persistence:SqlSugar:InitTables`：启动时按已登记的实体建缺表、加缺列，改了实体重启即生效。正式环境由表结构升级器在启动时按实体建表补列、执行升级脚本，见[首次初始化与表结构升级](./deployment/initialization)。

## 开发配置打开的其他开关

| 配置 | 开发值 | 作用 |
| --- | --- | --- |
| `BasicApp:Seed:RunOnStartup` | `true` | 每次启动跑一遍种子 |
| `BasicApp:Seed:SuperAdminPassword` | `SuperAdmin@123` | `superadmin` 的初始密码，只用于开发 |
| `BasicApp:ApiDocs:Enabled` | `true` | 映射 `/openapi.json`、`/openapi/<组名>.json` 与 `/scalar`（不写时只在 Development 打开） |
| `BasicApp:Auth:SelfRegistrationEnabled` | `true` | 登录页出现「立即注册」，注册出不带角色的平台账号 |
| `BasicApp:Auth:OAuth:CallbackBaseUrl` | `http://localhost:9100` | 第三方登录的回调经前端开发服务器 |
| `XiHan:Security:Jwt:Secret`、`XiHan:ObjectStorage:SignedUrls:Secret` | 开发用公开值 | 非开发环境必须换成至少 32 字节的随机串 |
| `XiHan:Security:Outbound:AllowLoopback` | `true` | 放行回环地址，本机的模型端点、MinIO 与 Webhook 调试服务可以直接连 |
| `XiHan:Security:WebAuthn` | 依赖方 `localhost`，来源 `9100`、`9130` | 打开通行密钥登录 |
| `BasicApp:CodeGeneration:EnableGenerateToProject` | `true` | 代码生成可以直接写进本仓库的 `backend/`、`frontend/` |

邮件、短信、对象存储、群机器人与 Telegram 都在后台页面里配置，开发环境不需要预装服务。

### 第三方登录

第三方登录的回调地址是 `<CallbackBaseUrl>/api/oauth/<Name>/callback`，开发时即 `http://localhost:9100/api/oauth/<Name>/callback`，到第三方后台登记这个地址。客户端 ID 与密钥用用户机密写进 `BasicApp:Auth:OAuth:Providers`，配好重启后端，登录页就出现对应按钮：

```bash
cd backend/src/XiHan.BasicApp.Host
dotnet user-secrets set "BasicApp:Auth:OAuth:Providers:0:Name" "github"
dotnet user-secrets set "BasicApp:Auth:OAuth:Providers:0:ClientId" "<客户端 ID>"
dotnet user-secrets set "BasicApp:Auth:OAuth:Providers:0:ClientSecret" "<客户端密钥>"
```

提供方的名字与各自的配置项见[认证](./backend/authentication)。

## 端口一览

| 进程 | 地址 | 来源 |
| --- | --- | --- |
| 后端 HTTP | `http://localhost:9710` | `appsettings.json` 的 `Kestrel:Endpoints:Http` |
| 后端 gRPC（HTTP/2） | `http://127.0.0.1:9711` | `Kestrel:Endpoints:Grpc`，只监听本机 |
| 前端开发服务器 | `http://localhost:9100` | `frontend/.env.development` 的 `VITE_PORT` |
| 端到端冒烟的后端 / 前端 | `9730` / `9130` | `frontend/e2e/env.ts` |
| 文档站 | `http://localhost:5173` | `docs/` 下 `pnpm dev`，VitePress 缺省 |

改后端端口用环境变量 `Kestrel__Endpoints__Http__Url`；前端的代理目标 `VITE_DEV_PROXY_TARGET` 要跟着改，写进 `frontend/.env.development.local`（写进 `.env.local` 会被 `.env.development` 盖掉）。开发服务器代理的路径是 `/api`、`/openapi.json`、`/mcp`、`/health`、`/blobs` 与 `/hubs`（WebSocket）。

## 常用命令

::: code-group

```bash [后端（仓库根）]
dotnet restore backend/XiHan.BasicApp.slnx
dotnet build backend/XiHan.BasicApp.slnx -c Release --no-restore
pwsh -File backend/scripts/Test-Project.ps1 Architecture
pwsh -File backend/scripts/Test-Project.ps1 Integration -Class SettingsConfigsTests   # 集成测试写明跑哪几个测试类
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- seed
dotnet run --project backend/src/XiHan.BasicApp.Host -- operations          # 列出操作 ID、稳定性、暴露面与权限
dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"
```

```bash [前端（frontend/）]
pnpm install --no-frozen-lockfile
pnpm dev
pnpm gen:contracts   # 由 contracts/openapi.json 生成 packages/contracts/*
pnpm check           # type-check → lint → px → token → i18n → modules → tests → headers → contracts → permissions
pnpm test components # 一次只跑一个包的单测；pnpm test --list 列出包
pnpm build
pnpm e2e             # 端到端冒烟：自起后端与前端；首次先 pnpm exec playwright install chromium
```

:::

`dotnet run` 以工程目录为工作目录，路径参数（如 `--out`）一律给绝对路径。宿主的全部命令（`seed`、`schema`、`operations`、`contracts export`、`plugins`）见[命令行](./backend/cli)。

### 测试

本机一次只跑一个后端测试项目或一个前端包，没有全量入口：集成测试每个用例都起一次宿主，一起跑会占满开发机。只跑改动影响到的测试，通过后再跑构建、`pnpm check` 等门禁；全部测试由 CI 跑。

后端测试走 Microsoft.Testing.Platform（仓库根 `global.json`），用 `backend/scripts/Test-Project.ps1` 跑；直接 `dotnet test` 会报「运行 ComputeRunArguments 目标失败」。集成测试缺省用 SQLite 临时库；连外部服务的用例读环境变量，没设即跳过：

| 变量 | 用途 |
| --- | --- |
| `XIHAN_TEST_DB` | 设为 `postgresql`、`mysql`、`sqlserver` 或 `oracle` 时，集成测试改用对应的真实库（连接取下面的变量） |
| `XIHAN_TEST_POSTGRES` | 真实 PostgreSQL，只写到服务器级、不含库名（如 `Host=127.0.0.1;Port=5432;Username=postgres;Password=<密码>`） |
| `XIHAN_TEST_MYSQL` / `XIHAN_TEST_SQLSERVER` / `XIHAN_TEST_ORACLE` | 其他数据库，以及代码生成读外部库的用例 |
| `XIHAN_TEST_REDIS` / `XIHAN_TEST_RABBITMQ` | 分布式缓存与消息的用例 |
| `XIHAN_TEST_S3`（另有 `_ACCESS_KEY`、`_SECRET_KEY`） | S3 兼容存储的用例 |
| `XIHAN_TEST_QDRANT` | 知识库检索的用例 |
| `XIHAN_TEST_CODEGEN_COMPILE` | 设为框架源码的 `src/` 目录时，编译代码生成的产物（手动触发，不进缺省 CI） |

```bash
XIHAN_TEST_POSTGRES='Host=127.0.0.1;Port=5432;Username=postgres;Password=<密码>' \
  pwsh -File backend/scripts/Test-Project.ps1 Integration -Class MultiDatabaseSmokeTests
```

前端的端到端冒烟（`pnpm e2e`）以 Development 环境自起后端与前端预览，用本机 PostgreSQL 的 `xihan_basicapp_e2e` 库，并把缓存与队列绑定置空，不连本机 Redis。

## 下一步

- [快速开始](./getting-started) · [目录结构](./project-structure) · [配置参考](./configuration)
- 后端从[后端开发流程](./backend/development)开始，前端从[前端开发流程](./frontend/development)开始。
