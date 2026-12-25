来源：https://basicapp.docs.xihanfun.com/frontend/introduction

# 框架简介

BasicApp 的前端是一套契约驱动的 Vue 管理端：壳层与通用能力在 `frontend/packages`，业务页面按能力包放在 `frontend/src/modules`，接口、权限码与推送方法名从后端导出的契约生成，菜单与路由由后端下发。

本页讲这套前端的分层、为什么这样分、怎么启动，以及从哪里开始改。

## 这套前端在解决什么问题

中后台前端最常见的维护成本，往往不在界面本身，而在「前后端各写一份」：

- 接口路径、字段、枚举前后端各写一遍，后端改了前端不知道，上线后才报错；
- 权限码在后端判定一份、前端按钮再写一份，名字对不上时按钮该隐藏不隐藏；
- 菜单在数据库里一份、前端路由表里又一份，加一个页面要改两处；
- 列表页的搜索、表格、分页、导出、导入几十个页面各写一遍，细节各不相同。

BasicApp 的做法是让后端成为唯一真源，前端只消费它：

| 做法 | 前端拿到什么 | 由谁保证一致 |
| --- | --- | --- |
| 契约驱动 | `~/contracts` 里生成的调用函数、请求 / 响应类型、权限码表、枚举与推送方法名 | `pnpm contracts:check` 与 CI 的重新导出比对 |
| 后端下发菜单与路由 | `auth.permissions` 返回按权限裁剪的菜单树，前端装成动态路由 | 后端集成测试 `PageViewsTests` 双向核对页面登记与视图文件 |
| Schema 驱动列表页 | 一份字段定义派生搜索、列、导出与导入 | `SchemaPage` 一处实现 |
| 壳层与业务分离 | 布局、守卫、偏好、错误页在 `packages`，业务只写页面 | lint 禁止 `packages` 反向引用 `src` |

前后端分离与中后台的一般概念见[前后端分离开发](/concepts/frontend-backend-separation)与[中后台应用](/concepts/admin-console)；组件库的设计思路见 [XiHan.UI 文档](https://ui.docs.xihanfun.com/introduction)。

## 分层

<FeBaseLayersDiagram />

| 层 | 位置 | 放什么 | 不放什么 |
| --- | --- | --- | --- |
| 应用层 | `src`（别名 `@`） | 业务模块的页面、文案与 `setup.ts`；启动装配；少量静态路由 | 跨模块复用的组件与逻辑 |
| 壳层与通用能力 | `packages`（别名 `~`） | 布局、路由守卫、Pinia store、请求层、公共组件、文案与设计令牌桥 | 任何业务模块的页面，也不引用 `@/` |
| 契约层 | `packages/contracts` | 生成的契约文件与手写的 `paging.ts` | 手改的生成物 |
| 组件库 | `@xihan-ui/*` | 组件、令牌、皮肤与 Web Components | BasicApp 自己的业务组合 |

模块之间不互相引用；两个模块都要用的东西放进 `packages`。

### 这样分的取舍

| | 好处 | 代价 |
| --- | --- | --- |
| 契约生成 | 后端改字段、删接口、改权限码，前端在类型检查和门禁里立刻报错；调用不用手写路由 | 改接口要先在后端改、再导出与生成，不能只在前端「临时加个字段」 |
| 后端下发路由 | 菜单、权限与路由只在后端维护一处；运营能在菜单管理里改标题、图标、排序、显隐与目录 | 新页面要先有后端页面登记；前端单独跑起来时没有业务路由 |
| Schema 驱动列表页 | 几十个列表页行为一致，列设置、排序、条件预设、导出导入一次做好 | 表格之外的交互（看板、拖拽编排、设计器）不适合，要手写页面 |
| 壳层与业务分离 | 删掉一个可选模块目录不影响壳层；壳层升级不碰业务页面 | 壳层要用的接口经 `AppContextApis` 注入，多一层间接 |

怎么选：

- 管理类、以列表加编辑弹窗为主的页面，用 [SchemaPage](./schema-page)，只写字段定义和资源适配器；
- 看板、设计器、聊天这类交互页面，在模块的 `views/**/index.vue` 里手写，照样从 `~/contracts` 调接口、用 `permission` 门控按钮；
- 只给前端自己用、不需要权限门控的页面（个人中心、控制中心）放在 `src/router/routes.ts` 的静态路由里。

## 技术栈与运行环境

`frontend` 基于 Vue、Vite、TypeScript、Pinia、Vue Router、vue-i18n、Tailwind CSS 与 XiHan.UI。运行要求 Node.js 24+、pnpm 11+。

- 仓库不提交锁文件，依赖版本统一写在 `pnpm-workspace.yaml` 的 `catalog`，`package.json` 与 `packages/*/package.json` 一律写 `catalog:`；
- 模板里的 `Xh*` 组件由 `@xihan-ui/vue/resolver` 按需解析，应用自己的组件一律显式 `import`；
- 模板里以 `xh-` 开头的标签当自定义元素交给浏览器（设计器是 Web Components，见[设计器接入](./designers)）。

## 目录

```text
frontend/
├─ contracts/            后端导出的 openapi.json、realtime.json（入库）
├─ scripts/              gen-contracts 与门禁脚本
├─ e2e/                  Playwright 端到端用例
├─ packages/  (~)        壳层与通用能力，不得引用 @/
│  ├─ contracts/         生成的契约层 + 手写的分页适配 paging.ts
│  ├─ request/           运行时客户端：invoke、uploadForm、downloadEndpoint、ApiError
│  ├─ files/             上传到文件库（秒传、分片重试、中断续传）
│  ├─ router/            守卫、菜单 → 路由、核心路由、视图解析
│  ├─ stores/            会话、权限、偏好、标签栏、壳层扩展、应用上下文等 Pinia store
│  ├─ layouts/           壳层布局（侧栏、顶栏、标签栏、偏好设置、引导、欢迎页……）
│  ├─ components/        公共组件与 SchemaPage
│  ├─ composables/  hooks/  utils/  constants/  types/
│  ├─ design/            应用令牌、组件库令牌桥与全局样式
│  ├─ locales/           壳层各区域文案与组件库语言包映射
│  ├─ iconify/           离线图标集与图标选择器
│  ├─ designers/         设计器（Web Components）共用接线
│  ├─ printing/          打印：模板解析、数据源、浏览器打印与客户端直打
│  ├─ reporting/         报表：数据集目录、取数回调、查看器与导出
│  ├─ plugin-kit/        插件前端的构建工具（pnpm plugin:build）
│  ├─ plugin-runtime/    插件脚本页面的运行时
│  └─ views/_core/       认证、控制中心、个人中心、OAuth 同意页、关于页、内嵌页、403 / 404 / 500
└─ src/  (@)             应用层
   ├─ main.ts  App.vue  app/context.ts  app/languages.ts  router/routes.ts  styles/
   └─ modules/<包>/      views/**、locales/<区域>.ts（每个区域一份）、setup.ts
```

| 别名 | 指向 |
| --- | --- |
| `@` | `frontend/src` |
| `~` | `frontend/packages`（如 `~/contracts`、`~/components`、`~/request`、`~/stores`） |

## 模块

`src/modules/<包>` 与后端能力包对应，页面只放在这里。每个模块有 `setup.ts`、`locales/` 与 `views/`，目录名与视图路径都是 kebab-case（`pnpm modules:check` 守护）。

| 模块 | 页面 |
| --- | --- |
| `workbench` | 工作台 |
| `identity` | 用户管理、在线用户、API 凭证、外部主体 |
| `organization` | 部门管理、岗位管理 |
| `tenancy` | 租户列表、套餐管理、我的订阅 |
| `access` | 角色管理、菜单管理、权限目录、字段安全、授权申请、访问策略、约束规则、二次验证规则、子账号；授权申请的审批单据 |
| `settings` | 参数配置、字典管理、业务编号、站点设置 |
| `files` | 文件管理、存储配置、导出中心 |
| `notification` | 通知公告、邮件短信、消息模板、邮件 / 短信 / 机器人配置、Telegram 机器人与群绑定、我的消息 |
| `auditing` | 链路追踪；操作、登录、访问、异常、变更、权限、条件命中、出站调用、开放接口日志 |
| `maintenance` | 任务调度、缓存管理、服务监控、版本管理、升级记录 |
| `openplatform` | 应用管理（OAuth 应用）、入站 Webhook、Webhook 订阅、Webhook 投递 |
| `printing` | 打印模板 |
| `reporting` | 报表设计、报表中心、数据大屏 |
| `chat` | 在线聊天、聊天审计 |
| `workflow` | 发起中心、审批中心、流程定义、流程实例、审批效率 |
| `forms` | 表单模板 |
| `codegeneration` | 代码生成 |
| `ai` | AI 助手、提示词、知识库、提供商 |
| `plugins` | 插件管理 |

`workbench`、`printing`、`reporting`、`chat`、`workflow`、`forms`、`codegeneration`、`ai`、`plugins` 是可选模块：后端 `BasicApp:Modules:<名>:Enabled` 关掉后，页面与权限码都不下发，前端对应入口随之消失，模块的 `setup.ts` 只做登记、不发请求，留着也没有副作用。关于页 `about/project/index` 由壳层提供（`packages/views/_core/about`）。

## 应用启动

<FeBaseBootDiagram />

`main.ts` 的顺序：

1. 预载离线图标集，创建应用、Pinia（带 `$reset` 插件）与 i18n；
2. 登记 `src/languages/<区域>/` 下的附加语言（二次开发加语言用，仓库里缺省没有这个目录）；
3. 执行各模块 `setup.ts` 的默认导出（`import.meta.glob('/src/modules/*/setup.ts')`）：登记本模块文案，可选模块另登记壳层扩展、看板小组件、欢迎页亮点、视图来源或打印接线；
4. `configureRequest` 注入接口前缀、令牌、区域与错误钩子（见[契约与请求](./request)）；
5. 装好当前区域的文案后，`registerApplicationContext` 向壳层注入接口实现（`AppContextApis`：登录配置、个人中心、用户设置、收件箱、导入导出、文件、切换租户、模仿等）、路由实例与壳层路由（个人中心、控制中心、收件箱）；壳层用不到的接口显式抛错，不回空值；
6. 取站点设置与租户品牌（取不到照常进应用，用 `.env` 里缺省的名称与图标），之后登录态或所在租户变了再取；
7. 挂上路由守卫与路由，等首次导航结束再挂载：已登录时守卫先调 `auth.permissions`，把菜单树装成动态路由，再拉取后端存的偏好（见[菜单与路由](./routing)）。

## 命令

| 任务 | 命令 |
| --- | --- |
| 安装 | `pnpm install --no-frozen-lockfile` |
| 全新安装 | `pnpm reinstall`（删掉各包的 `node_modules` 与本地锁文件，Vite、Vitest 的缓存一并清掉，再重新解析；先停开发服务器） |
| 开发 | `pnpm dev`（`http://localhost:9100`） |
| 生成契约 | `pnpm gen:contracts` |
| 综合检查 | `pnpm check` |
| 单测 | `pnpm test <包>`，一次一个包（`pnpm test --list` 列出包） |
| 构建 | `pnpm build` |
| 全新打包 | `pnpm build:fresh`（先全新安装再构建） |
| 端到端冒烟 | `pnpm e2e`（见[开发流程](./development#端到端冒烟)） |
| 构建插件前端 | `pnpm plugin:build --name <短名> --root <源码目录> --out <产物目录>`（见[插件](../backend/plugins)） |

开发服务器把 `/api`、`/blobs`、`/openapi.json`、`/mcp`、`/health` 与 WebSocket `/hubs` 代理到 `VITE_DEV_PROXY_TARGET`。

## 环境变量

`.env` 是各环境共用的，`.env.development`、`.env.production` 叠加在它之上；`.env.production` 写各部署自己的正式构建变量，本机改动写 `.env.local`，这两个都不提交。`.env.production` 照 `.env.example` 建；同一个变量在 `.env` 与 `.env.development` 里都写了的，`pnpm dev` 用后者。全部变量见[配置](../configuration#前端-env)。

| 变量 | 作用 | 仓库里的值 |
| --- | --- | --- |
| `VITE_PORT` | 开发服务器端口 | `9100` |
| `VITE_DEV_PROXY_TARGET` | 开发态代理目标（后端宿主的 Http 端点） | `http://localhost:9710` |
| `VITE_API_BASE_URL` | 构建期的接口源；留空或不写即同源 | 不写 |
| `VITE_APP_TITLE`、`VITE_APP_LOGO` | 缺省的系统名与图标，站点设置里没有时用 | `XiHan.BasicApp`、`/favicon.png` |
| `VITE_APP_META_DESCRIPTION` | 页面描述，搜索引擎的结果摘要取它，界面上不显示 | 本项目的一句话介绍 |
| `VITE_APP_SUBTITLE`、`VITE_APP_DESCRIPTION` | 登录页缺省的标语与说明，站点设置里没有时用；留空即用界面自带的各语言文案 | 空 |
| `VITE_APP_TENANT` | 登录相关页面缺省填进租户框的租户 ID，访问的域名没有绑定租户时用 | 空 |
| `VITE_HOME_PATH` | 首页兜底路径（菜单里没有页面时用） | `/workbench/dashboard` |
| `VITE_ROUTER_HISTORY` | `hash`（缺省）或 `history`（静态托管要回退到 `index.html`） | `hash` |
| `VITE_BASE` | 部署子路径 | `/` |
| `VITE_REALTIME_HUB` | 通知 Hub 路径；留空即不建实时连接 | `/hubs/notification` |
| `VITE_APP_WELCOME` | 设为 `false` 关闭[欢迎页](./welcome)，不写即开 | `.env.development` 为 `false` |
| `VITE_APP_GUIDE` | 设为 `false` 关闭[页面引导](./guide)，不写即开 | `.env.development` 为 `false` |

前后端不同源部署时，`VITE_API_BASE_URL` 填后端地址，并在后端 `BasicApp:Cors:AllowedOrigins` 列出前端的来源。构建产物里带一份 `version.json`（版本、构建时间与构建标记），发版检查据它判断线上跑的是不是这一版。

## 进阶与大型项目建议

- **模块与后端包一一对应**：后端每加一个能力包，前端就加一个同名模块，页面、文案、`setup.ts` 都在里面。团队按包分工时，前后端的边界也就清楚了。
- **大页面拆成页面加组合式函数**：`index.vue` 只放模板与事件分发，数据与表单状态放 `use-<页面>.ts`（样板 `src/modules/settings/views/configs`）。
- **状态放在该放的地方**：跨页面的（会话、权限、偏好、标签栏）用 Pinia；筛选、弹窗、选择、分页这类局部状态留在页面或局部组合式函数里，不进全局 store。
- **契约改动走同一提交**：后端操作、导出的 `contracts/*`、生成的 `packages/contracts/*`、页面与测试一起提交，CI 才能对得上。
- **把门禁当成约束而不是负担**：`pnpm check` 的各项检查把「别手写权限码」「别写裸 px」「各区域键集对称」这些约定落成了机器检查，人多的时候尤其有用。改共享组件、路由、请求、权限或主题时，先逐个跑受影响包的单测，通过后 `pnpm check`、`pnpm build` 都跑。

## 扩展与二次开发

前端留了一组登记点，模块在自己的 `setup.ts` 里调用，壳层只渲染登记过的东西：

| 登记点 | 位置 | 用途 |
| --- | --- | --- |
| `registerModuleLocales` | `~/locales` | 登记本模块的各区域文案 |
| `registerShellExtension` | `~/stores` | 顶栏按钮、布局级浮层与布局集成钩子（如聊天的顶栏面板） |
| `registerWorkbenchWidget` | `~/stores` | 工作台的列表型小组件，挂在模块的一个页面上，页面不下发即隐藏 |
| `registerWelcomeHighlights` | `~/stores` | 欢迎页里介绍本模块的一屏 |
| `registerChatAssistantProvider` | `~/stores` | 聊天里的 AI 助手 |
| `registerViewSource` | `~/router` | 模块视图表之外的页面来源（插件页面就是这样接进来的） |
| `configurePrinting` | `~/printing` | 把后端模板解析与数据源目录接进打印包 |

常见的二次开发路线：

- **加一个业务模块**：后端先建能力包（见[新增能力包](../backend/package)），前端在 `src/modules/<包>/` 建 `setup.ts`、`locales/`、`views/`，按[开发流程](./development)加页面；
- **换壳层要用的接口实现**：改 `src/app/context.ts` 里的 `AppContextApis`，壳层不用动；
- **加一种界面语言**：在 `src/languages/<区域>/` 放 `language.ts`（默认导出 `{ name }`）与要翻译的文案文件，后端同时登记语言包，见[国际化与时区](./i18n)；
- **改主题与布局**：见[布局与主题](./theme)；
- **去掉一个可选模块**：后端关开关即可，前端模块目录可以留着，也可以整个删掉，壳层不受影响。

## 常见问题

**新加的页面菜单里没有？**
菜单来自后端：先确认后端的 `<包>Pages.cs` 登记了页面、当前账号有它的读权限，并且菜单种子已对齐（见[菜单与路由](./routing)）。

**点菜单打开的是 404？**
看浏览器控制台的 `[router]` 报错：组件路径找不到对应的 `index.vue`，或菜单节点缺路由名。组件路径与文件的对应关系见[组件解析](./routing#组件解析)。

**后端改了接口，前端类型没变？**
要先导出契约、再生成契约层，见[契约与请求](./request)。

**Vitest 看不到新建的视图？**
`node_modules/.vitest-cache` 缓存了 `import.meta.glob` 的结果，删掉缓存再跑。

## 延伸阅读

- [开发流程](./development) · [菜单与路由](./routing) · [契约与请求](./request) · [Schema 驱动页面](./schema-page) · [权限与脱敏](./permission)
- [后端架构](../backend/introduction) · [契约导出与生成](../backend/contracts)
