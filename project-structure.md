来源：https://basicapp.docs.xihanfun.com/project-structure

# 目录结构与代码地图

本页按仓库实际目录逐个说明每个目录放什么，并列出常见改动对应的代码位置，适合开始修改代码之前查阅。

<StartRepoMapDiagram />

## 仓库根

```text
XiHan.BasicApp/
├─ AGENTS.md  CLAUDE.md          # AI Agent 约定（CLAUDE.md 链接到 AGENTS.md）
├─ README.md  README_cn.md  LICENSE
├─ global.json                   # dotnet test 走 Microsoft.Testing.Platform
├─ docker-compose.yml  .env.example   # 单实例容器编排与它的环境变量模板，见部署
├─ .agents/skills/               # 仓库技能：后端、前端、契约、提交信息、PR、版本发布等
├─ .claude/skills                # 链接到 .agents/skills
├─ .github/                      # GitHub 的工作流、Issue / PR 模板、依赖更新与 CI 分片脚本
├─ .gitee/  .gitcode/            # 两个镜像平台的 Issue / PR 模板
├─ .vscode/                      # 编辑器的多语言插件路径
├─ assets/                       # README 用的横幅、架构图与预览截图（本站的界面预览也读这里）
├─ backend/                      # 后端
├─ frontend/                     # 前端
├─ docs/                         # 本文档站
└─ plans/                        # 新功能的方案（落地后删）与性能基准脚本
```

`.github/` 下：

| 路径 | 内容 |
| --- | --- |
| `workflows/ci.yml` | 后端构建与分片测试（PostgreSQL、MySQL、SQL Server）、契约漂移、前端门禁与构建、端到端冒烟 |
| `workflows/release.yml` | 推送版本标签后核对版本号，构建后端镜像推到 GHCR |
| `workflows/deploy-docs.yml` | 构建并部署本文档站 |
| `scripts/` | 按各测试类的实测耗时把集成测试均衡分片 |
| `ISSUE_TEMPLATE/`、`PULL_REQUEST_TEMPLATE.md`、`dependabot.yml` | Issue / PR 模板与依赖更新 |

## 后端

```text
backend/
├─ XiHan.BasicApp.slnx           # 用框架的 NuGet 包，克隆即可构建
├─ XiHanFun.Local.slnx           # 另含同级框架的源码工程，联调框架用
├─ Directory.Build.props         # net10.0、版本号、警告即错误、生成文档文件
├─ Directory.Packages.props      # 中央包版本
├─ Directory.Build.targets       # 把 XiHanFrameworkReference 转成包引用或源码引用
├─ props/framework.props         # 框架引用方式：包版本与源码的锁定提交
├─ .editorconfig                 # 代码风格，构建期执行
├─ Dockerfile  .dockerignore     # 后端镜像（框架从 NuGet 还原）
├─ deploy/                       # 原生部署的进程托管配置（Supervisor）
├─ scripts/                      # 测试运行器 Test-Project.ps1：本机一次只跑一个测试项目
├─ src/                          # 能力包与宿主，见下表
├─ samples/CrmPlugin/            # 进程外插件示例（短名 crm），集成测试把它装成插件包走全程
└─ test/
   ├─ XiHan.BasicApp.Architecture.Tests   # 架构测试，见下文
   └─ XiHan.BasicApp.Integration.Tests    # 集成测试：经 TestServer 走真实 HTTP
```

`src/` 下每个目录是一个工程：

| 工程 | Tier | 内容 |
| --- | --- | --- |
| `XiHan.BasicApp.Contracts` | 0 | 实体基类、分页与批量结果、权限描述、页面登记、跨包接口、消息主题、公开事件、种子号段 |
| `XiHan.BasicApp.Runtime` | 0 | SqlSugar 接线、`TenantScopedQuery`、操作人、数据保护、表结构升级器、种子执行器、维护模式 |
| `XiHan.BasicApp.Identity` | 1 | 账号、登录、令牌与会话、个人中心、模仿登录、外部主体、开放接口凭证 |
| `XiHan.BasicApp.Tenancy` | 1 | 租户、套餐、成员、我的订阅 |
| `XiHan.BasicApp.Organization` | 1 | 部门、岗位、部门成员 |
| `XiHan.BasicApp.Access` | 1 | 角色、授权与收窄规则、数据范围、字段安全、子账号、菜单 |
| `XiHan.BasicApp.Settings` | 2 | 参数、字典、业务编号、站点设置 |
| `XiHan.BasicApp.Files` | 2 | 存储配置、文件、导出中心、导入任务 |
| `XiHan.BasicApp.Notification` | 2 | 通知公告、收件箱、模板、邮件短信、机器人 |
| `XiHan.BasicApp.Auditing` | 2 | 各类日志的写入、查询与保留清理，链路追踪 |
| `XiHan.BasicApp.Maintenance` | 2 | 任务调度、缓存、服务监控、版本与升级记录 |
| `XiHan.BasicApp.OpenPlatform` | 2 | 签名开放接口、OAuth 2.0 / OIDC 服务端、Webhook |
| `XiHan.BasicApp.Realtime` | 2 | 通知 Hub 与按受众推送 |
| `XiHan.BasicApp.Workbench` | 3 | 工作台小组件 |
| `XiHan.BasicApp.Workflow` | 3 | 流程定义与实例、发起中心、审批中心 |
| `XiHan.BasicApp.Forms` | 3 | 表单模板与版本、流程单据、提交数据的校验 |
| `XiHan.BasicApp.Printing` | 3 | 打印模板与数据源 |
| `XiHan.BasicApp.Reporting` | 3 | 报表定义与版本、报表中心、数据大屏、数据集取数 |
| `XiHan.BasicApp.CodeGeneration` | 3 | 代码生成与零代码运行时 |
| `XiHan.BasicApp.Chat` | 3 | 在线聊天、通话与聊天审计 |
| `XiHan.BasicApp.AI` | 3 | AI 提供商、提示词、知识库、助手 |
| `XiHan.BasicApp.Plugins` | 3 | 插件包的核对、安装、授予、升级与卸载 |
| `XiHan.BasicApp.Host` | — | 宿主：装配全部能力包，见下文 |

Tier 的含义与依赖规则见[系统概述](./overview#能力包分层)。

### 宿主

```text
XiHan.BasicApp.Host/
├─ Program.cs                    # 入口：导出契约、命令模式、启动前升级表结构、运行、启动后执行种子
├─ BasicAppHost.cs               # 装配框架与能力包、ASP.NET Core 中间件、映射端点
├─ HostModules.cs                # 可选模块开关
├─ HostProviders.cs              # 按配置装 Redis、消息代理、通行密钥
├─ SchemaStartup.cs  SeedStartup.cs   # 启动前的表结构升级、启动后的种子
├─ Commands/                     # seed、schema、plugins 等命令与无监听的命令宿主
├─ Contracts/                    # contracts export：openapi.json、realtime.json、events.json
├─ Endpoints/                    # 普通端点：文件、头像、站点资源、聊天附件、代码生成产物包、插件
├─ Schema/<版本>/<库类型>/*.sql   # 升级脚本，只放 ORM 做不了的改动，用到的版本与库类型才建目录
├─ IpDatabases/                  # IP 归属地离线库
├─ Localization/<区域>.json      # 宿主自身的文案 × 10 区域
├─ Properties/launchSettings.json   # Development 启动配置
├─ appsettings.json  appsettings.Development.json   # 常用配置项与注释；开发专用值
├─ ConfigurationSchema.json      # 配置的 JSON Schema（编辑器补全与校验，架构测试核对同步）
└─ xihan.app.json                # 框架打包规范的应用清单：镜像、端口、绑定、探针
```

命令的用法见[命令行](./backend/cli)，升级脚本的写法见[首次初始化与表结构升级](./deployment/initialization)。

### 一个能力包内部

以 Identity 为例：

```text
XiHan.BasicApp.Identity/
├─ IdentityFeature.cs            # IFeature：清单（Id、Provides、Requires）与 Configure 里的显式登记
├─ IdentityCapabilities.cs       # 本包对外提供的能力 ID
├─ IdentityPermissions.cs        # 权限码常量（PermissionDescriptor），在 All 里登记
├─ IdentityPages.cs              # 页面登记：页面码、路由、文案键、图标、排序、所需权限、所属目录
├─ IdentityMessages.cs           # 消息键常量与消息目录
├─ IdentityErrors.cs             # 错误码常量 IDENTITY_<KIND>_<NNN>
├─ IdentityJsonContext.cs        # 本包 DTO 的源生成序列化上下文
├─ IdentityOptions.cs            # 配置节 BasicApp:Auth
├─ IdentityFieldSecurity.cs      # 可配置字段安全的实体与字段
├─ README.md                     # 本包的职责与边界
├─ Domain/                       # 实体与领域服务
├─ Operations/<资源>/<动词>.cs   # 一方法一操作，请求 / 响应 record 与操作同目录
├─ Queries/                      # 分页、投影、联表，以 TenantScopedQuery 起手
├─ Middleware/                   # 本包贡献的管道中间件
├─ Infrastructure/               # Provider 实现、外部网关、小组件提供者
├─ Localization/<区域>.json      # 10 个区域，键集一致
└─ Seeds/                        # 种子
```

能力包里只允许这几个目录：`Domain`、`Operations`、`Queries`、`Handlers`（消息处理器）、`Middleware`、`Jobs`（后台作业）、`Infrastructure`、`Seeds`、`Schema`、`Localization`，没用到的不建。基座 `Contracts` 与 `Runtime` 不受这条限制。表结构升级脚本统一放在宿主的 `Schema/`，不在包里。

### 架构测试

`XiHan.BasicApp.Architecture.Tests` 用反射检查约定，改了约定相关的代码先跑它：

| 测试类 | 检查什么 |
| --- | --- |
| `TierDependencyTests` | 能力包只向下依赖、同层不互相引用 |
| `PackageStructureTests` | 目录白名单、10 个区域文件键集一致、错误码前缀与编号、公开事件 |
| `OperationContractTests` | 每个操作显式写 `Expose`、所在命名空间、权限码三段式或在匿名白名单 |
| `OperationExposureTests` | 超出 HTTP 的暴露面只给登记过的只读操作 |
| `StabilityTests` | 包与操作的稳定级别 |
| `ContractDtoTests` | 请求 / 响应 DTO 的写法 |
| `EntityMappingTests` | 实体的表名、列名、索引名写法 |
| `ConfigurationSchemaTests` | `appsettings*.json` 的每个键都在 `ConfigurationSchema.json` 里 |
| `XmlDocumentationTests` | XML 文档注释的格式 |
| `FrameworkPinTests` | 源码模式下框架检出在锁定提交上 |

## 前端

```text
frontend/
├─ package.json  pnpm-workspace.yaml   # 依赖与脚本；工作区与 catalog（没有锁文件）
├─ vite.config.ts                # 开发服务器、代理、别名与构建
├─ vitest.config.ts  playwright.config.ts   # 单测；端到端冒烟（自起后端与前端）
├─ eslint.config.mjs  stylelint.config.mjs  tsconfig.json
├─ index.html  public/           # 入口页面与图标
├─ .env  .env.development  .env.example   # Vite 环境变量；正式构建的 .env.production 各部署自建、不入库
├─ Dockerfile  nginx.conf        # 前端镜像：Nginx 托管产物并同源反代后端
├─ contracts/                    # 后端导出的 openapi.json、realtime.json、events.json（入库，CI 比对）
├─ scripts/                      # gen-contracts 与 px、令牌、文案、模块、测试、版权头、权限码门禁
├─ e2e/                          # Playwright 端到端冒烟用例
├─ packages/                     # 别名 ~：壳层与通用能力，不反向引用 @/
└─ src/                          # 别名 @：应用侧
```

### packages

| 目录 | 内容 |
| --- | --- |
| `contracts/` | 生成物 `types.ts`、`operations.ts`、`permissions.ts`、`enums.ts`、`realtime.ts`；手写的 `paging.ts` |
| `request/` | 运行时客户端：拼路由、放请求头、Problem Details 转 `ApiError`、刷新令牌与钩子 |
| `router/` | 守卫、菜单转路由、核心路由 |
| `stores/` | Pinia：权限、认证、应用、标签栏、通知、收藏等 |
| `layouts/` | 前端壳层：侧栏、顶栏、标签、偏好设置、全局搜索、分屏 |
| `components/` | `common`（`XDataTable`、`XEditModal`、`PageShell` 等）与 `schema`（`SchemaPage`） |
| `views/_core/` | 认证页、控制中心、个人中心、OAuth 同意页、关于页、内嵌页与 403 / 404 / 500 |
| `design/` | 令牌（`variables.css`）、XiHan.UI 令牌桥（`xihan-ui.css`）、玻璃材质与全局样式 |
| `locales/` | 壳层文案 × 10 区域与语言登记 |
| `files/` | 上传（秒传、分片） |
| `designers/` | 设计器的共用接入（元素文案、宿主图标与菜单项、属性编辑器）与流程、表单设计器 |
| `printing/` | 打印设计器与打印服务的接入 |
| `reporting/` | 报表设计器与查看器的接入、取数与导出 |
| `plugin-runtime/`、`plugin-kit/` | 插件页面的运行时；插件前端的构建工具（`pnpm plugin:build`） |
| `composables/`、`hooks/`、`utils/`、`constants/`、`types/`、`iconify/` | 组合式函数、工具、常量、类型与离线图标集 |

各包的单测在包内 `tests/`，按被测文件的子路径摆放，命名 `*.spec.ts`。

### src

```text
src/
├─ main.ts  App.vue              # 应用入口
├─ app/                          # 壳层注入的接口实现（context.ts）与附加语言登记（languages.ts）
├─ router/                       # 应用路由入口
├─ styles/                       # 管理页通用样式
├─ types/                        # 环境变量类型
└─ modules/<包>/                 # 与后端能力包一一对应
   ├─ setup.ts                   # 模块登记
   ├─ views/<页面>/index.vue     # 页面，路径由后端页面登记决定
   ├─ locales/<区域>.ts × 10
   └─ tests/
```

模块：`access`、`ai`、`auditing`、`chat`、`codegeneration`、`files`、`forms`、`identity`、`maintenance`、`notification`、`openplatform`、`organization`、`plugins`、`printing`、`reporting`、`settings`、`tenancy`、`workbench`、`workflow`。

二开加附加语言时新建 `src/languages/<区域>/`，仓库里缺省没有这个目录，见[国际化](./frontend/i18n)。

## 代码定位

### 后端

| 要做的事 | 位置 |
| --- | --- |
| 新增 / 修改一个接口 | `src/<包>/Operations/<资源>/<动词>.cs`，请求与响应 record 同目录 |
| 新增权限码 | `<包>Permissions.cs`（`PermissionDescriptor`），在 `All` 里登记 |
| 新增页面（菜单） | `<包>Pages.cs`；前端在 `src/modules/<包>/views/<路径>/index.vue` |
| 新增错误码 / 文案 | `<包>Errors.cs`、`<包>Messages.cs` 与 `Localization/*.json`（10 个区域键集一致） |
| 改表结构 | 改实体；改名、改类型、删列、搬数据另写 `Host/Schema/<版本>/<库类型>/*.sql` |
| 新增配置项 | 包的 `<包>Options.cs`（`BasicApp:*`）、`Host/appsettings.json` 与 `ConfigurationSchema.json` |
| 新增种子 | 包的 `Seeds/`，实现 `ISeeder`，号段见 `Contracts/Seeding/SeedOrders.cs` |
| 新增后台作业 | 包的 `Jobs/`，在 `Configure` 里登记 |
| 新增普通端点（上传、下载、重定向、Hub） | 包内的 `Map*` 扩展或 `Host/Endpoints/`，宿主在 `MapBasicAppEndpoints` 里调用 |

### 前端

| 要做的事 | 位置 |
| --- | --- |
| 调用后端操作 | `import { users } from '~/contracts'`，不手写 URL |
| 列表页 | `SchemaPage` + 资源适配器（`packages/contracts/paging.ts`） |
| 新增模块的文案 | `src/modules/<包>/locales/<区域>.ts`，10 个区域键集一致 |
| 加一种附加语言 | 前端 `src/languages/<区域>/`，后端登记语言包 |
| 壳层注入的接口实现 | `src/app/context.ts` |
| 主题与令牌 | `packages/design/` |

### 前后端同时改动

| 变更 | 后端 | 前端 |
| --- | --- | --- |
| 改 DTO 字段 | 请求 / 响应 record | 重新导出 `openapi.json` → `pnpm gen:contracts` → 改页面 |
| 新增操作 | 操作类、权限码、文案 | 生成契约 → 页面按权限码门控按钮 |
| 新增页面 | `<包>Pages.cs`（组件路径 = 路由去掉前导斜杠 + `/index`） | 同路径的 `index.vue` 与菜单文案键 |

契约改动的完整顺序见[前端契约与请求](./frontend/request)。

## 相关页面

- [系统概述](./overview) · [后端架构总览](./backend/introduction) · [前端简介](./frontend/introduction)
- [加第一个业务功能](./guide/first-feature)
