来源：https://basicapp.docs.xihanfun.com/mastery/chat

# 聊天与音视频通话

系统自带一套站内即时通讯：单聊、群聊、跟着组织架构走的部门群、和 AI 助手对话，还有语音通话、视频通话与屏幕共享。它默认开启，不用另外部署聊天服务器。

## 开始聊天

入口有两个：顶栏的聊天按钮打开浮动面板，「消息中心 › 在线聊天」是整页。点「发起聊天」选一种会话：

| 会话 | 谁能进 | 特点 |
| --- | --- | --- |
| 单聊 | 任意两个人 | 两人之间只有一个会话，谁发起都一样 |
| 群聊 | 群主与管理员拉人 | 可转让群主、设管理员、禁言、发公告、解散 |
| 部门群 | 本部门的成员 | 进出部门自动进出群，群主就是部门负责人，名称随部门 |
| AI 助手 | 自己 | 要先[配好助手](/mastery/ai) |

消息支持文本、图片、文件和最长 60 秒的语音，可以回复、表情回应、置顶、搜索、逐条或合并转发。自己发的消息 2 分钟内能撤回，文本 5 分钟内能编辑。

聊天按租户隔离：租户的人只能和同租户的人聊，平台账号只能和平台账号聊。

想一个人先试试，用两个浏览器（或一个开无痕窗口）登录两个平台账号，互发一条，对面不刷新就能看到。要刷新才出来的，是实时推送没连上，多半是反向代理没有转发 `/hubs/`，见[Nginx 与 HTTPS](/engineering/nginx)。

## 看不到聊天，或者只能看不能发

按权限码查。聊天有 7 个，平台和租户都能授：

| 权限码 | 管什么 |
| --- | --- |
| `chat.chat-conversations.read` | 看到聊天入口、打开会话；没有它，整个聊天都不出现 |
| `chat.chat-messages.read` | 看消息、搜索、下载附件 |
| `chat.chat-messages.send` | 发送、撤回、编辑、转发、上传附件 |
| `chat.chat-conversations.manage` | 建群与管理群 |
| `chat.chat-calls.read`、`chat.chat-calls.call` | 接打电话，两个一起给 |
| `chat.chat-audit.read` | 聊天审计 |

::: warning 租户管理员也发不了消息
内置的免费版、基础版、专业版套餐只放行聊天的「读」，所以持有全部权限的管理员也发不出去。在「租户管理 › 套餐管理」点「权限白名单」，把发送、管理与通话的权限码放行，见[套餐与配额](/advanced/edition)。
:::

## 设置敏感词、保留天数与通话人数

在「平台管理 › 系统设置 › 参数配置」里改 `chat.policy`，值是一段 JSON：

```json
{
  "retentionDays": 365,
  "sensitiveWords": ["内部代号"],
  "callRingSeconds": 60,
  "callMaxVoiceParticipants": 8,
  "callMaxVideoParticipants": 6
}
```

| 键 | 作用 | 可取范围 |
| --- | --- | --- |
| `retentionDays` | 消息与通话记录保留几天 | 1–3650 |
| `sensitiveWords` | 发送和编辑的正文含有其中任何一个就拒绝，不分大小写 | 词的列表 |
| `callRingSeconds` | 响铃多久没人接算未接听 | 10–300 |
| `callMaxVoiceParticipants` | 语音通话人数上限，含发起人 | 2–12 |
| `callMaxVideoParticipants` | 视频通话与屏幕共享的人数上限 | 2–8 |

- 保留天数只认平台的值，其余几项租户可以建同名参数覆盖。
- 过期的消息每天 4 点由内建作业 `chat.messages.cleanup` 清理，不再被引用的附件一起删掉。
- 值写错时，发消息会报「聊天策略参数 chat.policy 不是合法的 JSON，或其中有取值越界」，清理也停下来。改对就恢复，不会按错误的天数删数据。

## 打电话

单聊里点语音或视频按钮就能呼叫；群聊和部门群里先勾选要邀请的人，其他成员在通话结束前可以自己加入。

音视频在浏览器之间直接传（WebRTC），服务端只管「谁叫了谁、谁接了」和转发建立连接用的信令：

<ModuleChatFlowDiagram />

所以同一个局域网里什么都不用配，跨网络才要在后端配两样：STUN 帮两端找到对方，仍打不通的走 TURN 中继。

```json [appsettings.json]
"BasicApp": {
  "Chat": {
    "Calls": {
      "StunUrls": [ "stun:turn.example.com:3478" ],
      "TurnUrls": [ "turn:turn.example.com:3478?transport=udp" ],
      "TurnSecret": "<密钥>",
      "TurnCredentialLifetime": "01:00:00"
    }
  }
}
```

`TurnSecret` 只留在服务端，浏览器拿到的是按它现签的限时账号。中继服务器怎么装、怎么确认它通了，见[通话中继 TURN](/engineering/turn)。

多人通话是每两个人之间一条连接，人越多每个人的上行带宽压力越大，所以人数上限不宜往上调。

## 电话打不通，看提示查

| 看到的 | 原因 | 怎么办 |
| --- | --- | --- |
| 会话里没有通话按钮 | 缺 `chat.chat-calls.call`，或者这是 AI 助手会话 | 授权，租户还要套餐放行 |
| 无法使用麦克风或摄像头 | 用 `http://` 加 IP 打开的页面，浏览器不给设备；或者点过「拒绝」 | 换成 HTTPS 或 `localhost`，在地址栏里重新允许 |
| 对方不在线，暂时无法接听 | 对方没开着页面。他明明开着，就是他的实时推送没连上 | 照本文开头的办法，先让消息能即时到 |
| 一直「连接中…」，约 30 秒后「没能连上，请检查网络」 | 双方已接通，但两端浏览器之间不通 | 没配 STUN / TURN 就配上；配了的，按 TURN 那篇检查端口和密钥 |
| 通着通着中断了 | 断网超过 8 秒，或者对方关了页面 | 重新打 |
| 后端启动不了，提示 `TurnSecret` is required | 写了 `TurnUrls` 没写密钥 | 补上 |

## 从业务页面打开聊天

在自己的页面上放一个「联系 TA」按钮，点了进到与对方的单聊：

```ts
import { useRouter } from 'vue-router'
import { useChatStore } from '@/modules/chat/store'

const router = useRouter()
const chatStore = useChatStore()

/** 打开与这个用户的单聊，没有就新建 */
async function contact(userId: string) {
  await chatStore.startSingleConversation(userId)
  await router.push('/chat/conversations')
}
```

按钮按 `chat.chat-conversations.read` 控制显示。要由系统给人发提醒，用[消息通知](/advanced/notification)，不要用聊天。

## 审计聊天内容

「消息中心 › 聊天审计」能查到本租户（或平台一侧）的全部消息、通话记录、附件与会话成员，不必是会话成员，解散了的群也看得到。撤回的消息只剩一条记录，正文不保留。这个权限很敏感，只给专门的审计角色。

## 关掉聊天

不需要时在配置里关掉，重启后端。菜单、权限码、接口与顶栏按钮一起消失，已有数据留在库里：

```json [appsettings.json]
"BasicApp": { "Modules": { "Chat": { "Enabled": false } } }
```

## 相关

- 让助手能回答、能查数据：[AI 助手与知识库](/mastery/ai)
- 消息怎么实时推到浏览器：[实时推送](/advanced/realtime)
