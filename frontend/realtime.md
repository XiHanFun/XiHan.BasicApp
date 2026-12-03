来源：https://basicapp.docs.xihanfun.com/frontend/realtime

# 实时通信

前端经 `@microsoft/signalr` 连两个 Hub：后端 Realtime 包的通知 Hub（壳层负责），以及聊天模块自己连的聊天 Hub `/hubs/chat`。两条连接相互独立，都由 `~/composables` 的 `useSignalR` 管理。

## 概念

### 解决什么问题

有些事要由服务端主动告诉浏览器：会话被吊销要立刻下线、新的站内通知要马上弹出、导出进度要实时走、在另一台设备上改的偏好要同步过来、聊天消息要即时到达。靠定时轮询要么延迟高、要么请求多。SignalR 在浏览器与服务端之间保持一条长连接，服务端有事即推；WebSocket、SignalR 是什么、和轮询怎么取舍，见概念篇 [WebSocket 与 SignalR](/concepts/realtime)。

### 推送只是「提醒」，不是数据源

推送不保证送达：断线、休眠、换网络期间错过的推送不会补发。所以本应用的做法是**推送只负责「有事了」，事实以接口为准**：

- 通知以收件箱为准，打开通知中心或刷新时重新拉取；强制阅读与登录弹窗的公告由布局在挂载时经 `inbox.mandatory`、`inbox.popups` 拉取，不依赖推送；
- 聊天每次连上（含重连）都重取在线状态，并经 `chat-calls.active` 与服务端对一遍通话；
- 后台任务的结果在导出中心等结果页，灵动岛上的进度只是方便看。

自己写推送处理时照这个原则：收到推送可以直接更新界面，但页面重新进入或重连后要能从接口拿回完整状态。

### 什么时候不用

- 一次请求就能拿到结果的操作，直接调接口，不要「先请求、再等推送」。
- 需要可靠投递的业务消息（审批待办、系统通知）先落库，推送只做提醒。
- 只有当前页面关心、几分钟刷新一次也无妨的数据（统计图表），定时刷新更简单。

## 连接

| 项 | 说明 |
| --- | --- |
| Hub 路径 | 通知 Hub 取 `VITE_REALTIME_HUB`（仓库缺省 `/hubs/notification`），留空即不建实时连接；地址前缀取 `VITE_API_BASE_URL`，去掉末尾的接口前缀 `VITE_API_PREFIX`（缺省 `/api`） |
| 开发代理 | Vite 把 `/hubs` 以 WebSocket 代理到后端 |
| 传输 | WebSockets，退到 Server-Sent Events、长轮询 |
| 认证 | `accessTokenFactory` 带当前访问令牌；后端只在 `/hubs` 前缀下从查询串 `access_token` 读令牌（WebSocket 与 SSE 带不了请求头） |
| 管理 | `useSignalR(hubPath)`：按 Hub 路径各持一条全局单例连接，订阅与重连互不干扰 |

### 重连与令牌

<FeUiRealtimeLifecycleDiagram />

- 没有令牌时不发起连接；登录后连接，令牌清除即断开并销毁监听；
- 断线后自动重连：1 秒、2 秒、5 秒、10 秒、之后每 30 秒；令牌已清除（已登出）即放弃；
- 自动重连之外，建连失败或连接断开期间每 15 秒再尝试一次建连（连接正在自动重连时这一次什么都不做）；
- negotiate 返回 401（令牌过期）时借道 auth store 的统一刷新重试一次；刷新失败即清会话，重连随之停止；
- 新建连接时把已注册的事件监听重新绑上，订阅方不用关心连接换没换过；
- 通知 Hub 持续断开超过 12 秒才在[灵动岛](./dynamic-island)提示断开（自动重连期间的瞬断不提示），恢复后提示已恢复。

## 推送方法

方法名来自生成的 `~/contracts`（`realtime.ts` 的 `RealtimeMethods`，由后端 `contracts export` 导出的 `realtime.json` 生成），不手写字符串。通知 Hub 的推送由布局里的 `useSignalRIntegration` 处理：

| 方法 | 前端处理 |
| --- | --- |
| `ForceLogout` | 会话被吊销：载荷带 `targetSessionIds` 时只处理本会话；断开连接、清会话，弹窗提示原因，确认后退出 |
| `ReceiveNotification` | 右下角通知卡片（纯文本摘要，5 秒）、提示音，并通知顶栏的通知中心刷新；偏好里开了桌面通知、页面又看不到（窗口最小化、切到别的标签页）时另发系统通知 |
| `TaskProgress` | 导出等后台任务进度，显示在[灵动岛](./dynamic-island)（`applyServerTaskProgress`） |
| `UserSettingChanged` | 同一用户在其他设备上改了设置：偏好与收藏按 `settingKey` 实时应用；页面设置（`scene = Page`：列设置、搜索设置、条件预设、看板布局）按页面码分发给已打开的页面，关着对应同步开关的部分不应用；载荷带 `sourceClientId`，本端据此忽略自己的回显 |

后端什么时候推、推给谁，见[后端实时推送](../backend/realtime)。

## 聊天

聊天模块（`src/modules/chat`）经壳层扩展在布局里建立 `useSignalR(RealtimeHubs.Chat)`，持有会话读权限（`chat.chat-conversations.read`）才连：

| 方向 | 方法 | 前端处理 |
| --- | --- | --- |
| 推送 | `ReceiveChatMessage`、`ChatMessageRecalled`、`ChatMessageEdited`、`ChatReactionChanged` | 按会话内序号 `seq` 并入消息流，重复到达的不覆盖已有那条；别人发来的消息不在当前会话时响提示音（与站内通知的音不同），不在聊天页时上灵动岛，页面看不到时发系统通知；免打扰的会话都不提醒。未读合计写在页面标题前面 |
| 推送 | `ChatReadPositionChanged` | 已读位只前移，群消息的已读人数按序号比 |
| 推送 | `ChatConversationChanged` | 按变更类型刷新会话列表、成员与群信息 |
| 推送 | `ChatTyping` | 显示「正在输入」4 秒 |
| 推送 | `ChatPresenceChanged` | 改写那个人的在线状态；头像的在线点、单聊的「在线 / 离线」与群成员的在线人数随之变。连接连上时（断线重连，或会话列表在连接建好之前就读了）重取会话列表与当前会话的成员 |
| 推送 | `ChatAssistantDelta`、`ChatAssistantCompleted` | 助手流式回复：增量立即推给本人，结束或失败时收到完成，失败带 `errorCode` 与 `error` |
| 推送 | `ChatCallChanged` | 通话此刻的样子：等自己答复的来电出卡片并连着响铃声，页面看不到时另发一条挂着不消失的系统通知，自己在里面的按参与者对齐与各人的媒体连接，结束了收场；在别处接听的只停铃；群通话另记到会话名下，供会话顶上的横幅用 |
| 推送 | `ChatCallSignal` | 对端转来的信令（会话描述、ICE 候选，麦克风、摄像头与屏幕共享的开关）；只有占着这通电话的页签处理，按发来的人交给与他的那条连接 |
| 调用 | `JoinConversation` / `LeaveConversation` | 打开与离开会话时进出会话组 |
| 调用 | `Typing` | 输入时节流，3 秒至多调用一次 |
| 调用 | `CallSignal` | 通话中把本端的信令交给对端：会话描述与候选指给一个人，开关状态发给通话里的所有人 |

客户端可调的方法名来自生成的 `RealtimeInvocations`。会话列表与消息里的时间按应用时区显示，「今天 / 昨天」也按应用时区的日历日算。附件与群头像经 `chat-messages.presign` 凭会话换签名地址，不走通用文件的签名。

语音与视频通话的媒体走浏览器原生的 WebRTC，不经 Hub；通话状态在 `call/call-store.ts`，与每个人之间的媒体连接在 `call/call-session.ts`（一人一条，各留麦克风、摄像头、屏幕三个轨道位），来电卡片与通话窗是壳层浮层 `integration/AppChatCall.vue`（一人一格是 `integration/ChatCallTile.vue`），群里点名邀请的对话框是 `components/ChatCallInviteDialog.vue`。每次连上（含重连）都调 `chat-calls.active` 与服务端对一遍：还在等自己答复的来电认回来，断线期间结束了的收场，正开着的群会话里的通话重取。规则见[在线聊天](../backend/chat#语音与视频通话)。

## 订阅推送

```ts
import { useSignalR } from '~/composables'
import { RealtimeHubs, RealtimeMethods } from '~/contracts'

const signalR = useSignalR(RealtimeHubs.Notification)
const handler = (payload: unknown) => { /* … */ }
signalR.on(RealtimeMethods.ReceiveNotification, handler)
// 离开时
signalR.off(RealtimeMethods.ReceiveNotification, handler)
```

`useSignalR` 返回 `connection`、`connected`、`start`、`stop`、`destroy`、`on`、`off`、`invoke`；签名以 `packages/composables/useSignalR.ts` 为准。

| 成员 | 说明 |
| --- | --- |
| `connected` | 是否已连上（响应式）；重连中为假 |
| `on(method, handler)` | 订阅；连接还没建好也可以先订，建连时会绑上 |
| `off(method, handler?)` | 取消订阅；不给 `handler` 即取消这个方法的全部订阅 |
| `invoke(method, ...args)` | 调用 Hub 方法；未连接时抛错，调用方自行处理 |
| `start` / `stop` / `destroy` | 建连、断开、断开并清掉全部订阅；由布局与模块的集成钩子调用，页面不要调 |

连接由布局与模块的集成钩子负责建立，页面只订阅、并在离开时取消。

## 关掉或裁剪

- **整个关掉通知 Hub**：构建时把 `VITE_REALTIME_HUB` 留空，不建连接、不起重连定时器；强制下线、站内通知卡片、任务进度与设置的多端同步随之失效，通知仍可在收件箱里看到。
- **关掉聊天连接**：关掉聊天模块（`BasicApp:Modules:Chat:Enabled`），或不给用户会话读权限。
- **提示音与系统通知**：偏好设置「通用」里的「消息提示音」与「桌面通知」；桌面通知还要浏览器允许本站发通知，换一个浏览器要重新允许。

## 进阶与大型项目建议

- **多实例要背板**：后端多实例部署时推送要经 Redis 背板分发，否则连在另一台实例上的用户收不到，见[后端实时推送 › 跨实例](../backend/realtime#跨实例)。
- **反向代理要放行 WebSocket**：`/hubs` 前缀要转发 `Upgrade` 与 `Connection` 头、调大空闲超时，否则会退到长轮询或频繁断线，见[WebSocket 与 SignalR › 反向代理](/concepts/realtime#反向代理)。
- **滚动发布会让所有人断线重连**：前端已有分级重连与令牌刷新；发布时避免在短时间内反复重启实例，重连请求会集中打到剩下的实例上。
- **处理函数要幂等**：重连、多标签页与服务端重试都可能让同一件事到达两次；按业务主键或序号去重（聊天按 `seq`、任务进度按 `taskId`），不要假设只来一次。
- **推送量大的场景先合并**：每条推送都会触发界面更新；高频事件（进度、正在输入）在服务端节流或合并后再推，前端只渲染最新值。

## 扩展与二次开发

给自己的模块加一种推送，按契约从后端走到前端：

1. 后端在推送方法清单里登记方法名与载荷，由业务在提交后推送（见[后端实时推送](../backend/realtime)）。
2. 导出契约并重新生成：后端 `contracts export`，前端 `pnpm gen:contracts`，生成物与后端改动同一提交。
3. 前端在模块里写一个集成钩子订阅它，经 `registerShellExtension({ integrations: [useXxxIntegration] })` 在模块 `setup.ts` 里登记；集成钩子在布局 `setup` 顶层运行，可以用组件生命周期，卸载时取消订阅。
4. 页面只需要读模块 store 的状态，不直接订阅；需要「页面打开时才关心」的推送，在页面里 `on`、卸载时 `off`。

需要一条独立的 Hub（像聊天那样有自己的组与调用）时，后端新增 Hub 并登记路径，前端以生成的 `RealtimeHubs.<名>` 调 `useSignalR`，在集成钩子里照通知 Hub 的做法管理建连、重连兜底与令牌变化。

## 常见问题

**开发时连不上、控制台报 negotiate 失败？**
核对后端是否在跑、`VITE_REALTIME_HUB` 是否为 `/hubs/notification`，以及 Vite 代理的 `/hubs` 是否指向后端；开发环境下连接失败会在控制台打印 Hub 地址与错误。

**部署后一直是长轮询？**
反向代理没有放行 WebSocket 升级；按上面的建议补 `Upgrade`、`Connection` 头。

**断网恢复后通知没补上？**
推送不补发；打开通知中心会重新拉取收件箱。

**`invoke` 报「未连接」？**
连接还没建好或正在重连。调用方要捕获错误并降级（如聊天的「正在输入」直接忽略），不要无限重试。

## 延伸阅读

- [后端实时推送](../backend/realtime) · [在线聊天](../backend/chat) · [消息通知](../backend/messaging)
- [WebSocket 与 SignalR](/concepts/realtime) · [灵动岛](./dynamic-island)
- [ASP.NET Core SignalR JavaScript 客户端](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/javascript-client)
