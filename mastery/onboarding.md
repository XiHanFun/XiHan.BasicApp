来源：https://basicapp.docs.xihanfun.com/mastery/onboarding

# 欢迎页与页面引导

新人第一次打开一个页面，气泡一步步指给他看搜索在哪、按钮在哪；系统升级后第一次登录，先放一段新版亮点。两样都是现成的，看过一次就不再打扰，记录跟着账号走，换一台电脑也不会重播。

你要做的只是写清楚介绍什么。

## 给列表页加引导

搜索、列设置、分页这些通用的东西，列表页自带介绍。本页特有的几步写在 `schema` 的 `guide` 里：

```ts [index.vue]
import { schemaGuideTarget, SchemaPage } from '~/components'

const schema = computed<PageSchema>(() => ({
  pageCode: 'organization.positions',
  // …
  guide: {
    version: 1,
    steps: [
      {
        id: 'create',
        target: schemaGuideTarget.action('create'), // 指向某个操作按钮
        titleKey: 'organization.positions.guide.create.title',
        descriptionKey: 'organization.positions.guide.create.description',
      },
      {
        id: 'status',
        target: schemaGuideTarget.column('status'), // 指向某一列的表头
        titleKey: 'organization.positions.guide.status.title',
        descriptionKey: 'organization.positions.guide.status.description',
        placement: 'bottom',
      },
    ],
  },
}))
```

指向哪里有四种写法：`action(key)` 按钮、`column(key)` 表头、`cell(key)` 第一行的单元格、`rowActions()` 行尾的「更多」。不写 `target`，气泡就显示在屏幕中间。

不用操心有没有权限、列有没有被隐藏：此刻不在页面上的那一步会自动跳过，一步都不剩就整段不播。所以某一步没出现，先看它指的按钮或列是不是真在页面上，`key` 有没有写错。

步骤改了、想让看过的人再看一次，把 `version` 加一。

标题和说明填的是文案键，写在模块的 `locales/` 里，见[多语言与时区](/basics/i18n)。照抄的例子是用户管理，`src/modules/identity/views/users/index.vue`。

## 给其他页面加引导

不是 `SchemaPage` 的页面，在要指的元素上写 `data-guide`，再登记一次：

```vue [index.vue]
<script lang="ts" setup>
import { ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { usePageGuide } from '~/composables'

defineOptions({ name: 'OrdersBoardPage' })

const { t } = useI18n()
const root = ref<HTMLElement | null>(null)
const loaded = ref(false) // 数据回来后置为 true

usePageGuide({
  root: () => root.value,
  ready: () => loaded.value,
  chapters: () => [{
    key: 'page:orders.board', // page: 加页面编码，看没看过按它记
    version: 1,
    title: () => t('orders.board.title'),
    steps: () => [
      {
        id: 'publish',
        target: 'orders-publish',
        titleKey: 'orders.board.guide.publish.title',
        descriptionKey: 'orders.board.guide.publish.description',
      },
    ],
  }],
})
</script>

<template>
  <div ref="root">
    <XhButton data-guide="orders-publish">
      {{ t('orders.board.publish') }}
    </XhButton>
  </div>
</template>
```

`data-guide` 写在按钮本身上，不要写在外面的容器上，否则高亮框会比按钮大一圈。`ready` 返回 `true` 之前不会开始播。

::: tip 本地看不到引导
开发环境缺省把引导和欢迎页都关了，免得每次都弹。在 `frontend/.env.development.local` 里写 `VITE_APP_GUIDE=true`、`VITE_APP_WELCOME=true`，重启 `pnpm dev`。
:::

## 引导什么时候播，怎么再看一遍

第一次进页面、数据加载完就自动播。欢迎页开着、有公告没看完、屏幕锁着的时候先等着。看完、跳过、按 Esc 都算看过；没看完就换了页，下次进来还会播。

想再看一遍：

- 本页的：点标签栏右侧的「页面引导」图标。
- 顶栏、侧栏这些的：「帮助中心 › 项目概览」里的「界面导览」。

<FeUiGuideFlowDiagram />

## 在欢迎页里加一屏

用户登录后第一次遇到新版本，会全屏看到欢迎页：先问候，再逐屏介绍亮点，每屏左边是说明、右边是一段演示。要介绍你的功能，在模块的 `setup.ts` 里登记一屏：

```ts [src/modules/orders/setup.ts]
import { registerModuleLocales } from '~/locales'
import { registerWelcomeHighlights } from '~/stores'

export default function setup(): void {
  registerModuleLocales(import.meta.glob<{ default: Record<string, unknown> }>('./locales/*.ts'))
  registerWelcomeHighlights({
    release: '1.4', // 你的版本号的前两段
    key: 'orders',
    order: 10, // 小的在前
    icon: 'lucide:shopping-cart',
    categoryKey: 'orders.welcome.category',
    titleKey: 'orders.welcome.title',
    descriptionKey: 'orders.welcome.description',
    pointKeys: ['orders.welcome.point_batch', 'orders.welcome.point_export'],
    demo: () => import('./components/OrdersWelcomeDemo.vue'),
    page: 'orders.list', // 看不到这个页面的人，也看不到这一屏
    action: { labelKey: 'orders.welcome.action', to: '/orders/list' },
  })
}
```

`demo` 是一个普通的 Vue 组件，放什么都行：几块色块的动画、一张截图、缩小的界面。它只用来看，点不了，读屏软件也会跳过。现成的例子在 `src/modules/workbench/components/WorkbenchWelcomeDemo.vue`。

用户会看到哪一版，按 `frontend/package.json` 里的版本号来定：在登记过亮点、又不高于当前版本的里面取最新的一版，只放这一版的内容。所以只改最后一段的小版本不会再弹；要弹，就用新的 `release` 登记几屏。

::: warning
项目自带的亮点也登记了自己的 `release`。你把版本号改成自己的（比如从 `1.0.0` 开始）之后，它们比当前版本高，就不会出现了。
:::

按 Esc 或点「跳过」随时能关。想重看，点「帮助中心 › 项目概览」里的「新版亮点」。

<FeUiWelcomeStructureDiagram />

## 关掉它们

```ini [frontend/.env.production]
VITE_APP_WELCOME=false
VITE_APP_GUIDE=false
```

`.env.production` 照 `.env.example` 建。两个互不影响，关掉后重看的入口也一起收起。

## 相关

- [列表页](/basics/list-page)：`schema` 的其他写法
- [自定义页面](/basics/custom-page)：不是列表的页面怎么写
