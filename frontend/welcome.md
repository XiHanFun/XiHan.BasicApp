来源：https://basicapp.docs.xihanfun.com/frontend/welcome

# 新版欢迎页

新版欢迎页是登录后首次进入一条新的版本线时出现一次的全屏欢迎层：各国问候由沙粒依次聚成又吹散，接着是欢迎主画面（标志与主版本号由沙粒循环聚散）、分章的亮点导览和收尾，操作都在页面底部。组件 `AppWelcome` 挂在基础布局里、第一次要出现时才加载；出不出现、有哪几屏由 `~/stores` 的 `useWelcomeStore` 决定，壳层与各能力包只管登记自己的亮点。

## 概念

### 解决什么问题

一个版本带来的变化写在更新日志里，但大多数使用者不会去读；他们登录进来，只会发现界面变了、多了几个入口，却不知道这些东西在哪、能做什么。欢迎页把「这一版对使用者有什么不同」放进产品本身：只出现一次，按章讲，每章先用一屏把要点编号列全，再用几屏演示最值得一看的事，演示屏末尾的按钮直接带人过去试。

它跟着**账号**记「看过哪条版本线」，换设备、换浏览器不会再弹；也按**当前用户**裁剪内容，没开的模块、没有权限的页面对应的那一屏不会出现，不会介绍一个用户根本用不了的功能。

### 和界面引导、公告怎么分

| 机制 | 讲什么 | 何时出现 |
| --- | --- | --- |
| 新版欢迎页 | 这一条版本线给使用者带来了什么 | 每条版本线一次，看过记在账号上 |
| [页面引导](./guide) | 某个页面上的控件在哪、怎么用 | 第一次打开对应页面时，或从入口重看 |
| 消息中心的强制阅读与登录后弹窗 | 运营方要通知的事（维护、制度变更） | 由发布方决定，与版本无关 |

三者有先后：欢迎层开着、或还没判断完要不要开时，强制阅读的通知与登录后弹窗先等着，界面引导也排在它们后面，避免一层盖一层。

### 什么时候不用

- 修复与小改动、使用者感知不到的变化不登记亮点：欢迎页只为能被看见、能去试的东西出现。
- 需要每个人都确认读过的内容（制度、条款）走消息中心的强制阅读，不放进欢迎页：欢迎页可以一键跳过。
- 某个页面的操作教学放进[页面引导](./guide)：欢迎页讲「有什么」，引导讲「怎么用」。

## 结构

<FeUiWelcomeStructureDiagram />

四幕依次是：

| 幕 | 内容 | 操作 |
| --- | --- | --- |
| 问候 | 几种语言的问候依次由沙粒聚散，最后一句是当前界面语言；每句用它自己的语言写，不随界面语言翻译 | 点任意处、`Enter` 或 `→` 直接到欢迎主画面；`Esc` 关闭 |
| 欢迎主画面 | 应用标志与主版本号由沙粒循环聚散 | 「看看新变化」进入导览；「直接进入」关闭 |
| 亮点导览 | 分章：每章先是章节屏（与演示屏同一种两栏版式：左侧类目、编号、标题与导语，右侧一幅正方形的玻璃质感立体动图，没登记动图的章节由沙粒聚成章号），后面是几屏演示，每屏把相关的几条并在一起，左侧类目、编号、标题、说明与要点，右侧逐条动态演示 | 「上一步」「下一步」、圆点直达某一屏（章与章之间多空一格，窄屏只留当前这一章的）、演示屏末尾的「去看看」按钮 |
| 收尾 | 标志再次聚成 | 「开始使用」关闭；「再看一遍」回到第一屏亮点（有亮点时才有）；`←` 回到最后一屏 |

一屏亮点都没有的用户看到的是欢迎主画面接收尾。

## 何时出现

版本线是应用版本的「主版本.次版本」（版本取自 `frontend/package.json`，构建时注入，预发布后缀不算）。欢迎页取登记过亮点、又不高于当前版本的最新一条版本线，账号还没看过它才出现。

| 情形 | 行为 |
| --- | --- |
| 账号没有记录，或记下的版本线更早 | 进入壳层后出现 |
| 跳过、按 Esc、看完后点「开始使用」、在主画面点「直接进入」 | 关闭并把这条版本线记到账号上（用户设置，偏好场景、键 `welcome`），换设备登录不再出现 |
| 记录写不上 | 照常关闭，下次进入会再出现一次 |
| 模仿登录 | 不出现，也不读记录 |
| 锁屏期间（如首次登录强制改密） | 解锁后再判断 |
| 读不到记录 | 这一次不出现，下次进入再判断 |
| 没有登记过不高于当前版本的亮点 | 不出现，也不发请求 |
| 同一个页面里换了账号登录 | 重新判断 |

出现期间背后的壳层不接操作；关闭后焦点回到打开前的位置。看过之后可以在「帮助中心 → 项目概览」页（`/about/project`）点「新版亮点」重看，重看不读也不改账号上的记录。

构建时把环境变量 `VITE_APP_WELCOME` 设为 `false` 即整个关掉：不出现、不读记录，项目概览页的入口也收起。仓库的 `.env.development` 就是关着的，`pnpm dev` 时看不到。

## 登记一屏亮点

亮点经 `registerWelcomeHighlights` 登记，各能力包在自己的 `setup.ts` 里调用，壳层的几屏在 `packages/layouts/basic/components/welcome/highlights.ts`。同一条版本线里 `key` 相同的后登记覆盖先登记。

一屏有两种：给了 `items` 的是**章节屏**，给了 `pointKeys` 与 `demo` 的是**演示屏**。章号按章节屏出现的先后从 1 编起，排序号落在两个章节屏之间的演示屏归前一章；`isWelcomeChapter` 区分两者。演示屏用 `covers` 说明它演示的是这一章的哪几条：左上角据此标出编号（如 1.1 – 1.3），`pointKeys` 留空时要点就是这几条的标题。

演示屏：

```ts
import { registerWelcomeHighlights } from '~/stores'

registerWelcomeHighlights({
  release: '<主版本>.<次版本>',
  key: 'report',
  order: 70,
  icon: 'lucide:chart-column',
  tone: 'info',
  categoryKey: 'report.welcome.category',
  titleKey: 'report.welcome.title',
  descriptionKey: 'report.welcome.description',
  pointKeys: ['report.welcome.point_export', 'report.welcome.point_share'],
  demo: () => import('./components/ReportWelcomeDemo.vue'),
  page: 'report.dashboards',
  action: { labelKey: 'report.welcome.action', to: '/report/dashboards' },
})
```

章节屏：

```ts
registerWelcomeHighlights({
  release: '<主版本>.<次版本>',
  key: 'report-suite',
  order: 500,
  icon: 'lucide:chart-column',
  tone: 'info',
  categoryKey: 'report.welcome.chapter.category',
  titleKey: 'report.welcome.chapter.title',
  descriptionKey: 'report.welcome.chapter.description',
  items: [
    { key: 'export', icon: 'lucide:file-down', titleKey: 'report.welcome.chapter.export.title' },
    { key: 'share', icon: 'lucide:share-2', titleKey: 'report.welcome.chapter.share.title', page: 'report.shares' },
  ],
})
```

| 字段 | 说明 |
| --- | --- |
| `release` | 归属的版本线；到了这个版本才会出现 |
| `key`、`order` | 同一条版本线里的标识与排序，小的在前；各包的排序号与壳层的穿插 |
| `icon`、`tone` | 类目图标与语气（`brand` / `info` / `success` / `warning` / `danger`，缺省 `brand`），背景光斑、类目标签与章节屏的编号跟着语气取色 |
| `categoryKey`、`titleKey`、`descriptionKey` | 类目、标题与说明（章节屏是导语）的文案键，十种区域都要有 |
| `pointKeys`、`demo` | 演示屏：两三条要点的文案键与右侧的演示组件（按需加载） |
| `covers` | 演示屏：演示的章节条目，所在那一章里条目的 `key`；给了即标编号，`pointKeys` 留空时要点取这几条的标题 |
| `items` | 章节屏：这一章的条目，每条是 `key`、`icon`、`titleKey`，可以另给 `page`、`permission`；章节屏上不列出，演示屏按它们编号、拿它们的标题当要点；按当前用户裁过一条不剩时整章不出现 |
| `art` | 章节屏：右侧的动图组件，按需加载；不给即由沙粒聚成章号 |
| `page` | 所属页面的编码：后端没有给当前用户下发这个页面（可选模块关掉、套餐不含或没有权限）时这一屏不出现 |
| `permission` | 权限码：没有这个权限时不出现 |
| `when` | 另外的出现条件，可以是异步的；不成立或判断出错时这一屏不出现，其余照常 |
| `action` | 这一屏末尾的按钮：`to` 是应用内路由，`run` 是别的动作（如打开命令面板），二选一；点了先退场再执行；不给即没有按钮 |

四个章节屏的动图在公共组件包的 `packages/components/glass-art/`（关于页的四张产品卡片也用它们）：框架是底板升起、中间板与排满小方块的顶层依次落下叠好（`LayersArt`），组件库是十六根水晶柱沿对角线一波一波落下（`PillarsArt`），设计器是两层圆盘升起、四片弧形立板从上方落下围住它（`PanelsArt`），应用是八块方块依次落下拼成中间发蓝光的大立方（`CubeArt`）。画面都是正方形，边长与演示舞台同高，整体边转边组装，拼好后一直匀速旋转。它们是用 Blender Cycles 离线渲染、抠成透明底的 AVIF，每章按明暗各一套，每套三份：组装段（3 秒，只播一次）、旋转段（转到外观复原即可无缝循环）与拼好后的静帧；两段在同一条时间线上连续渲出，组装段播完换上旋转段正好接上，每次进入章节都从组装段重播，减少动态效果时只放静帧。脚本与素材放在一起：`render-glass.py` 渲出带底色的帧，`key-glass.py` 抠成透明底，`build-glass.mjs` 把渲染、抠底、压缩串成一条命令，改造型或灯光后重跑它即可。

现在登记的几屏（文案键在 `welcome.chapters.<章>` 下：`items` 是章节条目，`pages` 是演示屏的标题与说明；演示组件在 `welcome/demos/chapters/`，共用的外框、面板、标签与代码块在 `welcome/demos/kit/`）：

| 章 | 章节屏 | 演示屏（排序 · 演示的条目） | 出现条件 |
| --- | --- | --- | --- |
| 1 框架 | `framework`（100） | `framework-kernel` 110 · 1.1–1.3；`framework-contract` 120 · 1.4–1.6；`framework-lean` 130 · 1.7–1.9；`framework-data` 140 · 1.10–1.12；`framework-async` 150 · 1.13–1.15 | 总是 |
| 2 组件库 | `ui`（200） | `ui-headless` 210；`ui-components` 220；`ui-theme` 230；`ui-craft` 240；`ui-expressive` 250，每屏三条 | 总是 |
| 3 设计器 | `designers`（300） | `designers-shell` 310 共同底座；`designers-flow` 320、`designers-form` 330、`designers-print` 340、`designers-report` 350 各一款 | 四款设计器所在的页面至少下发了一个；各款那一屏与条目挂在各自的页面上 |
| 4 应用 | `app`（400） | `app-platform` 405；`app-access` 410；`app-security` 415；`passkey` 420；`shell` 425；`command` 430；`island` 435；`workbench` 440（工作台模块）；`chat` 445（聊天模块）；`app-work` 450 | 工作台、聊天、审批、AI、插件几条挂在各自的页面上；`passkey` 要浏览器支持且登录方式开放了通行密钥，`command` 要偏好里没隐藏搜索入口，`island` 要偏好里开着灵动岛 |

章节屏把一章的要点编号列全；演示屏把相关的两三条并在一起，右侧逐条演示，底部一排点亮正在演示的那条。

## 演示组件

演示放在 `XArtboard`（`~/components`）里：按固定的设计尺寸排版（`columns`、`rows` 以 4 号间距为单位），再随舞台整体缩放，窄屏上不会重排走样。画板整块对读屏隐藏、不进 Tab 序列，演示只是画面，不接指针与键盘；要说的话写在左侧的文案里，演示里的文字用模块自己的文案键。

要循环播放的演示用 `~/composables` 的 `useSequence`：

```ts
import { useSequence } from '~/composables'

const loop = useSequence(async (wait) => {
  step.value = 'typing'
  await wait(1200)
  step.value = 'done'
  await wait(2400)
})

onMounted(() => loop.start())
```

一遍跑完自动从头再来；`wait(Number.POSITIVE_INFINITY)` 让序列停在最后一步；`start()` 会作废正在跑的那一遍从头开始；组件卸载时自动停下。颜色、间距、圆角与动效只用 XiHan.UI 的语义令牌，数字滚动、快捷键等直接用组件库的组件。

## 画面与无障碍

- 沙粒是 `@xihan-ui/backgrounds` 的 `sand` 效果；文字的配色与背景光斑取自应用的标志（站点设置的 Logo，没设即 `.env` 的 `VITE_APP_LOGO`），换了标志跟着换；导览里背景的第一种颜色换成这一屏的语气色。
- 标志读不了像素（跨源且没有 CORS 头）时主画面放一张静止的标志，文字改取语义令牌的颜色；浏览器不支持 WebGL2 时同样放静止的标志，不演问候。
- 减少动态效果时不演问候，直接到欢迎主画面，标志聚成即止，关闭没有退场动画。
- 各屏的说明逐句成行：遇「。」「；」「！」「？」，或西文句末的「. ; ! ?」之后断开，写文案时不用手动加换行。
- 章节屏的导语更进一步，按分句成行、不带句读：中文遇「。；，：！？」断开（顿号连的是并列的词，不断），西文在句末与冒号、分号处断开，各行末尾的标点去掉。
- 章节屏的动图对读屏隐藏，标题与导语是真实的文字；沙画不出来时章号直接写成字。
- 键盘：`Enter` 与 `→` 前进，`←` 后退，`Esc` 关闭；每一幕的焦点落在主操作上，关闭后焦点回到打开它的入口。

## 进阶与大型项目建议

- **按版本线规划亮点**：在一条版本线开发收尾时统一挑选亮点、定排序号，而不是每个功能合入时顺手加一屏；要点多的收进章节屏，演示屏只留给最值得演示的几件事，整趟十屏上下，多了没人看完。
- **排序号留空隙**：章节屏取整百（现在是 100 到 400），归某一章的演示屏取它后面的号（框架那一章是 110 到 150，应用那一章是 405 到 450），壳层与各包穿插；新登记的取空着的号，别和别人撞。
- **章节条目写短**：标题一个名词短语，演示屏左侧的要点与底部那一排就是它；一章十五条左右，按演示屏两三条一组排序。
- **条件要便宜、要能失败**：`when` 在每次出现前对每一屏都判一次；要请求接口的，确保失败时抛错或返回 `false`（这一屏不出现），不要卡住整个欢迎页。
- **旧版本线的亮点可以删**：欢迎页只介绍最新一条不高于当前版本的版本线，更早的登记不会再被用到。
- **私有部署关掉它**：面向固定一批内部用户、或由实施方统一培训的部署，可以构建时 `VITE_APP_WELCOME=false` 整个关掉。

## 扩展与二次开发

- **加一屏**：在模块的 `setup.ts` 里 `registerWelcomeHighlights(...)`，文案键补进模块十个区域的 `locales/<区域>.ts`，演示组件放在模块的 `components/` 下，用 `XArtboard` 包起来；要归进某一章，排序号取那一章的章节屏之后、下一章之前的空号，再用 `covers` 指明演示的是哪几条。
- **章节演示的写法**：外层用 `WelcomeDemoScene`（底部一排点亮正在演示的条目，名字用 `useDemoSteps` 取条目标题），按条换场用 `WelcomeDemoSwap` 的具名插槽 `p0`、`p1`…，里面用 `WelcomeDemoCard`、`WelcomeDemoChip`、`WelcomeDemoCode` 拼；演示里尽量只放代码里的名字、数字与图标，要说的话写在左侧文案里。
- **加一章**：登记一个带 `items` 的章节屏，排序号取整百；章号按出现的先后自动编，不用写进文案。
- **替换壳层的某一屏**：用同一条版本线、同一个 `key` 再登记一次即覆盖；登记要在模块 `setup` 钩子里（应用挂载之前）做。
- **只给部分人看**：优先用 `page`（跟随后端页面下发），其次 `permission`，都表达不了的再写 `when`。
- **重看入口**：`useWelcomeStore().show()` 打开当前版本线的重看；`available` 为真时才有可看的内容，可以照项目概览页的做法放到别处。
- **测试**：版本线比较、出现判断、裁剪与关闭的行为在 `packages/stores/tests/welcome.spec.ts`，改判断逻辑时同步补用例。

## 常见问题

**本地开发时怎样再看一次？**
先在 `frontend/.env.development.local`（不提交）里写 `VITE_APP_WELCOME=true` 并重启 `pnpm dev`，再到「帮助中心 → 项目概览」页点「新版亮点」重看。要测「首次出现」，换一个还没看过这条版本线的账号登录；重看不会改账号上的记录，测不出首次出现的判断。

**登记了亮点却不出现？**
依次核对：`release` 是否不高于当前应用版本的主版本.次版本；`page` 是否被后端下发给当前用户；`permission`、`when` 是否成立；章节屏的条目是否按页面与权限被裁得一条不剩；当前账号是否已经看过这条或更新的版本线；是否在模仿登录。

**换了标志后沙粒是一张静止图片？**
标志所在的源没有给跨源读取的响应头，浏览器读不了它的像素。把标志放在同源，或给它的服务加上 CORS 头。

## 延伸阅读

- [页面引导](./guide) · [灵动岛](./dynamic-island) · [布局与主题](./theme) · [常用组件](./components)
- [XiHan.UI 背景层](https://ui.docs.xihanfun.com/guide/backgrounds)：`sand` 等背景效果的用法
