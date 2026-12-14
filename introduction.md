来源：https://basicapp.docs.xihanfun.com/introduction

# 应用简介

XiHan.BasicApp 是曦寒生态的多租户中后台应用：后端基于 XiHan.Framework，按「能力包 + 操作契约」组织；前端基于 XiHan.UI，接口层由后端导出的契约生成。本页说明它是什么、适合谁、有哪些核心约定，以及从哪里开始读。

<StartPositioningDiagram />

## 它是什么

它有两个用途：

- **新项目的起点**：中后台的通用部分已经做完——多租户与套餐、身份与会话、RBAC 及其收窄规则、数据范围与字段安全、组织机构、参数与字典、文件、通知、审计日志、任务调度、开放平台与实时推送；另有工作台、流程与审批、表单、打印模板、报表与数据大屏、代码生成、在线聊天、AI 与插件几个可选模块，按配置开关。逐项见[功能清单](./features)。
- **XiHan.Framework 的参考应用**：只用框架的一等概念（`IFeature` 能力包、`[Operation]` 操作、管道阶段中间件、Provider、消息目录），不另建 Controller、约定扫描、拦截器一类平行机制。想看框架的写法在真实业务里长什么样，这里是完整的样本。

什么是中后台、多租户、前后端分离，见[概念](./concepts/)。

## 适合谁

| 适合 | 不太适合 |
| --- | --- |
| 要做多租户 SaaS 或企业内部管理系统，需要细粒度权限、数据隔离与审计 | 只要几张表的简单后台，不想维护 PostgreSQL 与一套权限模型 |
| 技术栈是 .NET 与 Vue，愿意让后端做契约真源、前端从契约生成 | 主技术栈要用 EF Core、React 或别的组件库（本仓库不提供这些替代） |
| 希望一份接口同时给前端、内部服务（gRPC）与 AI 工具（MCP）用 | 一开始就要按服务拆分部署：宿主是一个进程，靠多实例横向扩展，见[集群部署](./deployment/cluster) |
| 接受显式登记与架构测试的约束，换取装配可读、边界清楚 | 依赖 Native AOT 或要求极简依赖的运行环境 |

与同类后台的逐个对比见[为什么是曦寒](./why-xihan)，取舍的理由与代价见[设计取舍](./why)。

## 核心约定

| 方面 | 约定 |
| --- | --- |
| 接口 | 一个方法一个 `[Operation("<资源>.<动词>")]`，HTTP 路由由操作 ID 推导，前缀 `/api`；不写 Controller |
| 响应 | 成功即响应 DTO，不加信封；失败是 RFC 9457 `application/problem+json`，按 `code` 分支 |
| 协议 | 同一份操作按 `Expose` 发布到 HTTP、gRPC（内部调用）与 MCP（AI 工具） |
| 主键与租户 | 主键是 UUID v7；租户 ID 是字符串；平台库实体不实现 `IMultiTenant`，租户库实体可随租户分库；租户只从令牌解析 |
| 权限码 | `<包>.<资源>.<动作>` 点分三段，资源段等于操作 ID 的资源段；前端按钮直接用操作的权限码 |
| 前端接口层 | 由 `openapi.json` 生成类型、操作客户端、权限码与枚举，不手写 URL |
| 菜单 | 后端页面登记下发路由与组件路径，前端按路径加载页面 |
| 表结构 | ORM 按实体建表补列，ORM 做不了的改动写进按库类型分目录的升级脚本，版本台账记每一步，启动时自动升级 |

每条约定的来龙去脉在[后端架构总览](./backend/introduction)与[接口对接指南](./api-guide)里。

## 技术栈

| 区域 | 技术 |
| --- | --- |
| 后端 | .NET 10、XiHan.Framework、SqlSugar、PostgreSQL（缺省）、JWT（HS256）、ASP.NET Core SignalR、MailKit、Scriban |
| 协议 | HTTP（OpenAPI 3.1 + Scalar）、gRPC（内部服务调用）、MCP |
| 前端 | Vue、Vite、TypeScript、Pinia、Vue Router、vue-i18n（10 种区域）、Tailwind CSS、XiHan.UI |
| 设计器 | 流程（`@xihan-flow/*`）、表单（`@xihan-form/*`）、打印（`@xihan-print/*`）、报表（`@xihan-report/*`） |
| 测试 | xUnit（Microsoft.Testing.Platform）、Vitest、Playwright |

依赖版本以 `backend/Directory.Packages.props`、`backend/props/framework.props` 与 `frontend/package.json` 为准。

## 与框架和 UI 的分工

框架只提供通用能力与 Provider：令牌校验、策略判定、仓储与工作单元、租户目录、授予存储、操作审计、调度、工作流引擎、对象存储与本地化。BasicApp 在其上实现业务：签发令牌与会话、角色与授权规则、租户开通、菜单、日志查询、通知渠道等。框架没有、或明显属于应用的能力（SignalR Hub、OAuth 服务端、模板渲染、第三方登录）都是 BasicApp 自己的能力包。

前端的组件与样式全部来自 XiHan.UI，组件缺陷回组件库修，BasicApp 不复制或局部修补组件。框架与组件库自身的概念（操作管道、依赖注入、设计令牌等）分别见[框架文档](https://framework.docs.xihanfun.com/concepts/)与[组件库文档](https://ui.docs.xihanfun.com)。

后端以 NuGet 包引用框架，克隆本仓库即可构建；要连框架源码调试见[框架引用](./dev-environment#框架引用)。

## 从哪里开始读

先按[快速开始](./getting-started)在本机跑起来，再按目标选一条路线：

| 路线 | 适合 | 内容 |
| --- | --- | --- |
| [新手路线](./guide/beginner) | 第一次接触本项目 | 跑起来、认识目录与概念、动手加第一个业务功能 |
| [大型项目路线](./guide/large-project) | 要拿它承载规模较大的系统 | 模块划分、多租户与数据隔离、性能与集群 |
| [二次开发路线](./guide/customization) | 要在它上面定制 | 加能力包、加列表页、改主题、换数据库与存储、接设计器 |
| [概念](./concepts/) | 对某个基础概念不熟 | 前后端分离、多租户、访问控制、认证、实时通信与部署运维 |

其他常用入口：

| 目标 | 文档 |
| --- | --- |
| 建立全局认识 | [系统概述](./overview) → [目录结构](./project-structure) → [后端架构总览](./backend/introduction) |
| 新增操作或页面 | [后端开发流程](./backend/development) · [前端开发流程](./frontend/development) |
| 对接接口 | [接口对接指南](./api-guide) |
| 查阅配置项 | [配置参考](./configuration) |
| 部署与升级 | [部署](./deployment) · [首次初始化与表结构升级](./deployment/initialization) |
| 版本变化 | [更新日志](./changelog) |
