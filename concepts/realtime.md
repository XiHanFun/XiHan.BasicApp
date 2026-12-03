来源：https://basicapp.docs.xihanfun.com/concepts/realtime

# WebSocket 与 SignalR

HTTP 是「客户端问、服务端答」，服务端没法主动开口。站内通知、在线状态、聊天、任务进度这类功能需要服务端把消息**推**给浏览器。本页比较轮询、长轮询、SSE 与 WebSocket 四种做法，介绍在它们之上封装的 SignalR，以及本应用的实时推送是怎样配置与扩展的。

## 是什么

<ConceptRealtimeTransportsDiagram />

| 方式 | 做法 | 方向 |
| --- | --- | --- |
| 轮询 | 每隔几秒发一次普通请求问「有没有新消息」 | 客户端拉 |
| 长轮询 | 请求发出后服务端先挂住，有消息或超时才返回，客户端收到后立刻发下一个 | 客户端拉，近似推 |
| [Server-Sent Events](https://developer.mozilla.org/zh-CN/docs/Web/API/Server-sent_events) | 一个不结束的 HTTP 响应（`text/event-stream`），服务端随时往里写事件 | 只能服务端到客户端 |
| [WebSocket](https://developer.mozilla.org/zh-CN/docs/Web/API/WebSockets_API) | 先发一个带 `Upgrade: websocket` 的 HTTP 请求，服务端回 `101 Switching Protocols`，之后同一条 TCP 连接上双向收发消息帧（[RFC 6455](https://www.rfc-editor.org/rfc/rfc6455.html)） | 双向 |

**SignalR** 是 ASP.NET Core 的实时通信库（见 [SignalR 简介](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/introduction)），把上面几种传输包装成统一的编程模型：

- **Hub**：服务端的一个类，客户端可以调用它的方法，服务端也可以调用客户端注册的方法（推送）。
- **传输协商与回退**：连接前先向 `<Hub 路径>/negotiate` 协商，再按 WebSocket → Server-Sent Events → 长轮询的顺序选一个可用的传输，客户端代码不用关心底层是哪种。
- **组（Group）**：把连接按用户、房间、租户等加入组，推送时按组发送，不必自己维护连接列表（见[管理组](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/groups)）。
- **心跳与重连**：两端定期发心跳，超时即判定断开；客户端可以自动重连。

## 解决什么问题

- 消息即时到达，不必让每个浏览器每隔几秒白问一次。
- 屏蔽网络环境差异：有的代理或防火墙不放行 WebSocket，SignalR 会自动退到 SSE 或长轮询。
- 把「推给某个用户的所有标签页」「推给某个租户的所有在线用户」变成一行按组发送。

## 优缺点

| | 优点 | 缺点 |
| --- | --- | --- |
| 轮询 | 最简单，普通 HTTP，无状态 | 延迟取决于间隔；大量空请求浪费资源 |
| 长轮询 | 兼容性好，延迟低 | 每条消息后要重建请求；服务端挂着大量请求 |
| SSE | 基于普通 HTTP，浏览器原生支持断线重连 | 只能单向；浏览器的原生 `EventSource` 不能自定义请求头 |
| WebSocket | 双向、低延迟、开销小 | 长连接占服务端资源；反向代理要单独配置升级；多实例要解决「连接在别的实例上」 |
| SignalR | 自动选传输、组、重连、强类型 Hub | 有自己的协议，客户端要用它的库；横向扩展仍要背板 |

## 适用场景

- 低频、能接受分钟级延迟的刷新（如仪表盘每五分钟更新）：轮询就够。
- 只需要服务端单向推送、不想引入额外协议：SSE。
- 聊天、协作、在线状态这类双向且频繁的交互：WebSocket，或在 .NET 里直接用 SignalR。

## 怎么取舍

- **小型项目**：单实例部署时 SignalR 开箱即用，连接、组都在进程内，不需要任何外部组件；在反向代理上为 Hub 路径打开 WebSocket 升级即可。
- **大型项目**：多实例时，用户 A 的连接可能在实例 1，而产生推送的请求落在实例 2，必须加**背板**（Redis 等）在实例之间转发消息，或改用托管的实时服务（见[横向扩展 SignalR](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/scale)）。SignalR 一条连接的协商请求与后续请求必须落到同一个实例，所以负载均衡要开启会话粘滞，除非所有客户端都只用 WebSocket 并跳过协商。另外要评估长连接数对负载均衡器与服务器文件句柄的影响。推送内容只做「通知有变化」，数据仍经普通接口按权限读取。

::: tip 推送不是事务的一部分
推送应当在业务数据提交成功之后再发；客户端收到推送后重新拉取数据，而不是把推送当作唯一的数据来源——断线期间的推送会丢失。
:::

## 本应用怎么落地

<ConceptSignalRScaleDiagram />

### Hub 与路径

实时推送由 `Realtime` 包提供，Hub 路径统一在 `/hubs` 下：

| Hub | 路径 | 说明 |
| --- | --- | --- |
| 通知 | `/hubs/notification` | 站内通知、在线状态、强制下线等，恒有 |
| 聊天 | `/hubs/chat` | 聊天模块开着（`BasicApp:Modules:Chat:Enabled`）才映射 |

Hub 路径与推送方法名由后端导出到 `frontend/contracts/realtime.json`，前端从生成的 `~/contracts` 取，不手写字符串。各包在自己的操作里经 `IRealtimePush` 发起推送，**调用成功提交之后才发出**，失败回滚的调用不会推送。

### 认证与组

- Hub 不经过操作管道，由框架的 `XiHan` 认证方案校验同一个访问令牌，并在连接时经会话门禁核对会话仍有效。浏览器的 WebSocket 与 EventSource 不能带自定义请求头，所以只在 `/hubs` 路径下接受查询串里的 `access_token`，其他路径一律不认查询串令牌。
- 每条连接建立时加入自己的会话组、用户组、「用户在当前侧」的组与「当前侧（平台或某个租户）」的组；推送按组发出。会话被吊销时，它的连接被移出全部组并断开。
- 用户在某一侧的第一条连接建立、最后一条断开时发布上线与离线；断开后等 `BasicApp:Realtime:Presence:OfflineGrace`（缺省 8 秒）再判定离线，刷新页面不会闪一下离线。

### 传输与参数

前端用 `@microsoft/signalr` 客户端，允许 WebSocket、Server-Sent Events、长轮询三种传输，断线后按 1、2、5、10、30 秒的间隔自动重连，登出后停止重连。服务端参数在 `BasicApp:Realtime:SignalR`：

| 配置键 | 缺省 | 说明 |
| --- | --- | --- |
| `KeepAliveInterval` | `00:00:15` | 服务端发心跳的间隔 |
| `ClientTimeoutInterval` | `00:00:30` | 这么久收不到客户端的消息即判定断开 |
| `HandshakeTimeout` | `00:00:15` | 握手超时 |
| `MaximumReceiveMessageSize` | `32768` | 单条上行消息的最大字节数 |
| `StreamBufferCapacity` | `10` | 流式上传的缓冲条数 |
| `MaximumParallelInvocationsPerClient` | `1` | 每个客户端同时执行的 Hub 方法数 |
| `EnableDetailedErrors` | `false` | 是否把服务端异常详情发给客户端，生产环境保持关闭 |

### 反向代理

`/hubs/` 必须按 WebSocket 转发：`frontend/nginx.conf` 里为它设置了 `proxy_http_version 1.1`、`Upgrade` 与 `Connection "upgrade"` 头，并把 `proxy_read_timeout` 放宽到 300 秒。开发时 Vite 对 `/hubs` 同样开启了 WebSocket 代理。见[反向代理与负载均衡](./reverse-proxy)。

### 多实例

宿主配了 Redis（`XiHan__Bindings__cache__value` 或 `XiHan:Caching:Redis:Configuration`）就自动按跨实例装配：

- SignalR 接 Redis 背板，推送按组转发到每个实例；
- 在线状态的连接登记写进共享缓存，汇总各实例的连接；
- 强制下线时，别的实例上的连接经背板移出全部组；要连同把那些连接断开，还要配消息代理（RabbitMQ 或 Redis Streams），由各实例断开自己的连接。

没配 Redis 时这一切都在本实例内，适合单实例部署。前端会先协商再连接、且允许回退到 SSE 与长轮询，所以多实例时负载均衡器要对 `/hubs/` 开启会话粘滞（见[反向代理与负载均衡](./reverse-proxy)）。部署细节见[集群部署](/deployment/cluster)。

聊天里的语音与视频通话走 WebRTC，信令经聊天 Hub，媒体在浏览器之间直连，直连不通时经 TURN 中继转发，见[通话中继](/deployment/turn)。

### 详细说明

- [后端：实时推送](/backend/realtime) · [前端：实时通信](/frontend/realtime) · [在线聊天](/backend/chat)

## 延伸阅读

- [WebSocket API](https://developer.mozilla.org/zh-CN/docs/Web/API/WebSockets_API)、[服务器发送事件](https://developer.mozilla.org/zh-CN/docs/Web/API/Server-sent_events) 与 [协议升级机制](https://developer.mozilla.org/zh-CN/docs/Web/HTTP/Guides/Protocol_upgrade_mechanism)（MDN）
- [RFC 6455：WebSocket 协议](https://www.rfc-editor.org/rfc/rfc6455.html)
- [WebSocket](https://zh.wikipedia.org/wiki/WebSocket) 与 [Comet（Web 技术）](https://zh.wikipedia.org/wiki/Comet_(web技术))（维基百科）
- [ASP.NET Core SignalR 简介](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/introduction)、[配置](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/configuration)、[横向扩展](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/scale) 与 [Redis 背板](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/redis-backplane)（Microsoft Learn）
- [NGINX 作为 WebSocket 代理](https://nginx.org/en/docs/http/websocket.html)（nginx.org）
