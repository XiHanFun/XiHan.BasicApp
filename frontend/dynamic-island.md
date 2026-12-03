来源：https://basicapp.docs.xihanfun.com/frontend/dynamic-island

# 灵动岛

灵动岛是屏幕顶部正中常驻的深色胶囊，用来呈现进行中的任务、刚完成的结果和需要一直看得见的状态（网络或实时连接断开、模仿登录）。组件 `DynamicIsland` 挂在 `App.vue`，调用方只经 `~/composables` 的几个函数往岛上放「活动」，不碰组件本身。

## 概念

### 解决什么问题

中后台里有一类反馈既不是一句话的结果，也不值得弹窗打断：导出正在生成、文件正在上传、设置正在同步、实时连接断了、当前处于模仿登录。用轻提示（toast）报它们，要么一闪而过看不到进度，要么反复弹出刷屏；用对话框又会挡住操作。

灵动岛把这类反馈收进一个固定位置：进行中的事显示进度与已用时，结束时就地变成结果，多条同时发生时叠在一起，用户想看细节时展开面板。它不抢焦点、不挡操作，也不会因为同一件事反复推进而刷屏（同一个 `id` 只更新同一条）。

### 和其他反馈方式怎么选

| 反馈 | 适用 | 不适用 |
| --- | --- | --- |
| 灵动岛 | 有过程的事（进度、已用时）、要一直看得见的状态、带头像或内容块的消息 | 需要用户立即决定的事；表单校验错误 |
| 轻提示 `toast` | 一次操作的即时结果（「已保存」） | 长任务进度；要保留一段时间的状态 |
| 通知卡片 `notification` | 站内通知推送、带标题与摘要的消息 | 自己发起的操作结果 |
| 对话框 `dialog` / `confirmDanger` | 需要确认或必须读完的内容 | 不需要用户回应的反馈 |

岛上已经有的活动：网络断开、实时连接断开超过 12 秒（恢复时提示已恢复）、模仿登录、偏好·收藏·页面设置的同步、列表页导出、文件库上传、个人资料里的头像上传、聊天新消息（不在聊天页时），以及服务端推送的后台任务进度。

### 可以关掉

偏好设置「外观 → 交互 → 灵动岛」可以关掉它：关掉后进行中与常驻状态不再出现，成功、失败与信息改由轻提示呈现。只在岛上显示、又不能丢的状态要自己留退路：模仿登录在岛关掉时退回顶部横幅。

## 三种呈现

一件事在岛上叫一条**活动**。同一条活动有三种呈现，各区放什么由调用方给的字段决定：

<FeUiIslandViewsDiagram />

| 呈现 | 何时出现 | 分区 |
| --- | --- | --- |
| 胶囊 | 一直在：最新的消息，没有消息时是最近的进行中或常驻状态 | 左侧 `leading`、中间标题、右侧 `trailing`；同时有多条进行中时胶囊撑到最宽、标题改为「N 个任务进行中」；压在最前一条后面的消息超过两条时，右端显示后面的条数 `+N` |
| 卡片 | 有新内容时自动短暂展开（约 2.6 秒）后收回胶囊；鼠标停在卡片上时不收回 | 首行 `leading`、标题与 `trailing`；其下 `detail`（最多两行）、内容块 `blocks`、进度与操作 `actions` 铺满整宽 |
| 面板 | 鼠标停在胶囊上展开、移开收起；触屏点按、键盘聚焦胶囊后按 Enter 也能展开，Esc、点外部或 Tab 出岛收起 | 每条与卡片同一套分区，`detail` 完整显示，进行中的显示已用时，非常驻的在悬停或聚焦时露出移除钮 |

多条消息同时到达时在胶囊后方叠起来，最新的在最前；同时存活的消息最多 5 条，再来就丢最旧的。面板展开或鼠标停在岛上期间消息不倒计时，之后重新计时。

## 状态流转

<FeUiIslandStateDiagram />

| 函数 | 用途 |
| --- | --- |
| `islandStart(id, label, init?)` | 开始一条活动，缺省进行中；返回句柄推进到终态 |
| `islandStatus(id, label, init?)` | 常驻状态，不自动消失，缺省信息态；经句柄的 `success` / `info` / `dismiss` 收尾 |
| `applyServerTaskProgress(payload)` | 服务端 `TaskProgress` 推送的后台任务进度，由实时通信接好，页面不用调 |

同一个 `id` 复用同一条：再调一次即更新这一条，不新增。`id` 建议带业务前缀与对象标识（如 `export:submit`、`files:upload:<文件名>:<大小>`），既能让同一件事只占一条，又不会让两件不相干的事互相覆盖。

句柄的方法：

| 方法 | 说明 |
| --- | --- |
| `update(label)` | 只换标题，保持进行中 |
| `patch(fields)` | 合并更新任意字段，省略的字段沿用原值 |
| `setProgress(n)` | 设进度 0-100（越界夹到两端），保持进行中 |
| `success(label?, fields?)` | 成功，停留 1.6 秒后消失 |
| `error(label?, fields?)` | 失败，停留 3.2 秒后消失 |
| `info(label?, fields?)` | 信息，停留 2.4 秒后消失；带 `persistent: true` 则常驻 |
| `dismiss()` | 立即移除 |

终态缺省清掉常驻标记（如「网络已恢复」短暂展示后消失）；`info` 不写 `persistent` 时沿用原来的值。

## 快速开始

```ts
import { islandStart } from '~/composables'

const task = islandStart('report:export', t('report.exporting'), { icon: 'lucide:download', progress: 0 })
try {
  task.setProgress(40)
  // …
  task.success(t('report.exported', { n: total }), {
    actions: [{ key: 'open', label: t('report.open'), icon: 'lucide:folder-open', handler: openFolder }],
  })
}
catch {
  task.error(t('report.export_failed'))
}
```

只想报一条带内容的消息（不经过进行中）时，开始后立即收尾：

```ts
islandStart(`chat:msg:${conversationId}:${messageId}`, sender, {
  leading: { type: 'avatar', name: sender },
  detail: preview,
  link: '/chat',
}).info()
```

## 字段

| 字段 | 说明 |
| --- | --- |
| `state` | `loading` / `success` / `error` / `info` |
| `detail` | 副文本：卡片里最多两行，面板里完整显示 |
| `icon` | 缺省指示器上的图标：进行中画在进度环中心，终态替换状态图标 |
| `progress` | 进度 0-100；省略即不确定态（旋转弧环） |
| `leading` | 胶囊左侧与卡片、面板首行标题前的小件，缺省是状态指示器 |
| `trailing` | 胶囊右侧与卡片、面板首行末尾的小件，缺省在进行中且有进度时显示百分比（只在胶囊上） |
| `blocks` | 正文下方的内容块，自上而下 |
| `actions` | 操作按钮：`{ key, label, icon?, tone?, handler, keepOpen? }`，`tone` 取 `neutral` / `brand` / `danger`，点击后缺省移除这一条，`keepOpen: true` 则保留 |
| `actionLayout` | `inline` 一行带字的按钮（缺省），`bar` 底部等宽的图标栏（读屏念 `label`） |
| `alert` | 有新内容时是否自动展开成卡片，缺省带 `detail` 或 `blocks` 时展开 |
| `elapsed` | 进行中时面板里是否显示已用时，缺省显示 |
| `dismissible` | 面板里能否手动移除，缺省非常驻的都能 |
| `duration` | 终态停留的毫秒数，改写上面的缺省值 |
| `link` / `onClick` | 点卡片或面板里这一条时跳转的应用内路径，或执行的回调（二选一） |
| `persistent` | 常驻，不自动消失；`islandStatus` 自动带上 |

### 两侧小件

`leading` 与 `trailing` 放得下一个图标、一枚头像、一个小环或一小段字，胶囊、卡片与面板三处用同一份：

| `type` | 字段 | 呈现 |
| --- | --- | --- |
| `icon` | `icon`、`tone?` | 图标 |
| `avatar` | `name`、`avatar?` | 用户头像（`avatar` 是文件主键或直链），没有图时显示名字的前两个字 |
| `ring` | `value?`、`max?`、`icon?`、`tone?` | 进度环，`value` 省略即旋转；环心可放图标 |
| `text` | `text`、`tone?` | 一小段字，如 `3/8`、`12%` |
| `elapsed` | — | 自活动开始起的计时，读作 `m:ss` |
| `custom` | `component`、`props?` | 调用方自己的组件 |

`tone` 取组件库的语气：`neutral`、`brand`、`success`、`warning`、`danger`、`info`。没写 `leading` 时左侧是状态指示器，带状态色，成功、失败与信息在胶囊上还有一枚实心圆底；常驻状态不画圆底。

### 内容块

`blocks` 自上而下排在卡片与面板里每一条的正文下方：

| `type` | 字段 | 呈现 |
| --- | --- | --- |
| `text` | `text` | 一段说明 |
| `metric` | `value`、`unit?`、`caption?`、`accessory?` | 大号数值与单位，下方说明，右侧可挂一枚小件（如 `ring` 画目标完成度） |
| `progress` | `value`、`max?`、`label?`、`valueText?`、`tone?` | 线形进度，上方左侧名称、右侧取值（缺省百分比） |
| `list` | `items: { key, label, leading?, value?, progress?, tone? }[]` | 列表：行首小件、名称、右侧取值，给了 `progress` 就在行下画一条进度 |
| `grid` | `items: { key, label, icon?, value }[]` | 等宽网格：每格自上而下是标题、图标、取值 |
| `media` | `src`、`alt` | 图片，按 16:9 裁切 |
| `custom` | `component`、`props?` | 调用方自己的组件 |

```ts
islandStatus('fleet:car', t('fleet.car.title'), {
  leading: { type: 'icon', icon: 'lucide:car' },
  trailing: { type: 'text', text: t('fleet.car.parked') },
  blocks: [
    { type: 'metric', value: 323, unit: 'km', caption: t('fleet.car.updated_at', { time }) },
    { type: 'progress', value: 76, label: t('fleet.car.battery'), tone: 'success' },
  ],
  actionLayout: 'bar',
  actions: [
    { key: 'lock', label: t('fleet.car.lock'), icon: 'lucide:lock', keepOpen: true, handler: lock },
    { key: 'charge', label: t('fleet.car.charge'), icon: 'lucide:zap', keepOpen: true, handler: charge },
  ],
})
```

（上例是一个演示用的常驻状态，`fleet` 不是本应用的模块。）

## 服务端任务进度

后端的后台任务（导出、导入等）经实时通信的 `TaskProgress` 推送进度，布局里的 `useSignalRIntegration` 收到后交给 `applyServerTaskProgress`：以 `server:<taskId>` 为 `id`，`state` 不是 `success` / `error` / `info` 时都当进行中；带 `link` 的点一下跳到结果页。服务端怎样推送见[后端实时通信](../backend/realtime#任务进度)。

刷新页面后只恢复服务端进行中的任务（存在 `sessionStorage`，等推送续上），本地活动随页面结束。

## 约定

- 文案走 `t()`，岛不替调用方翻译；切换语言后要以同一个 `id` 再调一次更新文案。
- `custom` 组件在深色底上渲染，颜色取 `--xh-*` 语义令牌即随岛的深色墨域；它自己管交互，整条点击不覆盖它。胶囊本身是一枚按钮，胶囊上的 `custom` 只做展示。
- 调用方的组件放进来时被标成非响应式，`props` 变了要经 `patch` 重新给。
- 岛的毛玻璃只取 `--app-glass-backdrop`，减少透明度与高对比度下退回实心（见[布局与主题](./theme#玻璃拟态)）。
- 只在岛上显示、不能丢的状态，关掉灵动岛后要有自己的退路。

## 进阶与大型项目建议

- **一件事一条**：长任务从开始到结束都用同一个句柄推进，不要每一步新建一条；并发的多件事各用各的 `id`。
- **结果要能找回**：岛上的消息几秒就消失，重要的结果（导出文件、审批结论）同时进收件箱或结果页，岛上只放入口（`link` 或操作按钮）。
- **别把岛当日志**：高频的小事件（每收到一条推送都报一次）会把真正重要的消息挤掉；合并后再报，或只在用户不在对应页面时报（聊天就是这样做的）。
- **常驻状态要成对**：`islandStatus` 开了就要在条件解除时收尾，否则会一直挂着；把句柄存在负责这件事的模块里，在卸载或条件变化时 `dismiss()`。

## 扩展与二次开发

- **模块里报进度**：直接 `import { islandStart, islandStatus } from '~/composables'`，不需要登记。
- **后台任务**：后端经实时通信推 `TaskProgress`，前端不用写代码；载荷字段见 `~/composables` 的 `ServerTaskProgressPayload`（`taskId`、`label`、`detail`、`state`、`progress`、`link`）。
- **自定义呈现**：小件与内容块都有 `custom`，放自己的组件；组件只取语义令牌、不改岛的外框。
- **关掉时的兜底**：岛关掉后，终态经 `configureDynamicIsland` 注入的消息出口转成轻提示，这一层由 `DynamicIsland` 组件接好，调用方不用分支判断。

## 常见问题

**`islandStart` 之后消息一直挂着不消失？**
`islandStart` 只建条目，缺省是进行中；要靠句柄的 `success` / `error` / `info` 置终态才会安排移除。

**同一会话的几条聊天消息只显示了一条？**
`id` 只按会话取，后来的消息复用了同一条（更新而非新增）。`id` 里带上消息标识。

**关掉灵动岛后导出进度看不到了？**
关掉后进行中的状态静默，只在完成或失败时给轻提示。需要进度时打开灵动岛，或到导出结果页查看。

## 延伸阅读

- [实时通信](./realtime) · [常用组件](./components) · [布局与主题](./theme)
