来源：https://basicapp.docs.xihanfun.com/concepts/frontend-backend-separation

# 前后端分离开发

前后端分离是把「页面怎么画」和「数据怎么算」拆成两个独立的程序：前端是浏览器里运行的单页应用，后端只提供接口，两者之间靠一份接口契约协作。本页讲这种开发方式的利弊与取舍，以及本应用的前后端是怎样接在一起的。

## 是什么

传统的服务端渲染应用由后端拼好整页 HTML 返回，模板、路由与业务代码在同一个工程里。前后端分离之后：

- **前端**是一份静态资源（HTML、JavaScript、CSS），浏览器加载后自己渲染页面、管理路由，需要数据时调用后端接口，这种形态叫[单页应用](https://developer.mozilla.org/zh-CN/docs/Glossary/SPA)。
- **后端**只接收请求、执行业务与权限判定、返回结构化数据（通常是 JSON），不关心页面长什么样。
- **契约**是两边共同遵守的接口描述：路径、方法、请求与响应结构、错误格式、鉴权方式。业界通行的描述格式是 [OpenAPI](https://spec.openapis.org/oas/latest.html)。

## 解决什么问题

- **分工与并行**：前端与后端各用最合适的语言、工具链和发布节奏，按契约并行开发，互不阻塞。
- **一份后端服务多种客户端**：同一组接口可以同时给网页、移动端、桌面端、第三方系统与自动化脚本用。
- **部署解耦**：静态资源可以放 CDN 或任意静态托管，后端按负载单独扩容。
- **体验**：页面切换不必整页刷新，交互更接近桌面应用。

## 优缺点

| | 说明 |
| --- | --- |
| 优点 | 职责清晰；前后端可以独立演进、独立部署；后端接口天然可复用；前端可以做丰富的交互与离线缓存 |
| 缺点 | 多了一层契约要维护，两边不同步就会出错；首屏要先下载脚本再请求数据；跨域、鉴权令牌的存放、SEO 都要额外处理；部署时要多管一个静态站点与反向代理 |
| 风险点 | 前端隐藏按钮不等于做了权限控制，**安全边界必须在后端**；手写接口调用最容易和后端实现悄悄漂移 |

## 适用场景

- 适合：交互密集、登录后才能使用的系统（中后台、SaaS 控制台、内部工具），需要同时服务多个客户端的业务。
- 不太适合：以内容展示为主、强依赖搜索引擎收录的站点（官网、博客、文档）。这类站点更适合服务端渲染或静态生成。

## 怎么取舍

- **小型项目**：一个人或两三个人、一个仓库，前后端放在同一个仓库里分两个目录最省事；部署时让前端与后端**同源**（同一个域名，由反向代理按路径分发），可以完全不碰跨域。契约不必上复杂的流程，但至少让前端的接口类型从后端导出的文档生成，别手抄。
- **大型项目**：前后端分属不同团队时，把契约当作一等产物——后端改接口就重新导出契约、提交进仓库，CI 比对漂移；前端只从生成的调用层取接口与权限码。多个客户端共用后端时，再评估是否需要面向不同客户端的聚合层（BFF），不要过早引入。

::: tip 同源部署优先
只要条件允许，就让浏览器从同一个源加载页面、调用接口：跨域、Cookie 的 `SameSite`、预检请求这些问题都不会出现。确实需要分源时，再在后端按白名单开启跨域。
:::

## 本应用怎么落地

<ConceptFbsDiagram />

### 目录与端口

| 部分 | 位置 | 本地开发 |
| --- | --- | --- |
| 后端 | `backend/`（.NET 10，宿主 `XiHan.BasicApp.Host`） | HTTP `9710`、gRPC `9711`（`Kestrel:Endpoints`） |
| 前端 | `frontend/`（Vue 3 + Vite + TypeScript） | `pnpm dev` 起在 `9100`（`VITE_PORT`） |

开发时浏览器只访问 `9100`：Vite 把 `/api`、`/openapi.json`、`/mcp`、`/health`、`/blobs` 代理到后端，`/hubs` 按 WebSocket 代理；代理目标由 `VITE_DEV_PROXY_TARGET` 指定，缺省 `http://localhost:9710`。所以开发环境同样是同源，不需要开跨域。

### 契约由后端导出

后端是契约的唯一来源，前端不手写接口：

1. 后端的每个业务接口是一个操作（`[Operation]` 类），操作的请求、响应、权限码与 HTTP 路由（缺省前缀 `/api`，配置键 `XiHan:Protocols:Http:RoutePrefix`）都在代码里声明。
2. `contracts export` 命令把接口文档写到 `frontend/contracts/`：`openapi.json`（操作、权限码与普通端点）、`realtime.json`（实时 Hub 路径与推送方法名）、`events.json`（给插件订阅的公开事件）。导出不启动应用、不连数据库。
3. 前端 `pnpm gen:contracts` 读前两个文件，生成 `packages/contracts/` 下的 `types.ts`、`operations.ts`、`permissions.ts`、`enums.ts`、`realtime.ts`；页面只经 `~/contracts` 调接口、取权限码与推送方法名。
4. 契约文件与生成物都入库，CI 重新导出并比对，有差异即失败。

失败响应只有一种形态：[RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html) 的 Problem Details，前端统一解包成带错误码的异常。

### 鉴权与会话

登录后前端拿到访问令牌与刷新令牌，存在 `localStorage`（跨标签页共享），每个请求带 `Authorization: Bearer <访问令牌>`；收到 401 时用刷新令牌换一对新的再重放请求。令牌的结构与吊销见[JWT、OAuth 2.0 与 OIDC](./authentication)。

### 生产部署

前端 `pnpm build` 产出静态文件，生产环境推荐与后端同源：由 Nginx 托管 `dist/`，把 `/api/`、`/hubs/`、`/blobs/`、`/webhooks/`、`/health/` 反向代理到后端（`frontend/nginx.conf` 就是这套规则，`docker compose` 一体部署直接使用它）。

- 构建期变量 `VITE_API_BASE_URL` 留空即同源；前端放在别的源时，要在后端 `BasicApp:Cors:AllowedOrigins` 列出前端的来源；没配来源（也没打开 `AllowAnyOrigin`）时后端不启用跨域。
- 前端路由缺省是 hash 模式（地址形如 `/#/identity/users`），静态托管不需要额外配置；构建时设 `VITE_ROUTER_HISTORY=history` 改用 history 模式，这时静态服务器要把未知路径回退到 `index.html`。
- 接口文档（`/openapi.json` 与 Scalar 页面 `/scalar`）缺省只在 Development 环境开放，由 `BasicApp:ApiDocs:Enabled` 控制。

### 权限与菜单在后端

前端按 `auth.permissions` 返回的有效权限码、菜单树与页面码装载动态路由，按钮用后端权限码控制显隐；这些只改善可用性，真正的授权在后端每次调用时判定。菜单由后端各包的页面登记汇总下发，见[中后台应用](./admin-console)。

### 详细说明

- [契约导出与生成](/backend/contracts) · [请求与错误处理](/frontend/request) · [前端开发](/frontend/development)
- [接口指南](/api-guide) · [配置参考](/configuration) · [反向代理与 HTTPS 部署](/deployment/nginx)

## 延伸阅读

- [单页应用（SPA）术语](https://developer.mozilla.org/zh-CN/docs/Glossary/SPA)（MDN）、[单页应用](https://zh.wikipedia.org/wiki/单页应用) 与 [前端和后端](https://zh.wikipedia.org/wiki/前端和后端)（维基百科）
- [同源策略](https://developer.mozilla.org/zh-CN/docs/Web/Security/Defenses/Same-origin_policy) 与 [跨源资源共享（CORS）](https://developer.mozilla.org/zh-CN/docs/Web/HTTP/Guides/CORS)（MDN）
- [在 ASP.NET Core 中启用跨源请求](https://learn.microsoft.com/zh-cn/aspnet/core/security/cors)（Microsoft Learn）
- [OpenAPI 规范](https://spec.openapis.org/oas/latest.html)
- [RFC 9457：HTTP API 的问题详情](https://www.rfc-editor.org/rfc/rfc9457.html)
- 界面层的概念见视图组件站的 [架构总览](https://ui.docs.xihanfun.com/overview)；操作契约与执行管道等后端框架概念见开发框架站的 [核心概念](https://framework.docs.xihanfun.com/getting-started/concepts) 与 [操作契约](https://framework.docs.xihanfun.com/web/operations)
