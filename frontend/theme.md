来源：https://basicapp.docs.xihanfun.com/frontend/theme

# 布局与主题

前端的外观由三部分拼成：XiHan.UI 的语义令牌决定组件怎么画，应用令牌与令牌桥决定这套令牌取什么值，偏好设置让每个用户在此之上调明暗、主色、圆角、密度与布局，并跨设备同步。本页讲这三部分怎样配合、壳层由哪些区域组成，以及二次开发时改主题该改哪里。

## 概念

### 解决什么问题

中后台应用的外观有两类需求：产品方要统一品牌（主色、圆角、字号、暗色），用户要按习惯调整（布局形态、密度、标签栏样式、要不要水印）。如果每个页面、每个组件各自写颜色与尺寸，换一次主色就要改遍全站，暗色与高对比度也无从保证。

这里的做法是**只认语义令牌**：组件库与应用样式只读 `--xh-*` 语义令牌（如 `--xh-bg-surface`、`--xh-fg-muted`、`--xh-shape-control`），从不写死颜色与圆角；令牌的取值由应用统一改写，偏好设置再在运行时改写其中一部分。于是换主色、切暗色、调圆角都只动根元素上的几个变量，组件、浮层与页面一起换。语义令牌本身的设计见 XiHan.UI 的[主题](https://ui.docs.xihanfun.com/guide/theme)与[样式](https://ui.docs.xihanfun.com/guide/styling)。

### 取舍

| 做法 | 优点 | 代价 |
| --- | --- | --- |
| 只用语义令牌（本应用的做法） | 换主题只改令牌；暗色、高对比度、密度由组件库整轴切换 | 写样式时要先找对令牌；缺的令牌要回组件库补，不能就地写死 |
| 页面里写死颜色与尺寸 | 写得快 | 暗色、高对比度、换主色都会漏；门禁（`px:check`、stylelint）会拦下 |

选择建议：业务页面几乎不需要自己写颜色，用组件与 Tailwind 的主题工具类即可；要做品牌定制时改令牌层（见[扩展与二次开发](#扩展与二次开发)），不要逐页覆盖组件样式。

## 令牌分层

<FeUiThemePipelineDiagram />

| 层 | 位置 | 作用 |
| --- | --- | --- |
| 应用令牌 | `packages/design/variables.css` | HSL 分量形式的应用令牌（`--primary`、`--background`、`--card`、`--border`…），明暗两套；主色一族与圆角在运行时由 `useTheme` 改写，这里是首帧缺省 |
| 令牌桥 | `packages/design/xihan-ui.css` | 在 `xihan.overrides` 层把 XiHan.UI 的 `--xh-*` 改写到应用令牌上；`:root`、`.dark` 与浮层壳的 `[data-theme]` 各写一份，组件库与经 Portal 挂出的浮层随之换色 |
| 样式入口 | `src/styles/index.css` | 定死层序（组件库各层 → Tailwind → `xihan.overrides`），引入组件库皮肤与 Tailwind，`@theme inline` 把页面用到的主题色与排版工具类映射到应用令牌与 `--xh-*`，在使用处解析，嵌套的 `.dark` 容器随之切换 |
| 应用样式 | `packages/design/*.css`、`src/styles/admin-page.css` | 宿主基线、动效、页面过渡、原生滚动条（`scrollbar.css`）、玻璃拟态与共享结构件（`ui.css`），只读 `--xh-*` 语义令牌 |

组件的 `<style scoped>` 不进层，压得住全部层，是页面级微调的出口；但微调也只取令牌。

### 偏好怎样写到页面上

偏好的值存在 Pinia 的 app store（`~/stores` 的 `useAppStore`，内部分 theme、layout、preferences 三片），由两个组合函数写到 `<html>`：

| 写到 `<html>` 的 | 由谁写 | 来自哪项偏好 |
| --- | --- | --- |
| `.dark` / `.light` 类与 `data-theme` | `useHtmlStyle` | 明暗（亮、暗、跟随系统） |
| `data-density` | `useHtmlStyle` | 界面密度（`comfortable` / `compact`） |
| `data-contrast`（`more` / `default`） | `useHtmlStyle` | 高对比度 |
| `data-xh-chart-palette` | `useHtmlStyle` | 图表配色（`categorical` 是缺省，选它时不写这个属性） |
| 根字号（`style.fontSize`，按浏览器缺省 16px 换算成百分比） | `useHtmlStyle` | 字号 |
| `style.filter`（灰度，或色弱的红绿色觉校正滤镜） | `useHtmlStyle` | 灰度、色弱（两者都开时灰度优先） |
| `.frosted-glass` 类与 `--frosted-intensity` | `useHtmlStyle` | 磨砂纹理与强度 |
| `--primary`、`--primary-*`、`--xh-color-brand-50` … `950` | `useTheme` | 主题色（品牌色阶由组件库的 `deriveBrandScale` 按固定明度曲线派生） |
| `<style id="xh-material-palette">` | `useTheme` | 动态取色（Material You）：从主色派生页面底、卡片、侧栏、顶栏、文字与描边的同色相色调，亮暗两套；关掉即撤掉，回到 `variables.css` 的静态配色 |
| `--radius`、`--radius-card` | `useTheme` | 圆角 |

`useTheme` 按 store 实例全局只装一份，调用方再多也不会重复写；`useHtmlStyle` 在 `App.vue` 调用一次。`index.html` 里另有一段首屏脚本，在应用挂载前就按本地存储写好根字号与圆角，首帧即是最终值。

## 布局

`packages/layouts/basic`（`~/layouts`）是登录后的壳层：侧栏、顶栏、标签栏、面包屑、内容区、页脚，以及挂在布局根部的各种浮层（偏好设置抽屉、命令面板、悬浮工具栏、标签总览、回到顶部、公告拦截、页面引导、欢迎层）。灵动岛、锁屏与水印挂在 `App.vue`，登录页上也在。

<FeUiLayoutRegionsDiagram />

### 布局模式

偏好设置「布局」页签的第一项。存的值是 `appStore.layoutMode`，缺省 `side`：

| 值 | 名称 | 形态与适用 |
| --- | --- | --- |
| `side` | 垂直 | 左侧固定侧栏 + 右侧内容区，适合层级较深的多级菜单 |
| `side-mixed` | 双列 | 左侧一级图标栏 + 二级文字菜单，节省横向空间 |
| `top` | 水平 | 顶部水平导航，适合菜单项较少的扁平结构 |
| `mix` | 混合垂直 | 顶部一级菜单 + 左侧二级菜单，适合模块多的大型应用 |
| `header-mix` | 混合双列 | 顶部一级 + 双列侧边二级 |
| `header-sidebar` | 侧边 | 顶部品牌栏 + 左侧完整菜单 |
| `full` | 内容全屏 | 隐藏所有导航，内容占满全屏，适合专注操作 |

视口窄于 768px（全站统一的小屏断点，`~/composables` 的 `useIsMobile`）时一律按 `side` 渲染，侧栏收进抽屉，但不改写用户的偏好；分屏在小屏下也不可用。布局组件读的是 `useEffectiveLayoutMode()` 给出的生效值，不直接读 `appStore.layoutMode`。

### 壳层的常驻能力

| 能力 | 说明 |
| --- | --- |
| 全局搜索 | 命令面板，`Ctrl / ⌘ + K`，按菜单名搜索，支持拼音与首字母 |
| 标签总览 | `Alt + B`，已打开标签的网格视图，同样支持拼音搜索 |
| 收藏 | 页面收藏，按「收藏夹设置」开关跨端同步；本机那份按账号分开存，换人登录各看各的；开着同步时退出登录即清掉本机那份，关着同步时留在自己名下、再登录时还在 |
| 分屏 | 标签右键「分屏打开」，两个页面左右并排；小屏不可用 |
| 通知中心 | 顶栏，读收件箱；收到 `ReceiveNotification` 推送时刷新 |
| 公告拦截 | 强制阅读的公告以不可关闭的弹窗逐条拦截，登录弹窗公告随后逐条弹出 |
| 灵动岛 | 实时连接状态、后台任务进度、导出与设置同步等过程提示，见[灵动岛](./dynamic-island) |
| 锁屏 | `Alt + L`，调 `auth.lock` / `auth.unlock`，服务端强制：锁定期间除解锁与注销外的请求都被拒 |
| 切换租户、切换角色、模仿 | 顶栏用户菜单（切换租户在控制中心 `/control-center`）；换会话后整页重建 |
| 水印 | 偏好设置「外观 → 特效」里开关，可自定义文字 |
| 新版本提示 | 正式部署的站点按间隔（缺省 30 秒，可调 10–300 秒）比对 `version.json` 的构建标记，有新版本时提示刷新；开发服务器与本机地址不检查 |

`Alt + Q` 退出登录。四个快捷键都可以在偏好设置「快捷键」页签里整体关闭或逐项关闭；关掉锁屏按钮时 `Alt + L` 也随之失效。

## 偏好设置

偏好设置抽屉从顶栏或悬浮工具栏打开，分四个页签：

| 页签 | 内容 |
| --- | --- |
| 外观 | 明暗、主题色（缺省 `#5887f7` 与七个预设，也可自定义）、动态取色、圆角、密度、深色侧栏 / 深色顶栏、字号、动画（页面切换动画与加载动画、进度条、主题切换的扩散动画）、图表配色与视口内动画、交互（灵动岛、提示音、桌面通知、表格行悬停速览）、特效（磨砂纹理、水印）、色弱 / 灰度 / 高对比度 |
| 布局 | 布局模式、内容宽度（流式或定宽，定宽缺省 1280）、侧栏（显示、收起、悬停展开、宽度 180–320）、顶栏（显示、固定 / 静态 / 自动隐藏、菜单对齐）、导航（圆角或朴素、拆分、手风琴）、面包屑、标签栏（持久化、访问历史、最大数量、拖拽、中键关闭、样式 `chrome` / `plain` / `card` / `brisk`）、工具按钮的位置（自动、顶栏、悬浮、隐藏）、页脚 |
| 快捷键 | 总开关与四个快捷键各自的开关 |
| 通用 | 区域、时区、动态标题、六个同步开关、定时检查更新与间隔 |

抽屉打开期间是**草稿**：改动只在内存里实时预览，不写本地存储、不上行后端；点「保存」才落地，关掉抽屉而没保存就还原到打开时（或最近一次保存时）的值。草稿期间收到别的设备推来的偏好会忽略，免得编辑中的界面跳变。抽屉底部另有三个按钮：复制当前偏好（JSON）、重置为缺省值（同样是草稿，要保存）、清空本地缓存并退出登录。

### 偏好与同步

偏好存在本地（`localStorage`，键前缀 `xihan_`），并经用户设置跨端同步：

- 开着「偏好设置」同步时，登录或刷新后先拉后端那份（用户设置的偏好场景、键 `global`）覆盖本地；后端还没有记录就用本机当前偏好播种。从切换租户或模仿登录进入的会话不播种，免得把上一个身份的偏好写给新身份。
- 之后任一偏好变化都把**整份**偏好快照防抖 800 毫秒后上行（`user-settings.update`），后端经 `UserSettingChanged` 推给同一账号的其他在线设备，那边实时应用；推送带发起端的 `sourceClientId`，本端据此忽略自己的回显。明暗真的翻转时，对端也播同一个扩散动画，从发起端点击的相对位置展开。
- 收藏、搜索设置、表格设置、条件预设与看板布局各有自己的同步开关：收藏随推送实时应用，搜索设置、表格设置、条件预设与看板布局在打开页面时取后端那份，已打开的页面也会按推送更新。
- 六个同步开关本身是**设备本地**的：不上行，也不被别的设备覆盖，缺省都开。关掉后这一项只存在本机。

同步是尽力而为：上行失败只在灵动岛上提示一下，本地值照常生效。

## 圆角、密度与字号

### 圆角种子

组件库的圆角整族由一颗种子 `--xh-radius-seed` 按比例派生，令牌桥把它接到偏好的 `--radius` 上。偏好里的圆角有五档（0、0.25、0.5、0.75、1，缺省 0.25），`useTheme` 换算成像素：`--radius = 4 + 12 × 档位`（4–16px），卡片另取 `--radius-card = 6 + 10 × 档位`。各形状角色按种子取值：

| 形状角色（`--xh-shape-*`） | 取值 | 用于 |
| --- | --- | --- |
| `control` | 种子 | 控件 |
| `surface` / `overlay` | 卡片圆角 `--radius-card` | 卡片与承载面；弹出层跟着承载面走 |
| `inset` | 种子的一半 | 菜单与下拉的行、勾选方框、已选标签等内嵌件 |
| `sheet` | 种子的 1.25 倍 | 对话框与抽屉朝页面的两角、通知卡片 |
| `pill` / `circle` | — | pill 只给标签、状态等明确的胶囊语义；正方盒取 circle |

自写样式只写形状角色 `--xh-shape-*`，不写 `--xh-radius-*` 档位，这样用户调圆角时内嵌件始终比外层小一档。形状体系见 XiHan.UI 的[形状](https://ui.docs.xihanfun.com/design/shape)。

### 密度

`data-density` 是组件库的密度轴：`comfortable`（缺省，控件 sm / md / lg 为 28 / 32 / 36px）与 `compact`（24 / 28 / 32px），控件高度、内距与列表行距整套换档，浮层也跟着同一档。数据量大、需要一屏看更多行的场景用紧凑档。

### 字号

偏好里的字号（缺省 14）就是 md 控件文字的像素值。根字号写成相对浏览器缺省字号的百分比，所以用户在浏览器或系统里调大默认字号时，应用按同一比例放大。组件库的字号阶按 16px 根设计，令牌桥把九档字号按 16/14 补回，偏好里填的数值才与控件文字一致。

## 明暗与无障碍偏好

- **明暗**：亮、暗、跟随系统三种，缺省亮色。切换时播一段从点击处扩散的过渡（偏好里可关）。`.dark` 类与 `data-theme` 同时写，组件库与应用样式认同一个明暗；深色侧栏、深色顶栏是在那一块容器上加 `.dark`，令牌在容器里就近重新解析，所以页面是亮色时侧栏也能单独是深色（整体已是暗色时这两个开关不可用）。暗色设计见 XiHan.UI 的[暗色](https://ui.docs.xihanfun.com/design/dark)。
- **高对比度**：`data-contrast="more"`，描边、输入框边框、分隔线与图表网格换成实色，半透明面板退回实底并去掉阴影与模糊，浮层同一档。
- **色弱**：在根元素上挂一个隐藏的 SVG `feColorMatrix` 滤镜，把红绿差异挪到蓝黄方向，明暗不变。
- **灰度**：整页去色，适合特殊纪念日等场景。
- **减少动态效果**：跟随系统的 `prefers-reduced-motion`，组件库的动效令牌随之压短，侧栏收放、顶栏隐现这类布局联动随之近乎瞬切；欢迎页另有自己的降级（见[新版欢迎页](./welcome#画面与无障碍)）。

键盘、焦点与读屏的通用要求见 XiHan.UI 的[无障碍](https://ui.docs.xihanfun.com/guide/a11y)。

## 玻璃拟态

锚定浮层（下拉、菜单、弹出面板）一律走 frosted：实体底 + 描边 + 柔和投影，不叠背景模糊。玻璃拟态只用在少数几处：命令面板、登录与注册页的卡片和右上角工具条、灵动岛、标签总览遮罩、控制中心面板、页面切换的加载遮罩。它们统一取 `packages/design/ui.css`：

| 写法 | 用于 |
| --- | --- |
| 面板加 `.app-glass` | 半透明底（组件库的液态材质）、玻璃描边、顶部高光、投影、背景模糊 |
| 只取 `--app-glass-backdrop` | 自带底色的：灵动岛（恒为深色）、标签总览遮罩 |
| 取 `--app-glass-bg` 与 `--app-glass-backdrop` | 整块罩层：页面切换的加载遮罩 |

减少透明度（系统的 `prefers-reduced-transparency`，或 `data-transparency="reduce"`）与高对比度下，底色退回实心、模糊撤掉。组件里不另写半透明底与模糊。

## 写样式的约束 {#约束}

| 项 | 规则 |
| --- | --- |
| 取值 | 颜色、间距、圆角、阴影、层级、动效只用语义令牌，不写裸色值 |
| CSS 写法 | `.css` 文件和 `.vue` 的 `<style>` 块用与 XiHan.UI 皮肤同一套 stylelint 规则（`stylelint.config.mjs`，随 `pnpm lint`）：逻辑属性；颜色只取 `--xh-*` 或由它调出的 `color-mix()`，不读应用配色变量，组件局部变量的取值也一样；圆角、内距、间隙只取 `--xh-shape-*` / `--xh-space-*`；过渡逐个列属性、不写 `all`；字号取 `--xh-font-size-*` / `--xh-text-*-size`、图标尺寸取 `--xh-glyph-size-*`，不写 px、rem；原生滚动条只在 `scrollbar.css` 里给 |
| 裸 px | `pnpm px:check`：`.css`、`.vue` 全文（样式、模板里的行内 style 与 Tailwind 任意值如 `text-[13px]`、脚本里的样式对象）与 `.ts`（不含测试）里的裸 px 按文件计数（`scripts/px-allowlist.json`），只许减不许增，新文件不进白名单；`0px`、`1px` / `2px`（描边与发丝线）、`9999px` 不计 |
| 令牌存在 | 引用的 `--xh-*` 必须存在于已安装的组件库里（`pnpm token:check`） |
| 按压 | 按钮按下只换面、不缩放（随组件库缺省，不改写 `--xh-motion-scale-press`）；减弱动效下去掉非必要的位移 |
| 聚焦环 | 与组件库同一道：`outline: var(--xh-ring-width) solid var(--xh-ring-focus); outline-offset: var(--xh-ring-offset)`，2px 画在元素自己的盒内，外沿与边框外沿重合，裁切容器不必为它留位。面是实心或任意颜色时内侧衬一道底色间隔线：`box-shadow: inset 0 0 0 calc(var(--xh-ring-width) + var(--xh-ring-gap-width)) var(--xh-ring-gap)`（有边框时扣掉边框宽） |
| 修补 | 不用页面 CSS 修补组件库的通用缺陷，回 XiHan.UI 修；令牌桥只映射品牌与布局语义，不改组件结构 |
| 风格 | 紧凑、任务导向，不在控制台页面用营销式大标题、装饰性 Hero、夸张渐变或装饰留白 |

视觉或交互改动要在真实浏览器里看：亮 / 暗色、窄视口（手机宽度）、键盘导航与焦点、减少动态效果；按影响范围再看 RTL、粗指针、强制色与打印。jsdom 不能代替真实布局与计算样式。

## 进阶与大型项目建议

- **品牌定制集中在令牌层**：多个产品线共用一套代码时，差异尽量收敛到主题色、`variables.css` 的静态配色与 Logo（站点设置），不要在页面里按产品线分叉样式。
- **偏好的缺省值就是产品的出厂设置**：给某类用户（如操作员大屏）定制缺省布局或密度时，改 `packages/stores/app/*` 里的缺省值，并同步 `index.html` 首屏脚本里的字号与圆角缺省；已经存过偏好的用户不受影响，要统一时让用户在抽屉里点「重置」。
- **控制同步的写入量**：偏好是整份快照上行，单项偏好不要存大对象（列表、历史记录）；这类数据放到页面设置或自己的用户设置键里。
- **先确认是组件库问题还是应用问题**：某个组件在暗色或高对比度下不对，多半是令牌桥漏了某个映射或组件库缺陷，回令牌桥或 XiHan.UI 修，不在页面上补丁。

## 扩展与二次开发

改主题是二次开发最常见的入口之一（整体路线见[定制与二次开发](../guide/customization)）。按改动范围选位置：

| 想改 | 改哪里 |
| --- | --- |
| 缺省主色与预设色 | `packages/constants/app.ts` 的 `DEFAULT_THEME_COLOR` 与 `THEME_COLOR_PRESETS`（预设名的文案键在壳层的 10 个区域文件里）；缺省主色还要同步 `index.html` 的首屏加载圈 |
| 缺省明暗、圆角、字号、密度、图表配色 | `packages/constants/app.ts` 的 `DEFAULT_THEME`、`DEFAULT_UI_RADIUS`、`DEFAULT_FONT_SIZE`、`DEFAULT_UI_DENSITY`、`DEFAULT_CHART_PALETTE`；圆角与字号还要同步 `index.html` 的首屏脚本 |
| 缺省布局与其他偏好 | `packages/constants/app.ts` 的 `DEFAULT_LAYOUT_MODE`；其余在 `packages/stores/app/{theme,layout,preferences}.ts` 各项 `bindPersist` 的第三个参数（重置用它）与读取处的 `??` 缺省 |
| 静态配色（关掉动态取色时的页面底、卡片、文字、描边） | `packages/design/variables.css` 的 `:root` 与 `.dark` |
| 组件库某个令牌跟随应用的哪个颜色 | `packages/design/xihan-ui.css` 令牌桥，`:root`、`.dark`、`[data-theme]` 三处一起改 |
| Logo、系统名、登录页标语与说明、版权信息 | 设置模块的站点设置页面，不改代码；没设系统名、Logo、标语、说明时用 `.env` 的 `VITE_APP_TITLE`、`VITE_APP_LOGO`、`VITE_APP_SUBTITLE`、`VITE_APP_DESCRIPTION`（`pnpm dev` 用 `.env.development` 里的同名值） |

加一项新偏好：

1. 在 `packages/constants/storage.ts` 加存储键（`xihan_` 前缀）。
2. 在对应的 slice 里加 `ref`，用 `bindPersist(键, ref, 缺省值)` 登记：它会落本地、参与整份快照同步与重置。
3. 在 `packages/layouts/basic/components/preference/` 对应页签加一行（`.pref-row`，说明用问号提示 `PrefTip`），文案写进壳层的 10 个区域文件。
4. 需要作用到样式上的，在 `useHtmlStyle` 写成 `<html>` 上的属性或变量，样式里按属性选择器取值。

关掉某项壳层能力：工具按钮的位置设为「隐藏」即可从顶栏与悬浮工具栏同时撤掉；要从产品里彻底拿掉，改对应 slice 的缺省值并在偏好页签里去掉那一行。

## 常见问题

**改了主色，组件变了，页面上自己写的某块颜色没变？**
那块样式读的是写死的颜色或应用配色变量。改成 `--xh-*` 语义令牌（或 Tailwind 的 `bg-card`、`text-muted-foreground` 一类主题工具类）。

**换了一台电脑，偏好没过来？**
看「通用 → 同步 → 偏好设置」在两台设备上是否都开着：同步开关是设备本地的，关着的那台既不上行也不应用推送。

**打开偏好抽屉改了一圈，关掉后又变回去了？**
抽屉是草稿模式，要点「保存」才落地。

**手机上布局模式选了「水平」却还是侧栏？**
视口窄于 768px 时一律按垂直布局渲染，偏好本身没变，回到宽屏即恢复。

## 延伸阅读

- [常用组件](./components) · [字体图标](./icon) · [国际化与时区](./i18n) · [灵动岛](./dynamic-island)
- XiHan.UI：[主题](https://ui.docs.xihanfun.com/guide/theme) · [样式](https://ui.docs.xihanfun.com/guide/styling) · [颜色](https://ui.docs.xihanfun.com/design/colors) · [无障碍](https://ui.docs.xihanfun.com/guide/a11y)
