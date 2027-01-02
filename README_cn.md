<div align="center">

<img src="./assets/banner_cn.png" alt="XiHan.BasicApp，基于 .NET + Vue 的超高颜值通用中后台开发框架，开箱即用" />

<h3>超高颜值通用中后台开发框架，开箱即用，AI 时代的不二之选</h3>

<p>
  <a href="https://github.com/XiHanFun/XiHan.BasicApp/actions/workflows/ci.yml"><img alt="CI" src="https://img.shields.io/github/actions/workflow/status/XiHanFun/XiHan.BasicApp/ci.yml?branch=dev&style=flat-square&label=CI" /></a>
  <a href="https://github.com/XiHanFun/XiHan.BasicApp/releases"><img alt="Release" src="https://img.shields.io/github/v/release/XiHanFun/XiHan.BasicApp?style=flat-square&logo=github&label=Release&color=1f6feb" /></a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white" />
  <img alt="Vue" src="https://img.shields.io/badge/Vue-4FC08D?style=flat-square&logo=vuedotjs&logoColor=white" />
  <a href="./LICENSE"><img alt="MIT License" src="https://img.shields.io/github/license/XiHanFun/XiHan.BasicApp?style=flat-square&color=green" /></a>
  <a href="https://github.com/XiHanFun/XiHan.BasicApp/stargazers"><img alt="GitHub Stars" src="https://img.shields.io/github/stars/XiHanFun/XiHan.BasicApp?style=flat-square&logo=github&label=Stars&color=1f6feb" /></a>
  <a href="https://gitee.com/XiHanFun/XiHan.BasicApp"><img alt="Gitee Stars" src="https://gitee.com/XiHanFun/XiHan.BasicApp/badge/star.svg" /></a>
  <a href="https://gitcode.com/XiHanFun/XiHan.BasicApp"><img alt="GitCode Stars" src="https://gitcode.com/XiHanFun/XiHan.BasicApp/star/badge.svg" /></a>
</p>

<p>
  <a href="https://basicapp.docs.xihanfun.com"><b>文档</b></a> ·
  <a href="https://basicapp.xihanfun.com"><b>在线演示</b></a> ·
  <a href="#快速开始"><b>快速开始</b></a> ·
  <a href="#功能清单"><b>功能清单</b></a> ·
  <a href="https://basicapp.docs.xihanfun.com/changelog"><b>更新日志</b></a>
</p>

<p><a href="./README.md">English</a> | <b>简体中文</b></p>

</div>

XiHan.BasicApp 基于 .NET + Vue，内置多租户（共享库/独立库）、RBAC + ABAC 权限（按钮、数据范围、字段级）、工作流审批、表单/报表/打印设计器、代码生成、聊天与音视频通话、AI 助手、插件、OAuth2/OIDC，支持 PostgreSQL/MySQL/SQL Server，一套接口同时提供 HTTP、gRPC、MCP。完美适配大、中、小全类型项目的快速开发。属曦寒懿（XiHanFun）开源生态的基础应用。

## 预览

<table>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/theme-light-dark.png"><img src="./assets/preview/theme-light-dark.png" alt="亮 / 暗双主题" /></a><br/><b>亮 / 暗双主题</b></td>
    <td align="center" width="33%"><a href="./assets/preview/theme-colors.png"><img src="./assets/preview/theme-colors.png" alt="动态配色" /></a><br/><b>动态配色</b></td>
    <td align="center" width="33%"><a href="./assets/preview/preference-center.png"><img src="./assets/preview/preference-center.png" alt="偏好中心" /></a><br/><b>偏好中心</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/dashboard.png"><img src="./assets/preview/dashboard.png" alt="工作台" /></a><br/><b>工作台</b></td>
    <td align="center" width="33%"><a href="./assets/preview/schema-list.png"><img src="./assets/preview/schema-list.png" alt="Schema 列表页" /></a><br/><b>Schema 列表页</b></td>
    <td align="center" width="33%"><a href="./assets/preview/command-palette.png"><img src="./assets/preview/command-palette.png" alt="命令面板" /></a><br/><b>命令面板</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/control-center.png"><img src="./assets/preview/control-center.png" alt="多租户控制中心" /></a><br/><b>多租户控制中心</b></td>
    <td align="center" width="33%"><a href="./assets/preview/role-permissions.png"><img src="./assets/preview/role-permissions.png" alt="角色授权" /></a><br/><b>角色授权</b></td>
    <td align="center" width="33%"><a href="./assets/preview/chat.png"><img src="./assets/preview/chat.png" alt="在线聊天" /></a><br/><b>在线聊天</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/workflow-designer.png"><img src="./assets/preview/workflow-designer.png" alt="流程设计器" /></a><br/><b>流程设计器</b></td>
    <td align="center" width="33%"><a href="./assets/preview/form-designer.png"><img src="./assets/preview/form-designer.png" alt="表单设计器" /></a><br/><b>表单设计器</b></td>
    <td align="center" width="33%"><a href="./assets/preview/print-designer.png"><img src="./assets/preview/print-designer.png" alt="打印设计器" /></a><br/><b>打印设计器</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/report-designer.png"><img src="./assets/preview/report-designer.png" alt="报表设计器" /></a><br/><b>报表设计器</b></td>
    <td align="center" width="33%"><a href="./assets/preview/data-screen.png"><img src="./assets/preview/data-screen.png" alt="数据大屏" /></a><br/><b>数据大屏</b></td>
    <td align="center" width="33%"><a href="./assets/preview/code-generation.png"><img src="./assets/preview/code-generation.png" alt="代码生成" /></a><br/><b>代码生成</b></td>
  </tr>
</table>

更多截图见[功能预览](https://basicapp.docs.xihanfun.com/start/features)。

## 特性

| 领域 | 能力 |
| --- | --- |
| 交互体验 | 亮暗双主题、Material You 动态配色、偏好云同步、Schema 驱动列表页、命令面板、应用内分屏、小屏适配、10 种语言 |
| 权限与安全 | 服务端权限快照、字段级脱敏、角色继承与职责分离、限时委托、受控模拟登录、OAuth2 / OIDC 服务端 |
| 多租户 | 字段或独立数据库隔离、套餐门控与配额、平台代运维 |
| 审计与运维 | 访问、操作、登录、异常、数据与权限变更日志，TraceId 全链路、字段级变更留痕、发件箱可靠投递、异步导出 |
| 可选模块 | 工作台、工作流与表单、打印与报表设计器、数据大屏、代码生成、在线聊天、AI 知识库、插件，均可整块卸载 |
| 工程底座 | 业务接口即操作，一份契约同时服务 HTTP、gRPC 与 MCP，前端调用由契约生成；菜单、路由与权限码单一真源，结构性测试约束架构 |

## 功能清单

按系统菜单分组，实际看到的菜单取决于账号的权限与租户的套餐。工作台、工作流、表单、打印、报表、代码生成、聊天、AI 与插件是可选模块，可在配置里整块关闭。

### 工作台与消息

| 功能 | 说明 |
| --- | --- |
| 工作台 | 登录后的首页，由小组件拼成，每个人可自行增减、排序、调宽度，展示今日统计、图表与列表 |
| 我的消息 | 个人站内信收件箱，支持标记已读、确认与跳转到业务页面 |
| 通知公告 | 向全员、角色、部门或指定用户发布，可走站内信、邮件、短信与机器人，支持要求确认、登录弹窗与催办未读 |
| 消息模板 | 维护邮件、短信、站内通知与机器人的模板，支持多语言，租户可用自己的模板覆盖平台的 |
| 邮件短信 | 查看每条邮件与短信的发送状态、重试次数与失败原因，可重发 |
| 在线聊天 | 单聊、群聊、部门群与 AI 助手会话，支持图片、文件、语音、转发与撤回，可语音、视频通话与共享屏幕 |
| 聊天审计 | 查询消息、通话记录、附件与会话成员 |

### 流程中心

| 功能 | 说明 |
| --- | --- |
| 发起中心 | 列出当前用户可发起的流程，填写表单后提交 |
| 审批中心 | 待我审批、我已审批、我发起的、抄送我的，支持同意、驳回、退回、转办、加签、减签、催办与代理 |
| 流程定义 | 拖拽设计流程，支持会签、依次审批、条件分支、并行与超时处理，可推演、发布与管理版本 |
| 流程实例 | 跟踪流程的运行状态与故障原因，可重试、挂起、改派与终止 |
| 表单模板 | 拖拽设计表单，支持校验、联动、子表与附件，绑定流程后即可填写提交 |
| 审批效率 | 按时间范围统计发起与完成数量，以及各节点、各审批人的用时 |

### AI 中心

| 功能 | 说明 |
| --- | --- |
| AI 提供商 | 接入兼容 OpenAI 协议的模型，维护地址、密钥、聊天模型与嵌入模型，可测试连接 |
| AI 助手 | 为助手选择模型、提示词、知识库与可用工具，查询系统数据时以提问人的身份执行 |
| AI 提示词 | 维护助手使用的系统提示词 |
| AI 知识库 | 录入文本文档并建立向量索引，供助手检索后回答，可在页面上试检索 |
| MCP 服务 | 接入外部 MCP 服务，工具逐个放行后供助手调用 |

### 集成中心

| 功能 | 说明 |
| --- | --- |
| 邮件配置 | 配置 SMTP 服务器与发件人 |
| 短信配置 | 配置阿里云、腾讯云短信的密钥、签名与模板映射 |
| 机器人配置 | 接入钉钉、飞书、企业微信的群机器人 |
| Telegram 机器人 | 管理机器人的令牌、管理员、广播群与命令白名单 |
| Telegram 群绑定 | 用绑定码把群与客户对应起来，群内命令据此识别是哪个客户 |
| Telegram 中转 | 按规则在两个群之间转发消息，并把回复带回原群 |
| 应用管理 | 作为 OAuth 2.0 / OIDC 服务端，供其他系统单点登录，管理接入的应用与签名密钥 |
| API 凭证 | 管理签名接口的调用凭证，可启停与设置调用额度 |
| 入站 Webhook | 查看第三方回调的原文、验签结果与失败原因，可重放 |
| Webhook 订阅 | 选择要推送的系统事件与接收地址，推送内容带签名 |
| Webhook 投递 | 查看每次推送的响应与失败原因，可重推 |
| 开放接口日志 | 记录外部系统通过签名接口发起的调用，含验签失败的原因 |

### 租户管理

| 功能 | 说明 |
| --- | --- |
| 租户列表 | 开通租户并初始化管理员，设置套餐、到期时间、席位与存储上限，可选共享库或独立库 |
| 套餐管理 | 设置每个套餐放行的权限、席位、存储与展示价格 |
| 我的订阅 | 租户查看当前套餐、到期时间、席位与存储用量 |

### 系统权限

| 功能 | 说明 |
| --- | --- |
| 部门管理 | 以树形结构维护公司、部门、小组等组织，设置负责人与成员，用于数据范围与审批选人 |
| 岗位管理 | 维护岗位，用于用户任职与审批选人 |
| 用户管理 | 维护账号，分配角色、部门与岗位，支持权限直授、数据范围、重置密码、锁定、批量导入与模仿登录 |
| 子账号 | 外部主体的主账号为同事开设账号，权限不超过主账号 |
| 外部主体 | 登记客户、供应商等外部公司，并为其挂接登录账号 |
| 角色管理 | 分配权限、成员与数据范围，支持角色继承、拒绝授权与生效时间 |
| 权限目录 | 查看系统的全部权限码，以及各自适用于平台还是租户 |
| 授权申请 | 申请角色或权限并走审批，也可把自己的权限限时委托给他人 |
| 访问策略 | 按 IP、归属地、时间、角色等条件拒绝、放行或限流请求，可先只记录不拦截 |
| 约束规则 | 静态与动态职责分离、权限互斥、成员数量限制与角色指派条件 |
| 字段安全 | 按角色、用户或部门把字段设为只读、脱敏或隐藏 |
| 菜单管理 | 调整菜单的目录、标题、图标、排序与启停，可添加外链与内嵌页面 |
| 二次验证规则 | 指定哪些操作执行前需要重新验证身份 |

### 系统设置

| 功能 | 说明 |
| --- | --- |
| 参数配置 | 维护系统参数，保存后立即生效，敏感值加密存储，部分参数可由租户覆盖 |
| 字典管理 | 维护下拉选项等分类数据，字典项支持上下级与启停 |
| 业务编号 | 配置单据号的前缀、日期格式、流水位数与重置周期，可查看发号记录 |
| 站点设置 | 设置系统名、Logo、登录页文案、版权与备案号，租户可设置自己的品牌 |

### 系统服务与监控

| 功能 | 说明 |
| --- | --- |
| 任务调度 | 启停、立即执行定时任务，修改执行计划，查看执行日志，可新建 HTTP 调用任务 |
| 缓存管理 | 按命名空间查看、修改与删除缓存 |
| 版本管理 | 查看平台库与租户库的结构版本和升级状态，可预览变更、重试升级 |
| 升级记录 | 查看每次表结构升级执行的脚本、耗时与结果 |
| 插件管理 | 安装、启停、升级与卸载插件，安装前核对签名并批准插件申请的授权 |
| 服务监控 | 查看 CPU、内存、磁盘与网络，以及数据库、Redis、文件存储等依赖的健康状态 |
| 在线用户 | 查看登录会话的设备、IP 与登录地点，可强制下线 |

### 系统日志

| 功能 | 说明 |
| --- | --- |
| 登录日志 | 记录登录、退出与令牌刷新，含失败的尝试 |
| 访问日志 | 记录每次接口调用，含被拒绝的请求 |
| 操作日志 | 记录新增、修改、删除等需要审计的操作 |
| 异常日志 | 记录程序异常与堆栈 |
| 变更日志 | 记录数据的新增、修改与删除，可对比字段变更前后的值 |
| 权限日志 | 记录角色、用户与套餐的授权变化 |
| 条件命中日志 | 记录访问策略与权限条件的命中情况 |
| 出站调用日志 | 记录系统调用外部接口的地址、状态码、耗时与正文摘要 |
| 链路追踪 | 按追踪 ID、用户、会话或客户端地址，把各类日志按时间串在一起查看 |

### 文件与打印

| 功能 | 说明 |
| --- | --- |
| 文件管理 | 上传、预览、下载、归档与删除文件，支持秒传、分片上传与断点续传，上传时核对类型、内容与大小 |
| 存储配置 | 配置本地目录、AWS S3、MinIO、阿里云 OSS、腾讯云 COS，可切换默认存储 |
| 导出中心 | 查看后台导出任务，下载生成的 CSV 与 Excel 文件 |
| 打印模板 | 拖拽设计单据、标签与条码，可用浏览器打印，或经本地客户端直接出纸 |

### 报表与开发

| 功能 | 说明 |
| --- | --- |
| 报表设计 | 拖拽设计明细表、分组报表、交叉表与看板，支持预览、发布与恢复历史版本 |
| 报表中心 | 按分类查看已发布的报表，可导出 Excel |
| 数据大屏 | 全屏展示已发布的看板，按设定的间隔自动刷新 |
| 代码生成 | 导入数据表，生成后端接口、权限码、菜单、多语言文案与前端页面，可预览、下载或直接写入项目 |

### 通用能力

| 功能 | 说明 |
| --- | --- |
| 登录方式 | 密码、邮箱与短信验证码、通行密钥，以及微信、企业微信、钉钉、飞书、QQ、GitHub、Gitee、GitLab、Google、Microsoft 登录，可开放自助注册 |
| 账号安全 | 双因素认证（认证器、邮箱、短信与恢复码）、可信设备、图形验证码、密码规则、连错锁定、登录 IP 白名单、锁屏与异地登录提醒 |
| 个人中心 | 个人资料、安全设置、登录设备、账号绑定、通知偏好、我的租户与开放接口凭证 |
| 导入导出 | 列表数据批量导入，失败行可下载改正后再导入；大数据量在后台导出 |
| 偏好设置 | 主题色、亮暗模式、布局、圆角、疏密与字号，随账号同步到其他设备 |
| 多语言 | 界面、菜单、报错与通知均有 10 种语言 |
| 实时推送 | 通知、强制下线与任务进度即时送达已打开的页面，上传、导出等进度显示在顶部的灵动岛 |
| 接口文档 | 自动生成 OpenAPI 文档，可在线查看每个接口的参数、响应与所需权限 |
| 部署与升级 | 支持 Docker 部署与多实例运行，表结构在启动时自动升级 |

各项功能的用法见[文档站](https://basicapp.docs.xihanfun.com)。

## 架构

前后端各分应用层、内核层与底座层，横向对齐：应用层放页面与宿主，内核层放平台能力，底座层是自研的 XiHan.UI 与 XiHan.Framework。后端由能力包组成，按 Tier 只能向下依赖；前端的请求、类型与权限码由后端导出的契约生成，菜单与路由由后端登记的页面下发。

<p align="center"><a href="./assets/architecture_cn.png"><img src="./assets/architecture_cn.png" alt="XiHan.BasicApp 架构" /></a></p>

| 层 | 前端 | 后端 |
| --- | --- | --- |
| 应用层 | 页面与入口 | 启动入口与可选模块 |
| 内核层 | 布局、路由、请求与状态 | 身份、权限、租户、审计与消息 |
| 底座层 | [XiHan.UI](https://github.com/XiHanFun/XiHan.UI) | [XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework) |

各能力包的职责与依赖规则见[系统概述](https://basicapp.docs.xihanfun.com/start/concepts)。

## 技术栈

### 前端技术

| 领域 | 技术 |
| --- | --- |
| 核心框架 | Vue、TypeScript、Vite |
| 组件与样式 | [XiHan.UI](https://github.com/XiHanFun/XiHan.UI)、Tailwind CSS、Iconify 图标 |
| 状态、路由与多语言 | Pinia、Vue Router、Vue I18n |
| 接口与实时通信 | 由 OpenAPI 契约生成的请求客户端、SignalR |
| 可视化设计器 | 自研的流程、表单、报表与打印设计器 |
| 内容编辑 | Tiptap（富文本）、md-editor-v3（Markdown）、Monaco Editor（代码） |
| 工程与测试 | pnpm、ESLint、Oxlint、Stylelint、Vitest、Playwright |

### 后端技术

| 领域 | 技术 |
| --- | --- |
| 核心框架 | .NET 10、ASP.NET Core、[XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework) |
| 数据访问 | SqlSugar，支持 PostgreSQL、MySQL、SQL Server |
| 接口协议 | HTTP、gRPC、MCP，以及 OpenAPI 契约与 Scalar 接口文档 |
| 认证与安全 | JWT、OAuth 2.0 / OIDC、WebAuthn 通行密钥、TOTP 双因素 |
| 缓存与消息 | 缺省不依赖外部组件，可接 Redis 与 RabbitMQ，事件经事务发件箱投递 |
| 实时通信 | SignalR，多实例时用 Redis 同步 |
| 任务调度 | XiHan.Framework 内置调度，支持 Cron 与固定间隔，多实例下同一次触发只执行一次 |
| 文件存储 | 本地目录、AWS S3、MinIO、阿里云 OSS、腾讯云 COS |
| AI | 兼容 OpenAI 协议的模型、MCP 客户端、Qdrant 向量库 |
| 模板与邮件 | Scriban、MailKit |
| 配置与监控 | 健康检查，可接 Nacos 配置中心与 OpenTelemetry |
| 测试 | xUnit |

## 快速开始

先克隆仓库，再选一种方式启动：要改代码、调试，用 Visual Studio 或 VS Code；只想跑起来看效果，用 Docker，不用装 .NET 与 Node.js。

```bash
git clone https://github.com/XiHanFun/XiHan.BasicApp.git
cd XiHan.BasicApp
```

### 用 Visual Studio / VS Code 启动

需要 .NET 10 SDK、Node.js 24+、pnpm 11+、PostgreSQL 14+。后端以 NuGet 包引用 [XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework)，克隆下来即可构建。

**1. 配置数据库**

打开 `backend/src/XiHan.BasicApp.Host/appsettings.Development.json`，在 `Bindings` 里把 `db` 改成自己的 PostgreSQL 连接；没有 Redis 就删掉 `cache` 与 `queue` 两段。数据库不用先建，首次启动会自动建库、建表并写入初始数据。

**2. 启动后端**（二选一）

- **Visual Studio**：打开 `backend/XiHan.BasicApp.slnx`，把 `XiHan.BasicApp.Host` 设为启动项目，启动配置选 `Development`，按 F5。
- **VS Code**：打开仓库根目录，在终端执行：

  ```bash
  dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development
  ```

**3. 启动前端**

用 VS Code 打开仓库根目录，后端保持运行，另开一个终端执行：

```bash
cd frontend
pnpm install --no-frozen-lockfile
pnpm dev
```

**4. 登录**

打开 `http://localhost:9100`，租户留空，账号 `superadmin`，密码 `SuperAdmin@123`。后端接口位于 `http://localhost:9710`，接口文档位于 `http://localhost:9710/scalar`。

每一步的预期结果与常见报错见[快速上手](https://basicapp.docs.xihanfun.com/start/quick-start)，工程结构与命令见[后端](./backend/README.md)、[前端](./frontend/README.md)工程说明。

### 用 Docker 启动

需要 Docker 与 Docker Compose，PostgreSQL 会一起启动，不用另外准备。

```bash
cp .env.example .env
docker compose up -d --build
```

启动时先执行表结构升级与种子，再启动后端。完成后打开 `http://localhost:8080`，租户留空，账号 `superadmin`，密码是 `.env` 里的 `SUPERADMIN_PASSWORD`（缺省 `SuperAdmin@123`），首次登录后立即修改。后端接口位于 `http://localhost:9710`。

用于正式部署时，先把 `.env` 里的密码与密钥都换成随机值，其余见 [Docker Compose](https://basicapp.docs.xihanfun.com/engineering/docker) 与[部署](https://basicapp.docs.xihanfun.com/engineering/deploy)。

## 生态

| 项目 | 说明 |
| --- | --- |
| [XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework) | 基于 .NET 的微内核开发框架 |
| [XiHan.UI](https://github.com/XiHanFun/XiHan.UI) | 框架无关的 Headless UI 组件库 |

## 文档

| 去处 | 内容 |
| --- | --- |
| [文档站](https://basicapp.docs.xihanfun.com) | 指南与专题文档 |
| [在线演示](https://basicapp.xihanfun.com) | 在线体验 |
| [后端工程说明](./backend/README.md) | 能力包分层、工程清单与本地开发 |
| [前端工程说明](./frontend/README.md) | 技术栈、目录结构与本地开发 |
| [更新日志](https://basicapp.docs.xihanfun.com/changelog) | 版本变更与升级须知 |

AI 问答：[Zread](https://zread.ai/XiHanFun/XiHan.BasicApp) · [DeepWiki](https://deepwiki.com/XiHanFun/XiHan.BasicApp)

## 参与

欢迎提交 [Issue](https://github.com/XiHanFun/XiHan.BasicApp/issues) 与 Pull Request，规范见[贡献指南](https://docs.xihanfun.com/cosmos/contributing)。交流：QQ 群 [749791256](https://qm.qq.com/q/VS40ld0zKs)。支持项目：[赞助页](https://docs.xihanfun.com/cosmos/sponsor)。

## 许可证

[MIT](./LICENSE) © 2021-Present XiHanFun and contributors。XiHan.BasicApp 的 Logo、名称、界面视觉设计与原创视觉表达归作者所有。
