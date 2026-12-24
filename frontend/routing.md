来源：https://basicapp.docs.xihanfun.com/frontend/routing

# 菜单与路由

BasicApp 的业务路由不写在前端：后端各能力包登记页面，`auth.permissions` 按当前账号的权限下发菜单树，前端把菜单树装成动态路由，再按组件路径精确找到 `src/modules` 里的视图文件。

## 为什么由后端下发路由

常见的中后台有两种做法：前端写一份完整的静态路由表、再按权限过滤；或者由后端下发菜单，前端据此生成路由。BasicApp 选后者。

| | 前端静态路由 | 后端下发路由（BasicApp） |
| --- | --- | --- |
| 菜单与路由 | 前端一份、数据库一份，要手工对齐 | 只在后端页面登记一处，菜单种子按它对齐 |
| 权限 | 前端也要知道每个页面要什么权限 | 后端裁剪菜单树，没权限的页面连路由都不会有 |
| 运营调整 | 改标题、排序、目录要改代码发版 | 在菜单管理里改，刷新即生效 |
| 可选模块 | 关掉模块要同时改前端路由 | 后端关开关，页面与权限码都不下发 |
| 代价 | — | 新页面必须先有后端登记；没登录或后端不可用时没有业务路由 |

所以业务页面一律走后端下发；只有不需要权限门控、也不进菜单的前端自有页面（个人中心、控制中心、OAuth 同意页）写成静态路由。中后台的一般概念见[中后台应用](/concepts/admin-console)。

## 路由的三种来源

| 类型 | 定义位置 | 例子 |
| --- | --- | --- |
| 核心路由 | `packages/router/routes/core.ts` | `/auth/login`、`/auth/code-login`、`/auth/email-login`、`/auth/forget-password`、`/auth/register`、`/auth/oauth-callback`、`/403`、`/404`、`/500`、兜底匹配 |
| 应用静态路由 | `src/router/routes.ts` | `RootLayout`（`/`，承载业务页）、`/profile`（个人中心，挂在主布局下、不进菜单）、`/control-center`、`/oauth/authorize` |
| 动态路由 | 菜单树（`auth.permissions`） | `/identity/users`、`/settings/configs` … |

动态路由都以 `router.addRoute('RootLayout', …)` 挂在主布局下。地址缺省走 hash；`VITE_ROUTER_HISTORY=history` 切 HTML5 历史（静态托管要把未知路径回退到 `index.html`），`VITE_BASE` 设部署子路径。

## 从页面登记到路由

<FeBaseRouteMappingDiagram />

### 页面登记

后端每个能力包有一个 `<包>Pages.cs`，用 `PageDescriptor` 列出页面：页面码（`<包>.<页面>`）、路由（kebab-case）、标题文案键、图标、同级排序、进入页面所需的权限码、所在目录，以及固定标签、徽标、显示、缓存与启停的缺省值（不写即不固定、没有徽标、显示、不缓存、启用）。组件路径不单独写，由路由推出：去掉前导斜杠再加 `/index`。

登记不合文法（页面码不是 `<包>.<页面>`、路由不是 kebab-case、权限码不是三段）在构造时就抛错，宿主启动不起来。

### 菜单与下发

菜单种子按页面登记对齐出页面节点；运营在菜单管理里可以改页面节点的展示（标题、图标、排序、显隐、缓存、固定标签、徽标）、启停节点、加目录（可多级嵌套）、外链与内嵌。节点有四种：

| 种类 | 路由 | 前端怎么处理 |
| --- | --- | --- |
| `Page` | 页面登记的路由 | 按组件路径解析视图 |
| `Directory` | 空 | 生成一条路由记录，路径用 `/<code>` 占位：没有视图，子节点挂在它的 `children` 下，访问它重定向到第一个可导航的子页 |
| `Link` | 空 | 不生成路由，点击时新标签打开外部地址 |
| `Embed` | `/embed/<名>` | 挂壳层的 iframe 视图，在应用里打开外部地址 |

`auth.permissions` 返回按权限裁剪的菜单树（停用的节点连同子树不下发，也就没有路由），以及有效权限码、角色、页面码、是否平台侧与外部账号的首页。

### 菜单投影成路由

前端先用 `toMenuRoutes`（`packages/stores/access.ts`）把菜单节点 `MenuNode` 投影成壳层的 `MenuRoute`，再由 `mapMenuToRoutes`（`packages/router/dynamic.ts`）生成路由记录：

| 菜单字段 | 路由 |
| --- | --- |
| `route`、`code` | `path`、`name`（目录与外链用 `/<code>` 占位，侧栏当展开键；目录生成带 `children` 与 `redirect` 的路由记录，外链不生成） |
| `component` | 页面节点的视图 |
| `title` / `titleKey` | `meta.title`：运营改过或新建的节点给原文，其余给文案键 |
| `hidden`、`keepAlive`、`affix` | `meta.hidden`、`meta.keepAlive`、`meta.affixTab` |
| `permission` | `meta.permissions` |
| `badge`、`badgeType`、`badgeDot` | `meta.badge`、`meta.badgeType`、`meta.dot`，由侧栏的徽标渲染 |
| 外链的 `externalUrl` | `meta.link` |
| 内嵌的 `externalUrl` | `meta.iframeSrc` |

侧栏会展开到当前页：按地址直达、刷新或从标签页切过来时，通往当前页的各级目录自动展开；手动收起的目录在当前页换掉之前不会被重新打开。

## 组件解析

页面节点的 `component` 是 `<包>/<路径>/index`，前端在 `src/modules/*/views/**/index.vue` 里精确匹配，不做多候选猜测：

```text
component: settings/configs/index  →  src/modules/settings/views/configs/index.vue
```

`resolveView`（`packages/router/views.ts`）按下面的顺序找：

1. 壳层自带、不归任何模块的页面登记在 `coreViews` 表里（关于页 `about/project/index` → `packages/views/_core/about/index.vue`）；
2. 模块视图表：`import.meta.glob('/src/modules/*/views/**/index.vue')`，去掉模块段后精确匹配；
3. 视图来源：模块在 `setup.ts` 里用 `registerViewSource` 登记的来源，处理模块视图表认不得的路径。

几条规则：

- 登记了组件路径但哪里都找不到：控制台报 `[router]` 错误，该页面回落到 404（侧栏仍显示该条目，报错用于定位配置错误）；菜单节点缺路由名同样报错并跳过；
- 内嵌节点不走组件路径，统一挂 `packages/views/_core/embed/index.vue`，地址取 `meta.iframeSrc`；对方站点禁止被嵌入时浏览器不显示；
- 每个页面外面包一层「名字 = 路由名」的壳组件，KeepAlive 按路由名命中缓存，页面组件自己的 `name` 不参与；多个菜单指向同一个页面也各有各的壳，不串缓存；
- 审批中心按审批业务登记的单据组件路径（如 `access/permission-request-approval/index`）用同一个 `resolveView` 加载；
- 视图路径要求 kebab-case 且全局唯一（`pnpm modules:check`）；后端集成测试 `PageViewsTests` 双向核对：各包登记的页面与审批单据都能按上面的规则找到视图，`src/modules/*/views/**/index.vue` 也都有登记，多出来的视图没有入口能到。

插件页面就是经视图来源接进来的：守卫装路由之前，把菜单里模块视图表认不得的组件路径交给各来源准备一次（`prepareViewSources`）。插件模块的来源在菜单里出现 `plugins/<短名>/<页>/index` 时取一次 `plugin-views.list`，声明式页面用 `SchemaPage` 与编辑弹窗渲染，脚本页面动态导入插件的模块；取不到时插件页面回落到 404 并在控制台记下原因，内置页面照常可用。详见[插件](../backend/plugins)。

## 守卫

`setupRouterGuard`（`packages/router/guard.ts`）在每次导航前按顺序判断：

| 情况 | 处理 |
| --- | --- |
| 未登录 | 认证页与 `/403`、`/404`、`/500` 放行；其余带回跳地址送到登录页 |
| 已登录访问第三方回调页 | 放行（个人中心发起的账号绑定要在这里确认） |
| 已登录访问其他认证页 | 回首页 |
| 本次页面生命周期首次进入（含刷新、打开深链） | 调 `auth.permissions` 装载动态路由与固定标签，再从后端拉取偏好；按 path + query + hash 重进，深链的查询串与 OAuth 的 `?code=` 不丢 |
| 装载失败 | 进 `/500`；权限没写进 store，下一次导航会重试 |
| 会话锁定 | 直接放行挂壳，由锁屏遮罩盖住，解锁后重新走守卫 |
| 会话已失效 | 回登录页，带上原路径 |
| 匹配不到路由 | 进 `/404` |
| `meta.permissions` 不在有效权限里 | 进 `/403` |
| 独立公共页（`meta.standalone`，如控制中心、OAuth 同意页）与错误页 | 不挂主布局、不进标签栏 |

刷新令牌后当场重取权限、换上新的菜单与按钮，取到之前沿用原来的；动态路由在下一次导航时由守卫重装，角色指派的变化随之生效；切换租户、切换激活角色、开始或结束模仿后整页重建（`relaunchApp`），守卫按新会话重取权限、重装菜单路由。

未读的强制阅读公告不在守卫里处理：主布局挂载时拉取，以不可关闭的弹窗逐条拦截，读完才能继续操作。

## 首页

登录后的落点与 `/` 的跳转目标按顺序取：

1. 外部账号：`auth.permissions` 返回的 `homePath`（所属主体类别登记的首页）；
2. 菜单树里深度优先第一个在导航里显示的页面（都隐藏时取第一个页面）；
3. `VITE_HOME_PATH`（仓库的 `.env` 设为 `/workbench/dashboard`；关掉后端工作台模块时把它留空）。

## 标签页与缓存

访问过的页面进标签栏。

- **固定标签**：菜单里设为固定标签的页面在菜单装好后就排在标签栏最前（没访问过也在），不能关闭、也不能取消固定；页面登记给缺省值（工作台缺省固定），运营可在菜单管理里改。手动固定的标签可以取消。
- **缓存**：菜单节点开了「缓存」的页面，打开后进 KeepAlive，切走再回来不重新渲染；页面登记给缺省值（不写即不缓存），运营可在菜单管理里改。
- **标题**：标签存的是文案键，切换语言时跟着变。
- **数量**：偏好里可以关掉访问历史（只留当前页）或限制标签数，超出时关掉排在最前的一个可关闭标签。

### 登录失效与换人登录 {#登录失效与换人登录}

标签页与分屏存在浏览器标签页自己的会话存储里，刷新还在、关掉即没。它们属于登录的那个人，离开登录态时按原因处理：

| 怎么离开的 | 标签页与分屏 | 之后登录 |
| --- | --- | --- |
| 登录过期、会话被吊销、被强制下线（`auth.expire`） | 留着，回登录页时带上当前地址 | 同一个人：回到原来的页面接着做；换了人：先按退出登录清掉，从首页开始 |
| 退出登录（`auth.logout`） | 清掉，开着的别的浏览器标签页一起退出并清掉 | 从首页开始 |
| 停用或注销自己的账号（`auth.leaveAccount`） | 同退出登录，本机收藏关着同步时也清 | — |

几个浏览器标签页同时开着时，一处发现过期，别处也回登录页、各自留着自己的标签页；同一个人在其中一处重新登录，别处接过会话回到原来的页面。

## 进阶与大型项目建议

- **页面多了用目录组织，不用改代码**：页面登记里的 `directory` 给缺省目录，运营可以在菜单管理里再调层级，前端不感知。
- **缓存按需开**：列表页开缓存能保住筛选与滚动位置，但每个缓存页都常驻内存；数据要求实时的页面不要开。
- **深链要能直接打开**：守卫在首次装载后按 path + query + hash 重进，页面应从路由查询参数恢复状态（例如 `/workflow/approvals?tab=todo`），分享链接才有用。
- **路由配置出错时看控制台**：所有「找不到视图」「缺路由名」「动态路由加载失败」都以 `[router]` 开头打印，不会静默吞掉。

## 扩展与二次开发

- **加业务页面**：后端登记页面，前端在对应模块建 `views/<路径>/index.vue`，见[开发流程](./development)；
- **加不进菜单的前端页面**：在 `src/router/routes.ts` 的 `RootLayout` 子路由里加，`meta.hidden: true`；要全屏、不挂主布局的加在顶层并设 `meta.standalone: true`；
- **加壳层自带页面**（不归任何模块，但要进菜单）：后端照样登记，前端在 `packages/router/views.ts` 的 `coreViews` 里加一条组件路径到视图的映射；
- **从别处加载页面**：实现一个 `ViewSource`（`prepare` 预取、`resolve` 给出加载器），在模块 `setup.ts` 里 `registerViewSource`，插件模块就是样板；
- **嵌入外部系统**：在菜单管理里加内嵌节点即可，不用写代码。

## 常见问题

**菜单里有，点进去 404？**
组件路径找不到视图文件。对照「组件解析」的规则检查文件位置与 kebab-case；控制台的 `[router]` 报错里有组件路径。

**刷新后一直停在 500？**
`auth.permissions` 调用失败。看网络面板里这个请求的响应；它恢复后下一次导航会重试。

**给账号加了角色，菜单没变？**
权限与菜单在整页加载时取一次，令牌刷新后重取；想立刻看到就刷新页面。

**部署到子路径后刷新 404？**
`history` 模式需要 Web 服务器把未知路径回退到 `index.html`；不想配回退就用缺省的 `hash` 模式。`VITE_BASE` 要与子路径一致。

## 延伸阅读

- [权限与脱敏](./permission) · [开发流程](./development) · [框架简介](./introduction)
- [后端权限管理](../backend/permission) · [插件](../backend/plugins)
