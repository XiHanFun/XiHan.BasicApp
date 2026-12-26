来源：https://basicapp.docs.xihanfun.com/mastery/dynamic-island

# 灵动岛

上传、导出、同步这类要等一会儿的事，进度显示在屏幕顶部中间的一枚小胶囊里。它不挡操作，换页面也还在；同时有几件事时，点开就能看到全部。

想先看看效果，到「文件管理」页传一个大文件。前端一个函数就能用上，后端的后台任务也能把进度推到这里。

## 显示一段进度

开始时拿到一个句柄，过程中更新它，最后告诉它成功还是失败：

```ts
import { islandStart } from '~/composables'
import { uploadFile } from '~/files'

async function upload(file: File) {
  const task = islandStart(`demo:upload:${file.name}`, '正在上传', {
    detail: file.name, // 副标题
    icon: 'lucide:upload',
    progress: 0, // 不写就是一直转圈
  })
  try {
    await uploadFile(file, { onProgress: percent => task.setProgress(percent) })
    task.success('上传完成')
  }
  catch (error) {
    task.error('上传失败', { detail: (error as Error).message })
  }
}
```

第一个参数是这件事的 ID：同一个 ID 再次调用，更新的是原来那条，不会多出一条。所以同类的几件事要能并排显示，ID 里就得带上能区分的东西，这里用的是文件名。

::: warning
每一次 `islandStart` 都要走到 `success`、`error`、`info` 或 `dismiss`，出错的分支也一样，否则胶囊会一直转下去。
:::

成功的消息停 1.6 秒，信息 2.4 秒，失败 3.2 秒，用 `duration` 可以改。鼠标停在上面时不计时。文件管理页的上传就是这样写的，看 `src/modules/files/views/library/index.vue` 的 `handleUploadRequest`。

<FeUiIslandStateDiagram />

## 加上内容和按钮

第三个参数除了副标题、图标和进度，还可以放内容块和按钮。它们在胶囊展开后显示：

```ts
const task = islandStart('orders:reconcile', '正在对账', {
  progress: 25,
  blocks: [
    { type: 'metric', value: 128, unit: '笔', caption: '已核对' },
    { type: 'progress', value: 3, max: 12, label: '渠道', valueText: '3 / 12' },
  ],
  actions: [
    { key: 'stop', label: '停止', tone: 'danger', handler: () => controller.abort() },
  ],
})

// 只改其中几项，没写的保持原样
task.patch({ label: '正在核对退款', progress: 60 })
```

常用的几项：

| 字段 | 作用 |
| --- | --- |
| `blocks` | 内容块：`text`、`metric` 大号数字、`progress` 进度条、`list`、`grid`、`media` 图片、`custom` 自己的组件 |
| `actions` | 按钮；点了之后这一条就关掉，想留着写 `keepOpen: true` |
| `link` | 点整条跳到站内的哪个页面，要做别的事用 `onClick` |
| `leading`、`trailing` | 左右两侧放什么：图标、头像、进度环、短文字、计时 |
| `alert` | 要不要自动展开一下。带了副标题或内容块时缺省会展开，写 `false` 就只留胶囊 |

用户看到的有三种样子：平时是胶囊，有新内容时自动展开成卡片，过一会儿收回；点开胶囊是面板，列出正在进行的全部事情。

<FeUiIslandViewsDiagram />

## 显示一条常驻状态

断网、正在模仿登录这类要一直看得见的状态，用 `islandStatus`。它不会自己消失，由你收尾：

```ts
import { islandStatus } from '~/composables'

const status = islandStatus('orders:readonly', '系统正在盘点，暂不能下单', {
  icon: 'lucide:lock',
})

// 盘点结束后
status.success('盘点结束，可以下单了')
```

不想显示结果就调 `status.dismiss()`，直接撤掉。

## 推送后台任务的进度

任务在后端跑，前端不用写代码：后端推一条 `TaskProgress` 给发起的人，灵动岛自己接住。同一个 `taskId` 更新同一条；用户刷新页面后，没跑完的那条还在，收到下一次推送就接着走。

```csharp
await push.SendAsync(
    RealtimeHubs.Notification,
    RealtimeAudience.UsersIn(side, [userId]),
    RealtimeMethods.TaskProgress,
    TaskProgressPayload.Running(taskId, "正在对账", detail: "3 / 12", progress: 25),
    OrdersJsonContext.Default.TaskProgressPayload,
    cancellationToken);
```

结束时推 `TaskProgressPayload.Succeeded(taskId, label, detail, link)` 或 `Failed(taskId, label, detail)`。`link` 填站内路径，用户点一下就到结果页。`push` 从哪来、收件人怎么选、`OrdersJsonContext` 怎么登记，见[实时推送](/advanced/realtime)。

::: warning
`SendAsync` 在操作里调用时，要等事务提交才发出去。想让进度一格一格地动，把活放到[后台作业](/advanced/scheduling)里，分步执行，每步推一次。
:::

列表页的导入导出、文件上传、通知发布都已经接好，直接能看到效果。

## 什么时候不该用它

- 用户点一下马上有结果的（保存、删除），用[轻提示](/basics/components)。
- 必须回答才能往下走的，用确认框。
- 需要留着以后再看的消息，发[站内通知](/advanced/notification)。

用户可以在「偏好设置 › 通用」里关掉灵动岛。关掉后进度和常驻状态都不显示，成功与失败改用轻提示，你的代码不用改。

## 相关

- [列表页](/basics/list-page)：打开导出后，进度自动显示在灵动岛里
- [实时推送](/advanced/realtime)：推送自己定义的消息
