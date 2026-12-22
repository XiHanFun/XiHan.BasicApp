来源：https://basicapp.docs.xihanfun.com/frontend/guide

# 页面引导

页面引导用 XiHan.UI 的 [Tour](https://ui.docs.xihanfun.com/components/tour) 组件逐步高亮界面上的区域与按钮：遮罩盖住页面，高亮框落在目标上，旁边的气泡讲它做什么，底部有上一步、下一步与跳过。播放器 `AppGuide` 挂在基础布局里；播什么、什么时候播由 `~/stores` 的 `useGuideStore` 决定，壳层、列表页与业务页只管登记自己的章节。

## 概念

### 解决什么问题

中后台的界面密度高：顶栏、标签栏上十几个图标按钮，列表页的搜索设置、条件预设、表格设置、批量与行操作，第一次进来的人很难自己摸清。写成文档没人看，做成视频跟不上界面变化。

页面引导把说明钉在**界面本身**上：每一步指着一个真实的元素讲它做什么。它只在第一次进入时自动播放一次，看过的记在账号上；步骤只认元素上的锚点，界面里此刻没有的按钮（被偏好藏起、没有权限、这个布局里没有）开播前就去掉，不会指着空气讲。

### 和欢迎页的分工

[新版欢迎页](./welcome)讲「这一版有什么新东西」，每条版本线一次；页面引导讲「这一页的东西怎么用」，每个页面一次，内容变了（章节版本加一）再播一次。两者同时满足时欢迎层先出现，引导等它关掉再判断。

### 什么时候不用

- 不要用引导替代清楚的界面：按钮的作用应该能从图标、文字与悬停提示看出来，引导只补充「这里还能这样用」。
- 不讲流程性的业务规则（审批怎么流转、数据范围怎么算）：那些写进文档或字段的问号提示（`XFieldLabel` 的 `help`）。
- 每个列表页都会先播通用的一章，业务一章不重复搜索、导出、表格设置这些通用操作。

## 流程

<FeUiGuideFlowDiagram />

## 三章

| 章节 | 记录键 | 内容 | 登记位置 |
| --- | --- | --- | --- |
| 界面导览 | `shell` | 菜单、顶栏、标签栏、内容区、页脚，以及顶栏和标签栏上的各个按钮 | `packages/layouts/basic/components/guide/shell-guide.ts` |
| 列表页 | `schema` | 搜索区（查询、重置、搜索设置、条件预设、高级搜索）、操作区（刷新、导入、导出、表格设置、全屏）、表格（排序、勾选与批量、悬停速览、行操作、合计、分页） | `packages/components/schema/guide.ts`，SchemaPage 自动登记 |
| 业务页 | `page:<页面码>` | 本页自己的列与操作 | 页面的 `PageSchema.guide`，或非列表页的 `usePageGuide` |

步骤只指向锚点：元素上的 `data-guide` 属性。开播前把此刻不在页面上的步骤去掉（被偏好藏起的按钮、挪进悬浮组的工具、这个布局里没有的菜单、没有权限的导入导出、没有数据时的行操作），一个目标都指不到的章节整章不播。同一个锚点名在页面上有几处时（如顶栏与悬浮组各一颗），取看得见的那一个；被 `inert` 收起、隐藏、透明、没有尺寸或移出视口的元素都算看不见。

现在带了业务一章的是用户管理页（`identity.users`），可以照着它写。

## 何时出现

| 情形 | 行为 |
| --- | --- |
| 进入壳层，界面导览没看过 | 自动播放 |
| 第一次进入某个列表页 | 列表页那一章没看过就播，接着播本页没看过的业务一章；界面导览也没看过时排在最前，连成一串 |
| 看完、跳过、按 Esc 或关掉 | 这一串都记成看过（用户设置，偏好场景、键 `guide`，记每一章看过的版本），换设备登录不再出现；跳过后到离开这一页之前不再自动播放 |
| 中途换了页面 | 收起，不记成看过，下次进来再播 |
| 欢迎层开着、登录后的公告没处理完、锁屏期间 | 等它们结束再判断 |
| 模仿登录 | 不自动播放，也不读记录 |
| 读不到记录 | 这一次不自动播放，下次进入再判断 |
| 记录写不上 | 照常关闭，下次进入会再播一次 |

页面在首批数据回来、表格按同步后的设置摆好之后才算就绪，自动播放等它，再等页面进场动画播完（最多等 1 秒）才量目标：还在淡入的元素是透明的，会被当成看不见而去掉。分屏副侧的页面不登记引导，入口与自动播放只认当前页。

章节的 `version` 是内容版本：步骤有实质变化时加一，看过旧版的人会再看到一次。

## 重看入口

- 标签栏右侧的「页面引导」：当前页登记了引导才出现，重播本页的列表页一章与业务一章。
- 命令面板里的「页面引导」（当前页有引导时）与「界面导览」。
- 「帮助中心 → 项目概览」页上的「界面导览」。

重看不论看过没有都从头播。构建时把环境变量 `VITE_APP_GUIDE` 设为 `false` 即整个关掉：不自动播放、不读记录，入口也都收起。端到端测试的那份构建就是这样关掉的，免得遮罩挡住用例的点击；仓库的 `.env.development` 也关着，本地调试引导时在 `frontend/.env.development.local`（不提交）里写 `VITE_APP_GUIDE=true`，再重启 `pnpm dev`。

## 给业务页写一章

列表页在 `PageSchema.guide` 里写步骤，排在列表页通用的一章之后：

```ts
import { schemaGuideTarget } from '~/components'

const schema = computed<PageSchema>(() => ({
  pageCode: 'identity.users',
  // …
  guide: {
    version: 1,
    steps: [
      {
        id: 'create',
        target: schemaGuideTarget.action('create'),
        titleKey: 'identity.users.guide.create.title',
        descriptionKey: 'identity.users.guide.create.description',
        placement: 'bottom-start',
      },
      {
        id: 'status',
        target: schemaGuideTarget.column('status'),
        titleKey: 'identity.users.guide.status.title',
        descriptionKey: 'identity.users.guide.status.description',
      },
    ],
  },
}))
```

| 字段 | 说明 |
| --- | --- |
| `version` | 内容版本，步骤有实质变化时加一 |
| `steps[].id` | 同一章里唯一 |
| `steps[].target` | 高亮的目标；不给即气泡居中（开场、收尾） |
| `steps[].titleKey`、`descriptionKey` | 标题与说明的文案键，写进模块的十个区域文件 |
| `steps[].placement` | 气泡的首选方位，缺省在目标下方，放不下时组件库自动翻到另一侧 |
| `steps[].when` | 另外的出现条件（如偏好关掉了对应功能） |

`schemaGuideTarget` 取列表页里的元素，都只在本页的根里找：

| 写法 | 指向 |
| --- | --- |
| `column(key)` | 字段 `key` 那一列的列头 |
| `cell(key)` | 第一行里字段 `key` 那一格 |
| `action(key)` | 页面级操作按钮（`actions` 里 `scope` 为 `page` 的那一项） |
| `rowActions()` | 第一行的行操作（「更多」菜单的触发钮） |

不是 SchemaPage 的页面用 `~/composables` 的 `usePageGuide` 登记：

```ts
import { usePageGuide } from '~/composables'

const rootRef = ref<HTMLElement | null>(null)
usePageGuide({
  root: () => rootRef.value,
  ready: () => loaded.value,
  chapters: () => [{
    key: 'page:workflow.designer',
    version: 1,
    title: () => t('workflow.designer.title'),
    steps: () => [
      { id: 'canvas', target: 'workflow.canvas', titleKey: 'workflow.designer.guide.canvas.title', descriptionKey: 'workflow.designer.guide.canvas.description' },
    ],
  }],
})
```

| 参数 | 说明 |
| --- | --- |
| `root` | 页面根：本页章节的锚点只在它里面找，缓存的标签页、分屏的另一侧都不算 |
| `ready` | 页面能介绍了没有（首批数据回来、主要内容出来）；自动播放等它为真 |
| `chapters` | 本页的章节；记录键用 `page:<页面码>` |

字符串目标是锚点名，在页面根里找 `data-guide` 等于它的元素；也可以写函数 `(root) => Element | null` 自己取。`usePageGuide` 在页面挂载与（KeepAlive）激活时登记，停用与卸载时撤掉，要在页面组件的 `setup` 里调用。

## 写法建议

- 一步只讲一件事：标题说是什么，说明讲它做什么、什么时候用，两三句以内。
- 通用一章已经讲过的（搜索、导出、表格设置、行操作的概念）业务一章不再重复，只讲本页特有的列、标记与操作。
- 锚点改名或删掉时这一步会悄悄消失。壳层与列表页的锚点有单测核对，业务页的步骤要在浏览器里看一遍。
- 文案里不写 `@`（vue-i18n 会当成链接引用）。

## 进阶与大型项目建议

- **章节宁短勿长**：业务一章三到六步为宜；一页的东西多，挑最容易用错或最不显眼的讲。
- **版本号只为实质变化加**：改个措辞不加；加了新的关键操作、删了旧按钮才加一，否则每个看过的人都要再被打断一次。
- **锚点是契约**：`data-guide` 的值与 `schemaGuideTarget` 指向的列键、操作键一旦被引导引用，改名就要同步改步骤；业务页可以照壳层与列表页的做法补单测，挂载页面后核对每一步的目标都找得到。
- **慢页面给准 `ready`**：首屏要等多个接口的页面，`ready` 要等主要内容出来再返回真；返回早了，后到的元素会被当成不在而整步去掉。
- **团队培训期可以统一重置**：引导记录在用户设置的偏好场景、键 `guide` 下，按章记版本；想让所有人再看一遍某章，把那章的 `version` 加一即可，不用动数据。

## 扩展与二次开发

- **给列表页加一章**：在 `PageSchema.guide` 写步骤，文案键进模块十个区域文件；不需要改 `SchemaPage`。
- **给自写页面加引导**：元素上加 `data-guide="<模块>.<名字>"`，在页面 `setup` 里 `usePageGuide(...)`。
- **加暂缓理由**：有自己的全屏层或强制弹窗时，用 `useGuideStore().setHold('<理由>', true)` 暂缓自动播放，结束后 `setHold('<理由>', false)`，组件卸载时记得撤掉；登录后的公告就是这样排在引导前面的。
- **加重看入口**：`useGuideStore()` 的 `pageAvailable` / `playPage()` 与 `shellAvailable` / `playShell()`，照标签栏与命令面板的做法放到需要的地方。
- **改界面导览**：步骤在 `packages/layouts/basic/components/guide/shell-guide.ts`，加了顶栏按钮就在这里补一步并给按钮加锚点；有实质变化时把这一章的版本加一。

## 常见问题

**写了 `guide` 却从不自动播放？**
依次核对：当前账号是否已看过这一章的这个版本；`ready` 是否为真（列表页要等首批数据）；每一步的目标此刻是否看得见（一步都指不到时整章不播）；是否在模仿登录、锁屏，或欢迎层、公告还没处理完；`VITE_APP_GUIDE` 是否关着（`pnpm dev` 缺省就是关的）。

**某一步在我的浏览器里消失了？**
目标此刻看不见：被偏好藏起、挪进了悬浮组、没有权限、窄屏布局里没有，或者锚点被改了名。前几种是预期行为，最后一种要改步骤。

**高亮框落在了别的标签页的元素上？**
自写页面的目标要在页面根里找：`root` 给本页根元素，函数目标用传入的 `root` 查，不要用 `document`。

## 延伸阅读

- [新版欢迎页](./welcome) · [列表页](./schema-page) · [布局与主题](./theme)
- [XiHan.UI Tour 引导](https://ui.docs.xihanfun.com/components/tour)：遮罩、高亮与气泡的组件行为与无障碍
