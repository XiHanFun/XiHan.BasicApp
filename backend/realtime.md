来源：https://basicapp.docs.xihanfun.com/backend/realtime

# 实时推送

本页讲 Realtime 包怎么把服务端的变化推到浏览器：Hub 的登记、推送方法与受众、「提交后才推」的语义、在线状态，以及多实例下推送怎么跨实例送达。适合要在自己的包里推消息或加 Hub 的后端开发者。

WebSocket、SignalR 是什么、和轮询怎么取舍，见概念篇 [WebSocket 与 SignalR](/concepts/realtime)；前端怎么连接与订阅，见[前端实时通信](../frontend/realtime)。

::: info 本页范围
通知 Hub（强制下线、站内通知、任务进度、跨端设置同步）、在线状态与跨实例由 Realtime 包提供；聊天 Hub `/hubs/chat` 由 Chat 包登记，会话、消息与聊天专用的推送方法见[在线聊天](./chat)。
:::

## 概念

Realtime 包（Tier 2）直接用 ASP.NET Core SignalR，别的包只经 Contracts 的接口使用它：

| 接口 | 做什么 |
| --- | --- |
| `IRealtimePush` | 按受众推送一个方法与载荷；吊销会话时断开连接 |
| `IRealtimePresence` | 回答「哪些会话此刻持有连接」「某一侧有多少在线用户」「一批用户里谁在线」 |

没装 Realtime 即没有推送，各包照常工作：推送是锦上添花，持久的状态（收件箱、任务记录）由各包自己的表承担。

### 提交后才推

推送和数据库写入有同样的一致性问题：如果操作里先推了「通知已发布」，随后事务回滚，用户看到的就是一条不存在的通知。所以 `IRealtimePush.SendAsync` 在调用管道里只把推送暂存起来，由 Transaction 阶段开头、工作单元之外的 `RealtimeDispatchMiddleware` 在调用成功、事务提交之后才发出；失败或回滚即丢弃。管道外的后台循环调用时立即发出。

<PlatformRealtimeBackplaneDiagram />

推送**不保证送达**：接收者此刻没有连接即略过，发送失败只记日志、不影响已经提交的调用。要可靠的东西（通知、任务结果）先落库，推送只是让在线的人立刻看到；离线的人下次打开页面从表里读。

### 组与受众

连接建立时，Hub 让它加入会话组、用户组、「用户在当前一侧」的组与当前一侧的组，再登记连接——所以在线状态显示为在线时，这条连接一定已经收得到推送。推送按组发出，接了背板之后跨实例同样成立。

| 受众 | 送到 |
| --- | --- |
| `RealtimeAudience.Sessions(ids)` | 指定会话（访问令牌的 `sid`）上的连接 |
| `RealtimeAudience.UsersIn(side, ids)` | 用户在某一侧的连接：同一个人切到别的租户时收不到 |
| `RealtimeAudience.Users(ids)` | 用户的全部连接，不分侧 |
| `RealtimeAudience.Side(side)` | 平台或某个租户的全部在线连接 |
| `RealtimeAudience.HubGroups(names)` | Hub 自己让连接加入的组（如聊天的会话组）里此刻的连接；组名由登记那个 Hub 的包定 |

多租户下优先用 `UsersIn`：同一个人在平台与租户、或在两个租户里各开一个标签页时，推给租户 A 的事不该出现在租户 B 的页面上。

## 快速开始

在操作里推一条：

```csharp
// payload 是本包的 record，jsonTypeInfo 取本包源生成上下文里的类型信息
await push.SendAsync(
    RealtimeHubs.Notification,
    RealtimeAudience.UsersIn(side, [userId]),
    RealtimeMethods.ReceiveNotification,
    payload, MyJsonContext.Default.MyPayload,
    context.CancellationToken);
```

第一个参数是 Hub 路径，没登记的 Hub 在调用里即抛出。推送方法名要在 Hub 登记时声明，才会导出进 `realtime.json`、在前端的 `~/contracts` 里有类型。

## Hub

Realtime 自己登记通知 Hub，别的包的 Hub 继承 `RealtimeHub` 并在自己的 Feature 里登记，宿主的 `MapRealtimeHubs()` 把登记过的 Hub 一并映射（包没装配即不映射）：

```csharp
context.Services.AddRealtimeHub<ChatHub>(RealtimeHubs.Chat, ChatRealtimeMethods.All, ChatRealtimeMethods.Invocations);
```

- 路径必须在 `/hubs` 下，同一路径或类型重复登记即启动失败。
- 第二个参数是服务端推送的方法名，第三个是客户端可调的方法名（没有即不传），可调方法必须是 Hub 的公开实例方法。
- `contracts export` 按这份登记写出 `frontend/contracts/realtime.json`，加 Hub 不改宿主。
- 派生的 Hub 要让连接另外加入组时用 `JoinGroupAsync`，这样吊销会话时这些组一并被移出。

| 项 | 值 |
| --- | --- |
| 地址 | `/hubs/notification`（只推不收，客户端没有可调用的方法）；各包登记的 Hub（如 Chat 的 `/hubs/chat`） |
| 认证 | 绕过内核管道，用 ASP.NET Core 认证的 XiHan 方案，与内核同一套令牌校验 |
| 令牌 | 只在 `/hubs` 下从查询串 `access_token` 读（浏览器的 WebSocket 与 EventSource 带不了请求头） |
| 会话门禁 | `SessionAuthenticationFilter` 在认证时核对会话仍有效，吊销的会话、不在登录 IP 白名单里的地址连不上；已经建立的长轮询连接在断开前的宽限里仍可取消息，见[强制下线](#强制下线) |

### Hub 参数

保活、超时、消息大小等参数在配置节 `BasicApp:Realtime:SignalR`，对全部 Hub 生效，缺省即 ASP.NET Core 的缺省值：

| 键 | 缺省 | 含义 |
| --- | --- | --- |
| `KeepAliveInterval` | `00:00:15` | 服务端发保活消息的间隔 |
| `ClientTimeoutInterval` | `00:00:30` | 多久没收到客户端消息算断开 |
| `HandshakeTimeout` | `00:00:15` | 握手超时 |
| `MaximumReceiveMessageSize` | 32 KB | 单条入站消息上限 |
| `StreamBufferCapacity` | 10 | 流式调用的缓冲 |
| `MaximumParallelInvocationsPerClient` | 1 | 每个客户端的并行调用数 |
| `EnableDetailedErrors` | 关 | 把详细错误发给客户端，生产不要打开 |

经反向代理时要放行 WebSocket 升级并把超时调到大于保活间隔，见[反向代理与 HTTPS](/deployment/nginx)。

## 推送方法

| 方法 | Hub | 谁发 | 内容 |
| --- | --- | --- | --- |
| `ForceLogout` | 通知 | Identity | 会话被吊销（强制下线、改密、锁定、停用、删除），带给用户看的原因 |
| `ReceiveNotification` | 通知 | Notification、Identity | 发布或提醒时按接收人推送；Identity 的安全通知（别处登录、强制下线等）也经它推给本人的端 |
| `TaskProgress` | 通知 | Files、Notification | 导出、导入任务与通知发布的进度，只推给发起人，见下文[任务进度](#任务进度) |
| `UserSettingChanged` | 通知 | Identity | 个人设置在其他设备上改了（偏好、收藏、看板布局跨端同步） |
| `ReceiveChatMessage` 等 | 聊天 | Chat | 消息、撤回、编辑、回应、已读位、会话变更、正在输入、通话与助手的流式输出，见[在线聊天](./chat) |

方法清单由 `contracts export` 一并导出为 `frontend/contracts/realtime.json`，前端生成 `packages/contracts/realtime.ts`。载荷是各包自己的记录，按各包的源生成序列化上下文序列化（枚举按名称）。

### 立即推送

`SendNowAsync` 给不落库的瞬时事件（正在输入、助手的流式增量）：不等提交、不随回滚撤回。操作都有工作单元，但事务到第一次写入才开：写入之前可以立即推送，事务开了之后调用即抛出 `InvalidOperationException`——防止把还没提交的数据推出去。

### 强制下线

吊销会话时先推 `ForceLogout`，再经 `IRealtimePush.DisconnectAsync`（发出时机同 `SendAsync`）把连接移出全部组、宽限 2 秒后断开，任一 Hub 上的连接都算。宽限是为了让先发出的 `ForceLogout` 还来得及送到：长轮询要等下一次轮询取走，所以宽限里放行这条连接自己的轮询，发消息与新建连接照样返回 401。本人退出登录（`auth.logout`）不推 `ForceLogout`，只断开这个会话的连接。

## 任务进度 {#任务进度}

`TaskProgress` 的载荷是 Contracts 的 `TaskProgressPayload`，推给发起人在任务那一侧的连接（`UsersIn(side, [发起人])`），前端灵动岛按 `taskId` 复用同一条，进行中常驻，成功或失败后自动收起。

| 字段 | 说明 |
| --- | --- |
| `taskId` | 任务标识：导出是 `export:<任务 ID>`，导入是 `import:<任务 ID>`，通知发布是 `notification-publish:<trace-id>` |
| `label` / `detail` | 文案与副文本，服务端按发起人提交时的区域翻好 |
| `state` | `loading`、`success` 或 `error` |
| `progress` | 进度 0 到 100，为空是不确定态 |
| `link` | 点击跳转的路由（导出中心、通知公告）；导入没有 |

| 任务 | 什么时候推 | 怎么发出 |
| --- | --- | --- |
| 导出 | 领到任务（进度 0）；每写一千行或到 99%；完成（点击去导出中心）；失败（失败原因） | 随写任务表的那次调用提交后发出，失败走独立的短事务后立即发出 |
| 导入 | 读完文件与每批之后；完成或失败 | 同上 |
| 通知发布 | 开始（不确定态）；成功（接收人数，点击去通知公告）；失败（失败原因） | 成功随提交发出；开始与失败由工作单元之外的 `PublishProgressMiddleware` 立即发出，回滚与异常都会收尾 |

## 在线状态 {#在线状态}

`IRealtimePresence` 的用处：

- 在线用户页（`sessions.list`）标出实时在线的会话；
- 工作台的在线设备、访问概况小组件；
- 在线聊天的会话列表、成员与选人带在线状态，通话只给此刻在线的人响铃。

任一 Hub 上的连接都算在线。

用户在某一侧的第一条连接到了、最后一条断了，Realtime 各发一条消息 `basicapp.realtime.presence-changed`（载荷只有用户，信封带侧；直接发布、不经发件箱），订阅的包据此把变化推给相关的人（Chat 就是这样更新会话列表的在线点）。消息不带「上线还是离线」：投递至少一次、可能乱序，订阅方读处理时的状态。

离线留一段宽限（`BasicApp:Realtime:Presence:OfflineGrace`，缺省 8 秒，写成 `hh:mm:ss`，写错启动即失败）：宽限之内又连上的（刷新页面、断线重连）不发离线，别人看到的不闪；回来的那一下照发一条，让空档里读到离线的人纠正。发布只看本实例的连接、尽力而为：失败只记日志，停机时还在宽限里的离线不再发，各处读到的状态以接口为准。

## 跨实例 {#跨实例}

宿主配了 Redis（绑定 `cache`）即以跨实例（`scaleOut`）装配 Realtime，没配全部在本实例内。部署时怎么配见[多实例集群](/deployment/cluster)，这里讲功能语义：

| 方面 | 不配 Redis | 配了 Redis |
| --- | --- | --- |
| 推送与组 | 进程内：只送到本实例上的连接 | SignalR 接 Redis 背板：一个实例发出的推送送到各实例上同组的连接。背板用自己的连接，配置与账号取宿主的 Redis 缓存配置，频道带同一键前缀（`XiHan:Caching:Redis:KeyPrefix` + `realtime:`） |
| 在线状态 | 本实例的连接登记 | 每个实例把自己的连接快照写进共享缓存（`realtime:presence:node:<实例>`），连接变化即重写，每 15 秒心跳续期、45 秒没续即过期；实例名册 `realtime:presence:nodes` 记各实例。读在线状态时汇总名册里未过期实例的快照 |
| 强制下线 | 移出组后断开本实例的连接 | 本实例的连接直接断开；别的实例上的连接经背板移出全部组（之后的推送不再送到），再以广播订阅 `basicapp.realtime.disconnect` 通知各实例断开自己的连接 |

断开的广播要经消息代理。只配了 Redis 缓存、没配消息代理（RabbitMQ 或 Redis Streams）时，消息在进程内，广播只到本实例：别的实例上被吊销的连接只是被移出全部组、不再收到推送，等客户端收到 `ForceLogout` 自行断开或令牌过期。这是写明的语义，不是兜底；要立即断开，配一个消息代理。

写共享缓存失败只记 Warning，在线状态等下一次心跳修复，不影响连接本身。实例挂掉时它的快照最迟 45 秒后从汇总里消失，这段时间里它上面的用户仍显示在线。

## 进阶与大型项目建议

- **推送只放「通知」，不放「数据」**。载荷带 ID 与少量摘要，前端收到后按需调操作取完整数据；这样推送丢了也只是晚一点看到，权限也只在操作里判一次。
- **选对受众**。广播给整个租户（`Side`）的推送在大租户里会扇出很多条，能定向到用户或会话就定向。
- **连接数与负载均衡**。长连接按实例分布，扩容后旧连接不会自动迁移；滚动发布时客户端会断线重连，前端已有重连与令牌刷新（见[前端实时通信](../frontend/realtime)）。负载均衡对 WebSocket 不需要粘性会话，回退到长轮询时需要。
- **背板与缓存共用一个 Redis**。量大时背板的发布订阅流量与缓存读写会互相影响，可以给它们分开实例——那需要另配 Redis 连接，目前背板固定取缓存的配置。
- **在线人数是近似值**。多实例下由各实例快照汇总，有秒级延迟；需要精确计数的业务不要依赖它。

## 扩展与二次开发

- **在自己的包里推送**：注入 Contracts 的 `IRealtimePush`，方法名用本包定义的常量，载荷用本包源生成上下文的 `JsonTypeInfo`。消费方 `IEnumerable<IRealtimePush>` 注入或判空，Realtime 没装时不推。
- **新增推送方法**：方法名加进 Hub 登记的 `methods` 列表（通知 Hub 的在 Contracts 的 `RealtimeMethods.All`），再 `contracts export` 与 `pnpm gen:contracts`，前端即可按生成的名字订阅。
- **新增 Hub**：继承 `RealtimeHub`，`AddRealtimeHub<THub>(路径, 推送方法, 可调方法)`；可调方法里做权限判断（Hub 绕过内核管道，不经操作的授权阶段）。要按业务对象分组时用 `JoinGroupAsync`，推送用 `RealtimeAudience.HubGroups`。
- **订阅在线状态变化**：`AddMessageHandler<THandler>(Topics.RealtimePresenceChanged)`，处理时经 `IRealtimePresence` 读当前状态，不要依赖消息到达的顺序。

## 常见问题

**推送收不到？**
先看操作是否成功提交（回滚的推送会被丢弃）；再看受众是否对：`UsersIn` 的侧与用户当前所在的侧要一致。多实例没配 Redis 时，只有处理请求的那个实例上的连接收得到。

**为什么在事务里调 `SendNowAsync` 会抛异常？**
事务开了之后，立即推送可能把还没提交的数据推出去。改用 `SendAsync`，或把瞬时推送放在第一次写入之前。

**用户被强制下线了，另一台服务器上的页面还开着？**
没配消息代理时断开的广播到不了别的实例，那条连接只是不再收到推送；客户端收到 `ForceLogout` 后会自行退出。

## 延伸阅读

- [在线聊天](./chat) · [消息通知](./messaging) · [统一认证](./authentication) · [缓存与异步](./caching)
- [前端实时通信](../frontend/realtime) · [WebSocket 与 SignalR](/concepts/realtime) · [多实例集群](/deployment/cluster)
