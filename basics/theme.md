来源：https://basicapp.docs.xihanfun.com/basics/theme

# 布局、主题与样式

主色、圆角、底色、字号、控件高矮都是变量，按钮、表格、下拉、对话框、图表全都读它们。改一处，整站跟着换：换个主色，暗色模式下的各档颜色也一起算好，不用逐个组件覆盖样式。

## 换成你的主色和默认外观

打开这个文件，改几个常量：

```ts [frontend/packages/constants/app.ts]
export const DEFAULT_THEME_COLOR = '#0f766e' // 主色，写完整的 #rrggbb
export const DEFAULT_THEME = THEME_LIGHT // 或 THEME_DARK、THEME_AUTO（跟随系统）
export const DEFAULT_LAYOUT_MODE = 'side' // 布局，见下一节
export const DEFAULT_UI_RADIUS = 0.25 // 圆角，0 到 1，越大越圆
export const DEFAULT_FONT_SIZE = 14 // 正文字号，其他字号按比例走
export const DEFAULT_FONT_WEIGHT: FontWeight = 'regular' // 文字粗细，或 'light'（细）、'bold'（加粗）
export const DEFAULT_UI_DENSITY: UiDensity = UI_DENSITY_COMFORTABLE // 或 UI_DENSITY_COMPACT，控件更矮、行距更密
```

保存后打开登录页，按钮已经是新颜色：深浅各档由主色自动算出，按钮上的字是黑是白也按底色选好。

账号只存自己改过的项，没改过的都跟着这里变。登录进去还是另一种颜色，说明这个账号自己选过主色：打开右上角的「偏好设置」，点「重置偏好」再「保存」，就换成新的缺省值了。

::: warning
主色、圆角、字号在 `frontend/index.html` 里还有一份，页面加载出来之前先用它画第一眼。改了上面的常量，这里要一起改，否则刷新时会闪一下。
:::

高对比度、色弱模式、图表配色由每个人在「偏好设置」里自己选。

<FeUiThemePipelineDiagram />

## 改系统名和 Logo

在菜单「平台管理 › 系统设置 › 站点设置」里改，保存就生效，不用重新构建。那里有系统名、Logo、浏览器图标、登录页标语和页脚版权；租户也能设置自己的一份，没填的沿用平台的。

站点设置还没取到时，页面用 `frontend/.env` 里的 `VITE_APP_TITLE`、`VITE_APP_LOGO`、`VITE_APP_SUBTITLE`、`VITE_APP_DESCRIPTION`，这几个构建前改好；本地改了要重启 `pnpm dev`。

## 选布局

`DEFAULT_LAYOUT_MODE` 可以填七种，偏好设置的「布局」页里能逐个预览：

| 值 | 名称 | 适合 |
| --- | --- | --- |
| `side` | 垂直 | 左侧菜单，层级较深时 |
| `side_mixed` | 双列 | 一级图标栏加二级菜单，省横向空间 |
| `top` | 水平 | 菜单少、层级浅 |
| `mix` | 混合垂直 | 一级在顶部、二级在左侧，模块多时 |
| `header_mix` | 混合双列 | 顶部一级，左侧两列 |
| `header_sidebar` | 侧边 | 顶部品牌栏，左侧完整菜单 |
| `full` | 内容全屏 | 不显示导航 |

侧栏、顶栏、标签栏、面包屑、页脚都能单独开关，它们的缺省值在 `packages/stores/app/layout.ts`。

<FeUiLayoutRegionsDiagram />

## 改底色、边框和状态色

除主色外的颜色在 `variables.css`，亮色写在 `:root`，暗色写在 `.dark`。值是 HSL 的三个分量，不带 `hsl()`：

```css [frontend/packages/design/variables.css]
:root {
  --background-deep: 216 20% 95%; /* 页面底色 */
  --card: 0 0% 100%; /* 卡片、表格 */
  --border: 240 6% 90%;
  --success: 142 71% 45%; /* 成功、警告、错误各一个 */
}

.dark {
  --background-deep: 220 13% 9%;
}
```

改了底色却没变化，多半是「动态取色」开着：它从主色推出一整套底色和边框，盖住这里的值，缺省是开的。想用自己配的底色，把 `packages/stores/app/theme.ts` 里 `themeDynamicColor` 的缺省值从 `true` 改成 `false`，它在 `ref` 和 `bindPersist` 两行各写了一次。成功、警告、错误这几个状态色不受动态取色影响。

## 自己写样式

能用组件就不写样式。要写时，颜色、间距、圆角、字号、字重只取 `--xh-*` 变量，这样换主色、换暗色、调字号和粗细时你的页面也跟着变：

```vue
<template>
  <section class="plan-card">
    <h3 class="plan-card__title">
      {{ title }}
    </h3>
  </section>
</template>

<style scoped>
.plan-card {
  padding: var(--xh-space-4);
  background-color: var(--xh-bg-surface);
  border: var(--xh-stroke-thin) solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  transition: border-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.plan-card:hover {
  border-color: var(--xh-border-strong);
}

.plan-card__title {
  font-size: var(--xh-font-size-md);
  color: var(--xh-fg-default);
}
</style>
```

常用的变量：

| 用途 | 变量 |
| --- | --- |
| 文字 | `--xh-fg-default`、`--xh-fg-muted`（次要）、`--xh-fg-brand`、`--xh-fg-danger` |
| 底色 | `--xh-bg-surface`（卡片）、`--xh-bg-subtle`（浅灰块）、`--xh-bg-brand` |
| 间距 | `--xh-space-1`、`-2`、`-3`、`-4`… |
| 圆角 | `--xh-shape-control`（按钮、输入框）、`--xh-shape-surface`（卡片）、`--xh-shape-inset`（嵌在里面的小块） |
| 字号 | `--xh-font-size-xs`、`-sm`、`-md`、`-lg` |
| 字重 | `--xh-font-weight-regular`、`-medium`、`-semibold`、`-bold` |

排版类的样式用 Tailwind 更省事，颜色类名也接到了同一套变量上，如 `bg-card`、`text-muted-foreground`、`border-border`：

```vue
<div class="flex items-center gap-2 text-muted-foreground">
```

还有几条由检查把关：

- 不写死颜色、像素值和字重数字，也不写 `--radius` 这类应用内部变量。
- 方向写逻辑属性：`margin-inline-start`，不写 `margin-left`。
- 过渡逐个列出属性，不写 `transition: all`。

写完在 `frontend/` 里跑这三个：

```bash
pnpm lint         # 样式写法
pnpm px:check     # 有没有新增的像素值
pnpm token:check  # 有没有写错的变量名
```

::: warning
表格列的 `render` 里用 `h()` 画出来的元素不带当前页面的 `scoped` 标记，给它写的样式要包一层 `:deep()`。
:::

## 在顶栏加一个按钮

模块不用改布局的代码，在自己的 `setup.ts` 里登记就行。聊天的顶栏按钮就是这样加的：

```ts [src/modules/orders/setup.ts]
import { registerShellExtension } from '~/stores'
import MyHeaderButton from './components/MyHeaderButton.vue'

export default function setup(): void {
  registerShellExtension({
    headerToolbarItems: [MyHeaderButton], // 顶栏右侧
    overlays: [], // 全局的抽屉、浮层
  })
}
```

按钮要不要显示由组件自己判断，例如没有权限时不渲染。

## 相关

- [常用组件与图标](/basics/components)：先看有没有现成的组件
- [自定义页面](/basics/custom-page)：不是列表的页面怎么排版
