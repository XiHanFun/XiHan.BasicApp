来源：https://basicapp.docs.xihanfun.com/guide/customization

# 二次开发路线

本页按「想改什么」列出 BasicApp 的扩展点，每一项写清改哪里、改多少、有什么风险，适合要在 BasicApp 之上做自己产品的开发者。总的原则是三条：能用配置解决的不写代码；要写代码时尽量加新文件、新包，少改已有的包；通用组件、框架能力与设计器本身的问题回上游仓库修。改动越靠近内核，以后跟进上游版本时要合并的就越多。

<GuideExtensionMapDiagram />

| 想改 | 改哪里 | 改多少 | 跟进上游的难度 |
| --- | --- | --- | --- |
| [加一个模块](#加一个模块) | 新包、宿主四处登记、前端新模块 | 中 | 低 |
| [加增删改查](#加增删改查) | 新包或已有包里加资源 | 小到中 | 低到中 |
| [改主题](#改主题) | 前端常量与两份 CSS，或站点设置页 | 小 | 低 |
| [换数据库](#换数据库) | 配置两项；自写的脚本与原生 SQL | 小，数据迁移另算 | 低 |
| [换文件存储](#换文件存储) | 存储配置页 | 小 | 无 |
| [换消息代理](#换消息代理) | 配置一项 | 小 | 无 |
| [接设计器](#接设计器) | 业务包登记、前端设计器包 | 小到大 | 中 |
| [写插件](#写插件) | BasicApp 之外的插件工程 | 中 | 无 |

## 加一个模块

**改哪里**：`backend/src/XiHan.BasicApp.<包>` 新建一个能力包；宿主改四处登记（`backend/XiHan.BasicApp.slnx`、`XiHan.BasicApp.Host.csproj` 的工程引用、`BasicAppHost.cs` 的 `UseFeature`、`BasicAppOpenApi.cs` 的分组）；前端建 `frontend/src/modules/<包>`。要能用 `BasicApp:Modules:<名>:Enabled` 关掉，再在宿主的 `HostModules` 加一项开关并按它装配。

**改多少**：一个最小的包十来个文件，外加 10 个后端区域文件、10 个前端区域文件与页面，[动手加一个业务功能](./first-feature)是完整的样例。

**风险**：

- 包名、操作 ID、权限码前缀不能与已有的冲突；自己的包按 Tier 3 声明，同层的包互相引用不了，协作经 `Contracts` 的接口或领域事件，见[大型项目路线](./large-project)。
- 新权限码不会自动进已经存在的套餐，已上线的环境要在套餐页放行，否则租户侧看不到菜单。
- 新包不动已有的包，跟进上游时冲突只在宿主那四处登记上。

细节见[新增能力包](../backend/package)。

## 加增删改查

**改哪里**：同一业务域里多一种资源，放进原包；有了自己的实体、权限与页面，才新建包。可以手写，也可以用代码生成器按表生成（目标选「新建包」或「加入已有包」）。

**改多少**：一个资源是一个实体、五个操作、一个查询类、四个权限码、一个页面登记、后端与前端各 10 个区域文件里的若干键、一个列表页。之后导出契约、生成契约层，与后端改动同一个提交。

**风险**：

- 生产库里给已有行的表加非可空的字符串或日期时间列，按实体补列做不到，要么在实体里声明可空，要么写升级脚本先加列并回填，见[表结构升级](../backend/upgrade)。
- 往上游已有的包里加资源，跟进上游时这些文件可能与上游的改动冲突；能独立成包的尽量独立。
- 生成的代码要能读懂再改，生成器的写法与手写一致，见[代码生成](../backend/code-generation)；开发流程见[开发流程](../backend/development)。

## 改主题

**改哪里**：

| 想改 | 位置 |
| --- | --- |
| Logo、系统名、登录页标语与说明、版权信息 | 站点设置页面，不改代码；页面刚打开时的标题、图标、标语与说明在 `frontend/.env` 的 `VITE_APP_TITLE`、`VITE_APP_LOGO`、`VITE_APP_SUBTITLE`、`VITE_APP_DESCRIPTION`，`pnpm dev` 用 `.env.development` 里的同名值，两处一起改 |
| 搜索结果里的页面描述 | `frontend/.env` 的 `VITE_APP_META_DESCRIPTION`，构建时写进 `index.html` |
| 产品自己的文档与源码链接（关于页、页脚、工作台） | `frontend/packages/constants/project.ts` |
| 缺省主色、预设色、明暗、圆角、字号、密度、布局 | `frontend/packages/constants/app.ts`；缺省主色、圆角与字号还要同步 `index.html` 的首屏样式与脚本 |
| 关掉动态取色时的静态配色 | `frontend/packages/design/variables.css` 的 `:root` 与 `.dark` |
| 组件库的语义令牌跟随应用的哪个颜色 | `frontend/packages/design/xihan-ui.css` 令牌桥，三处一起改 |

**改多少**：几个常量与几段 CSS 变量。

**风险**：

- 样式只能取语义令牌：`pnpm check` 里的 stylelint、`px:check` 与 `token:check` 会拦下裸色值、裸 px 与不存在的令牌。
- 组件在暗色或高对比度下不对，多半是令牌桥漏了映射或组件库的缺陷：前者改令牌桥，后者回 XiHan.UI 修，不在页面里用 CSS 盖。
- 已经存过偏好的用户不受缺省值变化的影响，要统一时让用户在偏好设置里重置。

细节见[布局与主题](../frontend/theme)。

## 换数据库

**改哪里**：数据库绑定 `XiHan:Bindings:db` 的 `provider` 与 `value`，部署时用环境变量 `XiHan__Bindings__db__provider` 与 `XiHan__Bindings__db__value`。表结构由 ORM 按实体建出，业务代码不用改。

| `provider` | 能否用于正式环境 | 要求 |
| --- | --- | --- |
| `postgresql` | 能，缺省 | 14 及以上 |
| `mysql` | 能 | 8.0.13 及以上，字符集 utf8mb4 |
| `sqlserver` | 能 | 库要打开 `READ_COMMITTED_SNAPSHOT` |
| `oracle` | 还不能部署 | 能建表，但空字符串的存取还没有改完 |
| `sqlite` | 不能 | 只给测试 |

**改多少**：配置两项。另外两处要自己照顾：自己写的升级脚本按库类型各写一份，放在 `backend/src/XiHan.BasicApp.Host/Schema/<版本>/<库类型>/`；自己在 `Queries/` 里写的原生 SQL 要在目标库上也成立。

**风险**：

- 没有跨库搬数据的工具，换的是空库最省事；已有数据要自己导出导入，再由表结构升级器补齐。
- 关键字搜索的大小写规则随库不同：PostgreSQL 区分大小写，MySQL 与 SQL Server 按库的排序规则。
- CI 只在 PostgreSQL、MySQL、SQL Server 上跑全量集成测试。换库之前在目标库上本地跑一遍：设 `XIHAN_TEST_DB` 与对应的连接变量，见[开发环境](../dev-environment)。

细节见[数据库配置](../backend/database)。

## 换文件存储

**改哪里**：存储配置是运行时数据，不改代码。在「存储配置」页（`/files/storage-configs`）新建一条 S3 兼容的配置（类型 `S3`、`Oss`、`Cos`、`MinIO`），再设为缺省；平台与每个租户各有自己的缺省配置，租户没配就用平台的。本地存储的根目录是 `BasicApp:Files:LocalRootPath`（缺省 `App_Data/files`），签名地址的密钥是 `XiHan:ObjectStorage:SignedUrls:Secret`。

**改多少**：页面上建一条配置、点一次设为缺省。

**风险**：

- 设了新的缺省配置只影响之后的上传，已有文件仍在原来的配置上读写。要迁移，用 `files.copy-storage` 把副本复制过去，再设为主副本。
- 「条件写入」开关缺省开，建实例前会探测服务是否认 `If-None-Match: *`；不认的服务报 `OBJECTSTORAGE_UNAVAILABLE_003`，在这条配置上关掉条件写入。
- 多实例用本地存储时，各实例要挂同一个共享目录，否则一个实例收的文件另一个实例读不到。
- 要接 S3 兼容之外的存储，属于框架的对象存储 Provider，回 XiHan.Framework 做。

细节见[文件与存储](../backend/file)。

## 换消息代理

这里的消息指领域事件与后台消息的投递，不是邮件、短信这类通知通道（通知见[消息通知](../backend/messaging)）。

**改哪里**：宿主按配置装：

| 配置 | 装配 |
| --- | --- |
| 都不配 | 进程内投递 |
| 绑定 `queue`（如 `amqp://…`）或 `XiHan:Messaging:RabbitMQ:Configuration` | RabbitMQ |
| 类型为 `cache:distributed` 的 `queue` 绑定，或 `XiHan:Messaging:Redis:Configuration` | Redis Streams |

**改多少**：配置一项。

**风险**：

- 只能配一个代理，RabbitMQ 与 Redis Streams 都配了启动即报错；配了而连不上，启动直接失败，不退回进程内。
- 投递是至少一次，事件处理器要按消息 ID 幂等。
- 进程内投递只在本实例内，多实例时别的实例上的订阅方收不到，见[缓存与异步](../backend/caching)。

## 接设计器

BasicApp 前端接入了四款设计器：

| 设计器 | 前端包 | 用在 |
| --- | --- | --- |
| 流程设计器 | `frontend/packages/designers`（`@xihan-flow/*`） | 工作流定义 |
| 表单设计器 | `frontend/packages/designers`（`@xihan-form/*`） | 表单模板、发起中心与审批详情的填表 |
| 打印设计器 | `frontend/packages/printing`（`@xihan-print/*`） | 打印模板 |
| 报表设计器 | `frontend/packages/reporting`（`@xihan-report/*`） | 报表设计、报表中心与数据大屏 |

设计器包的版本在 `frontend/pnpm-workspace.yaml` 的 `catalog` 里统一管理。常见的二次开发不用碰设计器本身：

| 想做的事 | 改哪里 | 风险 |
| --- | --- | --- |
| 给自己的单据加打印 | 业务包 `Configure` 里 `AddPrintDataSource(...)` 登记字段契约与样例；页面调 `previewPrintByCode` / `directPrintByCode`；版面由运营在打印模板页设计 | 模板按字段键取数，改了字段名，老模板里引用旧键的地方打成空白 |
| 让单据走审批 | 实现 `IWorkflowBusinessHandler`，`AddWorkflowBusiness<THandler>()` 登记 | 同一业务码登记两次宿主启动即失败；回写在流程的事务里，只做本库的事 |
| 新的受理人规则 | 实现框架的 `IAssigneeProvider` 并 `AddAssigneeProvider<T>()`，前端设计器接线里登记规则类型 | 前后端两处都要登记，漏一处设计器里选不到 |
| 新的流程活动 | 实现框架的 `IActivity` 并登记，进活动类型白名单，前端设计器接线里登记 | 通用的活动类型属于框架，应回 XiHan.Framework 加 |
| 给自己的数据做报表 | 实现 `IReportDataset`（复用列表查询），业务包 `Configure` 里 `AddReportDataset<T>(definition)` 登记字段、参数与权限码；报表由运营在报表设计页设计 | 报表按字段名取数，改了字段名，用到它的报表保存与发布都会被拒绝 |

设计器只负责 schema 与事件，元素、模板 schema 与运行时元素的问题回对应设计器的仓库修：[表单设计器](https://form.docs.xihanfun.com/)、[报表设计器](https://report.docs.xihanfun.com/)、[流程设计器](https://flow.docs.xihanfun.com/)、[打印设计器](https://print.docs.xihanfun.com/)。

接入方式见[设计器接入](../frontend/designers)、[打印模板](../backend/printing)、[工作流](../backend/workflow)、[表单与发起中心](../backend/forms)与[报表与数据大屏](../backend/reporting)。

## 写插件

插件是独立的 `.xhplugin` 包，平台管理员上传、核对、批准授予后启用，由插件宿主隔离运行（缺省只允许进程外）。BasicApp 的代码一行不改，示例在 `backend/samples/CrmPlugin`。

| | 能力包 | 插件 |
| --- | --- | --- |
| 发布 | 随 BasicApp 一起构建、一起发版 | 单独打包，在平台上安装、启停、升级与回退 |
| 能做的 | 全部：实体、操作、作业、端点、任意页面 | 自己的操作、权限码与页面，加上已开放的扩展点：工作台小组件、打印数据源、审批业务，以及订阅公开事件 |
| 隔离 | 与宿主同进程 | 隔离运行，权限要平台批准授予 |
| 适合 | 自己的核心业务 | 第三方集成、按客户选装的功能 |

**风险**：没开放的扩展点安装即被拒（`PLUGINS_VALIDATION_105`）；插件在宿主进程之外运行，只经自己的操作与已开放的扩展点和宿主打交道，要深度改核心数据的功能不适合做成插件。细节见[插件](../backend/plugins)。

## 回到上游仓库

BasicApp 消费的是已发布的包：后端经 `backend/props/framework.props` 引用 XiHan.Framework 的 NuGet 包，前端经 `frontend/pnpm-workspace.yaml` 的 `catalog` 引用 XiHan.UI 与设计器的 npm 包。下面这些不在 BasicApp 里改：

| 问题 | 去哪修 |
| --- | --- |
| 通用组件的缺陷、缺的组件或语义令牌 | XiHan.UI |
| 框架级的契约、新的存储或消息 Provider、内置的流程活动类型 | XiHan.Framework |
| 设计器的元素、模板 schema、运行时元素 | 对应的设计器仓库 |

上游修好并发版后，在 BasicApp 升级依赖。联调未发版的框架改动用 `backend/XiHanFun.Local.slnx` 以源码引用，见[开发环境](../dev-environment)。不要用页面 CSS 盖组件缺陷，不要把上游的实现复制进 BasicApp，也不要长期挂着指向本地源码的临时链接。

## 下一步

- [动手加一个业务功能](./first-feature) · [新增能力包](../backend/package) · [代码生成](../backend/code-generation)
- [布局与主题](../frontend/theme) · [数据库配置](../backend/database) · [文件与存储](../backend/file) · [插件](../backend/plugins)
- 项目规模变大后读[大型项目路线](./large-project)。
