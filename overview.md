来源：https://basicapp.docs.xihanfun.com/overview

# 系统概述

本页从部署形态、整体架构、能力包分层、一次请求的路径与技术栈几个角度建立全局认识，适合开始读代码之前的开发者与做架构评审的人。

## 部署形态

单体部署、按能力包模块化：一个宿主进程 `XiHan.BasicApp.Host` 装配全部能力包，对外提供 HTTP API、内部 gRPC、MCP 与 SignalR Hub；前端是独立构建的单页应用，生产环境由 Nginx 托管并把后端路径同源反代给宿主。多租户、权限与审计贯穿所有包，不是某个模块的附属功能。

宿主可以起多个实例：配上 Redis 后缓存与实时推送跨实例共享，配上消息代理后消息跨实例投递，见[集群部署](./deployment/cluster)。

## 整体架构

<StartArchitectureDiagram />

从上往下：

- **客户端**：Vue 前端是主要调用方；内部服务走 gRPC，AI 客户端走 MCP，第三方系统走签名开放接口、OAuth 2.0 / OIDC 或 Webhook。
- **契约**：后端是契约真源。`contracts export` 导出 `openapi.json` 与 `realtime.json`，前端据此生成 `~/contracts`；gRPC 的 `/operations.proto` 与 MCP 工具来自同一份操作 Schema。
- **宿主**：先过转发头、安全响应头、跨域（配了来源才启用）与维护模式这几层 ASP.NET Core 中间件，再进入协议端点或普通端点。
- **操作管道**：每个操作调用都经过内核管道的固定阶段，认证、租户、授权、校验、幂等与事务都在这里完成，业务代码只写 `HandleAsync`。
- **能力包**：业务实现，按 Tier 分层。
- **XiHan.Framework**：以 NuGet 包引用，提供内核、协议与 Provider。框架自身的概念见[框架文档](https://framework.docs.xihanfun.com/concepts/)。
- **数据与中间件**：只有数据库是必需的；Redis、消息代理、对象存储与 Qdrant 配了才连。

## 能力包分层

<ArchTierDiagram />

能力包分四层，只能向下依赖、同层不互相引用；跨包协作经 `Contracts` 里的接口（如 `IWorkbenchWidgetProvider`、`IRealtimePush`）与消息主题。层级由 `XiHan.BasicApp.Architecture.Tests` 的 `TierDependencyTests` 守护。Tier 3 由 `BasicApp:Modules:<名>:Enabled` 开关，关掉后它的装配、页面、权限码与种子一起消失，见[配置参考](./configuration)。

| 包 | Tier | 主要内容 |
| --- | --- | --- |
| `Contracts` | 0 | 实体基类与审计协议、分页 / 批量结果、权限描述、页面登记、跨包接口、消息主题、种子号段 |
| `Runtime` | 0 | SqlSugar 接线、`TenantScopedQuery`、操作人、数据保护、表结构升级器、种子执行器、维护模式、缓存失效 |
| `Identity` | 1 | 登录（密码、验证码、通行密钥、第三方、双因素）、令牌与会话、锁屏、用户管理、在线用户、外部主体、个人中心、模仿登录、开放接口凭证 |
| `Tenancy` | 1 | 租户开通、独立库、套餐与配额、成员与所有权转移、我的订阅、切换租户 |
| `Organization` | 1 | 部门（闭包表）、岗位、部门成员 |
| `Access` | 1 | 角色与授权、Deny、继承、委托与授权申请、数据范围、字段安全、权限条件、访问策略、约束规则、二次验证规则、子账号、菜单 |
| `Settings` | 2 | 参数配置、字典、业务编号、站点设置 |
| `Files` | 2 | 存储配置、文件与副本、秒传、分片上传、签名地址、导出中心、导入任务与历史 |
| `Notification` | 2 | 通知公告、收件箱、消息模板、邮件与短信、群机器人、Telegram 机器人 |
| `Auditing` | 2 | 访问、操作、登录、异常、数据变更、权限变更、条件命中、开放接口与出站调用日志，链路追踪，写入队列与保留清理 |
| `Maintenance` | 2 | 任务调度、缓存管理、服务监控、版本管理与升级记录 |
| `OpenPlatform` | 2 | 签名开放接口、OAuth 2.0 / OIDC 服务端、OAuth 应用与授权同意、出站 Webhook 订阅与投递、入站 Webhook |
| `Realtime` | 2 | 通知 Hub、连接与在线状态、按受众推送 |
| `Workbench` | 3 | 工作台小组件汇总（各包登记的指标、图表与列表） |
| `Workflow` | 3 | 流程定义与实例、审批中心、审批业务接入 |
| `Forms` | 3 | 表单模板与发布版本、流程单据、字段权限与服务端校验 |
| `Printing` | 3 | 打印模板（平台全局与租户）、按编码解析、打印数据源目录 |
| `Reporting` | 3 | 报表定义与发布版本、报表中心、数据大屏、数据集按查看人取数 |
| `CodeGeneration` | 3 | 数据源、表结构导入、模板、代码生成、零代码只读运行时 |
| `Chat` | 3 | 单聊、群聊、部门群与助手会话、语音视频通话、聊天 Hub、聊天审计、保留清理 |
| `AI` | 3 | AI 提供商、提示词、知识库、助手 |
| `Plugins` | 3 | 进程外插件包的核对、安装、授予、升级、回滚与卸载 |

## 一次请求的路径

以浏览器调用 `POST /api/users:list` 为例：

1. Nginx（或开发服务器）把 `/api` 同源转给宿主的 `9710` 端口。
2. ASP.NET Core 前置中间件：还原转发头 → 写安全响应头 → 跨域 → 维护模式（别的节点正在升级共享库时返回 503）→ 开放接口的请求体留底，然后交给内核（`UseXiHan()`）。
3. 内核按操作 ID 找到操作，依次执行管道阶段；BasicApp 在各阶段贡献的中间件如下（启动日志会打印完整清单）：

| 阶段 | BasicApp 贡献的中间件 |
| --- | --- |
| Observe | 访问日志（`AuditLogMiddleware`） |
| Authenticate | 会话门禁（`SessionGateMiddleware`）、开放接口验签（`RequestSigningMiddleware`） |
| Tenant | 访问策略（`AccessPolicyMiddleware`）、租户库结构门禁（`TenantSchemaGateMiddleware`） |
| Authorize | 开放接口凭证限流、权限条件（`PermissionConditionMiddleware`）、二次验证规则（`StepUpRuleMiddleware`） |
| Transaction | 操作人与审计字段、缓存失效、实时推送派发等，最后由框架开启工作单元 |
| Handle | 字段安全（`FieldSecurityMiddleware`） |

4. 操作的 `HandleAsync` 返回 `Result<TResponse>`：成功是 200（`create` 是 201）加响应 DTO；失败是 `application/problem+json`，带 `code`、`detail`、`traceId` 与字段级 `errors`。

每个阶段做什么、出错时返回什么，见[请求生命周期](./backend/request-lifecycle)。

## 技术栈

### 后端

| 项 | 选型 |
| --- | --- |
| 运行时 | .NET 10（`net10.0`；警告即错误、Nullable、代码风格在构建期执行） |
| 框架 | XiHan.Framework（Full Profile，NuGet 包；联调时以源码引用锁定提交） |
| 数据 | SqlSugar（框架 `Persistence.SqlSugar`），PostgreSQL 为缺省库 |
| 认证 | 框架 `Security.Jwt` 校验 HS256；签发、刷新与会话由 Identity 负责 |
| 实时 | ASP.NET Core SignalR（`/hubs/notification`、`/hubs/chat`），多实例经 Redis 背板 |
| 邮件与模板 | MailKit、Scriban |
| 接口文档 | 框架 OpenAPI 生成器 + Scalar |
| 测试 | xUnit（Microsoft.Testing.Platform）、TestServer + SQLite / PostgreSQL / MySQL / SQL Server |

### 前端

| 项 | 选型 |
| --- | --- |
| 基础 | Vue、Vite、TypeScript、Pinia、Vue Router（缺省 hash 模式）、vue-i18n |
| UI | XiHan.UI（`@xihan-ui/vue`、`headless`、`core`、`styles`、`tokens`、`icons` 等）、Tailwind CSS；组件文档见 [XiHan.UI](https://ui.docs.xihanfun.com) |
| 设计器 | 流程、表单、打印与报表设计器（Web Components） |
| 契约 | `scripts/gen-contracts.mjs` 生成 `packages/contracts/*` |
| 实时 | `@microsoft/signalr` |
| 时间 | dayjs（utc + timezone，按应用时区显示） |
| 工具链 | oxlint + ESLint + Stylelint、Vitest + jsdom、Playwright；Node.js 24+、pnpm 11+，没有锁文件 |

## 下一步

- 先按[快速开始](./getting-started)在本机运行，再读[目录结构](./project-structure)。
- 后端从[架构总览](./backend/introduction)与[开发流程](./backend/development)开始，前端从[前端简介](./frontend/introduction)开始。
- 想知道为什么这样设计，读[设计取舍](./why)。
