来源：https://basicapp.docs.xihanfun.com/frontend/icon

# 字体图标

应用里的图标统一写成 [Iconify](https://iconify.design) 的 `集合:名称` 字符串（如 `lucide:users`），由 `Icon` 组件从本地安装的图标集离线渲染。菜单、按钮、通知、看板小组件用的都是这一种写法，后端下发的图标也是这种字符串。

## 概念

### 为什么用字符串

菜单与通知的图标来自后端数据（页面登记、菜单管理、通知公告），只能是一个可存可传的值。`集合:名称` 字符串可以直接存进数据库、随菜单下发、在菜单管理里改，前端拿到就能画，不需要为每个图标写导入语句。

### 为什么离线

`Icon` 只认本地安装的图标集（`@iconify-json/*`），不访问 Iconify 的在线 API：

- 内网与离线部署照常显示，不依赖外部服务；
- 不向第三方发请求，符合严格的内容安全策略；
- 图标集随前端构建打包，版本固定，不会因为在线图标库更新而变样。

代价是只能用本地收录的七个图标集；要用别的集合，先把它装进来（见[扩展与二次开发](#扩展与二次开发)）。

### 什么时候不用它

- **组件库自己的图标**：关闭钮、展开箭头、勾选标记等由 XiHan.UI 自己画（`@xihan-ui/icons`），跟着组件库的令牌走，不要用 Iconify 图标替换（见 XiHan.UI 的[图标](https://ui.docs.xihanfun.com/guide/icons)）。
- **组件库菜单项的 `icon` 字段**：XiHan.UI 菜单部件的 `icon` 只收 `@xihan-ui/icons` 的图标记录，Iconify 图标要走插槽。SchemaPage 的操作菜单已经替你接好，直接写字符串即可。
- **设计器的菜单栏与工具栏**：宿主挂进设计器的命令用 `@xihan-ui/icons`（`packages/designers/host-icons.ts`），与设计器内置命令同一套。

## 图标集

| 图标集 | 加载 | 用途 |
| --- | --- | --- |
| `lucide` | 启动时预载 | 通用：菜单、按钮、操作；后端页面登记全部用它 |
| `tabler` | 启动时预载 | 部分页面 |
| `mdi` | 启动时预载 | 品牌等图标 |
| `simple-icons` | 启动时预载 | 第三方登录的品牌 logo（登录页、绑定页） |
| `carbon`、`ep`（Element Plus）、`heroicons` | 首次用到时加载 | 供挑选，挑中的可用作菜单等图标 |

图标集登记在 `packages/iconify/offline.ts` 的 `ICON_SET_META`（图标选择器的页签也按它排）。

## 解析与加载

<FeUiIconResolveDiagram />

`main.ts` 在挂载前调用 `setupIconifyOffline()` 装好预载的四个图标集，首屏图标直接显示。其余三个图标集在首次渲染到它的图标、或图标选择器切到它的页签时才加载，每个只加载一次：`Icon` 发现图标所在的图标集还没装就先装，装好后重新挂载这个图标（Iconify 的离线 Icon 不会因为图标集后到而重渲染）。所以菜单、标签栏、面包屑等常驻位置也能用它们，刷新后照常显示，只是首次出现时晚一拍。加载失败不会被记住，下次渲染时再试。

前缀不在本地图标集里的字符串什么都不画。

## 使用

```vue
<script setup lang="ts">
import { Icon } from '~/components'
</script>

<template>
  <Icon icon="lucide:sliders-horizontal" width="16" />
</template>
```

`Icon` 也可以从 `~/iconify` 引入；属性与插槽原样交给 Iconify 的离线 Icon（`width`、`height`、`rotate`、`flip` 等）。不写尺寸时高度缺省 `1em`，跟着周围文字走。

图标通常不需要单独写组件，直接把字符串交给接收它的地方：

| 位置 | 写法 |
| --- | --- |
| 菜单 | 后端 `<包>Pages.cs` 的 `PageDescriptor` 第四个参数，如 `new("settings.configs", "/settings/configs", "settings.configs.title", "lucide:sliders-horizontal", …)`；运营可以在菜单管理里改 |
| SchemaPage 的操作 | `actions` 每一项的 `icon` |
| 通知公告 | 通知的「图标」字段（图标选择器） |
| 灵动岛 | 活动的 `icon` 与 `leading` / `trailing` 小件的 `icon`，见[灵动岛](./dynamic-island) |
| 欢迎页亮点 | `registerWelcomeHighlights` 的 `icon`，见[新版欢迎页](./welcome) |

## 图标选择器

`IconPicker`（`~/components` 或 `~/iconify`）：一个按钮触发的对话框，按图标集分页签、按名称搜索、按需加载、可清除；`v-model` 绑定 `集合:名称` 字符串，不带集合前缀的值按 `lucide` 处理。菜单管理与通知公告的「图标」字段用它。

```vue
<IconPicker v-model="form.icon" :placeholder="t('access.menus.icon_placeholder')" />
```

它把外层表单字段（`XhFieldRoot`）的接线落在触发按钮上，字段标签点得到、读屏念得出，放在 `XFieldLabel` 下面即可。

## 约定

- 新增页面的图标在后端 `<包>Pages.cs` 的页面登记里写，菜单管理里可改；
- 优先用 `lucide`，保持风格一致；同一处的一组图标不要混用两个集合；
- 不在组件里内联 SVG 字符串，也不复制第三方图标库的运行时；
- 只有图标的操作要有可访问名称（`aria-label`）或提示，图标本身是装饰时不给它可访问名称。

## 进阶与大型项目建议

- **控制首屏体积**：每个图标集的 JSON 都不小，预载的几个会进首屏依赖。确定只用 `lucide` 的产品可以把其余图标集从预载里拿掉，改为首次用到时加载。
- **数据里的图标要能被画出来**：菜单、通知这些来自数据库的图标，如果是手写的字符串，前缀或名称写错就会空着。让运营用图标选择器挑，不要手填。
- **统一风格**：大型项目可以在评审里约定「菜单只用 lucide」，并在后端页面登记的测试里核对前缀，避免风格漂移。

## 扩展与二次开发

加一个 Iconify 图标集：

1. 在 `frontend/pnpm-workspace.yaml` 的 `catalog` 加 `@iconify-json/<集合>`，并在 `packages/iconify/package.json` 的依赖里以 `catalog:` 引用；
2. 在 `packages/iconify/offline.ts` 的 `ICON_SET_META` 与 `PACKAGE_LOADERS` 各加一项；
3. 要首屏就有的，加进 `PRELOAD_ICON_PACKAGES`。

图标选择器的页签与 `Icon` 的按需加载都读这两张表，不用另外接线。自有图标（企业 logo、行业符号）同样可以做成一份 [Iconify JSON](https://iconify.design/docs/types/iconify-json.html)，仿照 `PACKAGE_LOADERS` 加一个返回它的加载器，就能用 `自有前缀:名称` 的字符串引用。

## 常见问题

**菜单上的图标是空的？**
多半是前缀不在本地图标集里，或名称拼错了。在图标选择器里搜一下这个名称；离线模式不会去在线 API 补。

**新加的图标集，菜单上第一次出现时闪了一下？**
非预载的图标集首次用到时才加载，加载完重新挂载。常驻位置都要用的集合可以加进预载。

**想用组件库的图标替换 Iconify？**
组件库的图标只给组件内部和接受 `@xihan-ui/icons` 记录的部件用；业务图标仍用 Iconify 字符串，二者不混用。

## 延伸阅读

- [常用组件](./components) · [布局与主题](./theme) · [菜单与路由](./routing)
- XiHan.UI：[图标](https://ui.docs.xihanfun.com/guide/icons)
- Iconify：[Vue 组件](https://iconify.design/docs/icon-components/vue/) · [图标集 JSON 格式](https://iconify.design/docs/types/iconify-json.html)
