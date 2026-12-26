来源：https://basicapp.docs.xihanfun.com/basics/custom-page

# 自定义页面

详情页、统计页、多页签的页面套不进[列表页](/basics/list-page)，就自己写一个 Vue 文件。取数、加载中、出错重试、刷新、标签页缓存都有固定写法，照着下面几节拼。

## 文件放在哪

和列表页一样：后端[登记页面](/basics/page)，前端按路由放文件。只从别处跳过来、不进菜单的页面加 `visible: false`：

```csharp [OrganizationPages.cs]
public static PageDescriptor PositionDetail { get; } = new(
    "organization.position-detail", "/organization/positions/detail",
    "organization.positions.detail_title", "lucide:briefcase", 111,
    OrganizationPermissions.PositionsRead, visible: false);
```

对应的文件是 `src/modules/organization/views/positions/detail/index.vue`。登记的页面还要加进 `All`，漏了打开就是 404。

内容不多的详情不用单独做页面，在列表页里放一个弹窗就够，看 `src/modules/organization/views/positions`。

## 写一个详情页

路由里不能写 `/:id`，要看哪一条用查询参数传：

```ts
void router.push({ path: '/organization/positions/detail', query: { id: String(row.id) } })
```

页面取出 `id`，加载中、出错和内容三种情况都要画：

```vue [views/positions/detail/index.vue]
<script lang="ts" setup>
import type { ResponseOf } from '~/contracts'
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute } from 'vue-router'
import { positions as positionsApi } from '~/contracts'
import { formatDate, orDash } from '~/utils'

defineOptions({ name: 'OrganizationPositionDetailView' })

const { t } = useI18n()
const id = String(useRoute().query.id ?? '') // 进页面时取一次，不要写成 computed

const position = ref<ResponseOf<'positions.get'> | null>(null)
const loading = ref(false)
const error = ref('')

async function load() {
  loading.value = true
  error.value = ''
  try {
    position.value = await positionsApi.get({ id })
  }
  catch (e) {
    position.value = null
    error.value = (e as Error).message // 后端给的原因，已按界面语言翻译
  }
  finally {
    loading.value = false
  }
}

onMounted(load)
</script>

<template>
  <!-- is-loading 时盖一层半透明的罩，旧内容还看得见 -->
  <div class="position-detail xh-loading-stage" :class="{ 'is-loading': loading }">
    <div class="xh-loading-stage__veil">
      <XhSpinner />
    </div>
    <XhEmptyStateRoot v-if="error">
      <XhEmptyStateTitle>{{ t('common.messages.load_failed') }}</XhEmptyStateTitle>
      <XhEmptyStateDescription>{{ error }}</XhEmptyStateDescription>
      <XhEmptyStateAction>
        <XhButton variant="subtle" size="sm" @click="load">
          {{ t('common.actions.refresh') }}
        </XhButton>
      </XhEmptyStateAction>
    </XhEmptyStateRoot>
    <XhDescriptionsRoot v-else-if="position" :columns="2" variant="outline">
      <XhDescriptionsItem>
        <XhDescriptionsLabel>{{ t('organization.positions.fields.name') }}</XhDescriptionsLabel>
        <XhDescriptionsValue>{{ position.name }}</XhDescriptionsValue>
      </XhDescriptionsItem>
      <XhDescriptionsItem>
        <XhDescriptionsLabel>{{ t('organization.positions.fields.created_at') }}</XhDescriptionsLabel>
        <XhDescriptionsValue>{{ orDash(formatDate(position.createdAt)) }}</XhDescriptionsValue>
      </XhDescriptionsItem>
    </XhDescriptionsRoot>
  </div>
</template>

<style scoped>
.position-detail {
  min-block-size: 100%;
  padding: var(--xh-space-3);
}
</style>
```

- 记录被删了，后端返回 404 和一句说明，走的就是出错那一支，不用另外判断。
- 模板只留一个根元素，写了两个，切换页面时就没有动画。
- 顶部要固定、只滚下面的内容，外层换成 `XPageShell`，顶部放进它的 `#header`。

完整的同类页面看 `src/modules/tenancy/views/subscription`。

## 和标签页怎么配合

标签按完整地址区分，`?id=1` 和 `?id=2` 是两个标签、两个独立的页面，所以不用监听 `id` 变化。标签上的名字都是页面标题，把记录名写在页面顶部才分得清。

切走再切回来时发生什么，由登记页面时的 `keepAlive` 决定：

| | 不写（缺省） | `keepAlive: true` |
| --- | --- | --- |
| 切回标签 | 页面重建，重新取数 | 原样还在，`onMounted` 不再执行 |
| 关掉标签再打开 | 新的页面 | 新的页面 |
| 适合 | 详情、统计 | 填了一半的内容、长列表 |

::: warning
`useRoute()` 说的是浏览器当前的地址。页面被缓存在后台时它已经是别的页面的，`id` 写成 `computed` 会变成空，还可能多发一次请求。
:::

## 怎么刷新

标签栏的刷新按钮会重建当前页面，不用写代码。页面自己的刷新按钮调 `load` 就行。

开了 `keepAlive` 又想切回来时看到新数据，在 `onActivated` 里取。它第一次打开时也会触发，所以要记一下是不是离开过：

```ts
let left = false
onDeactivated(() => left = true)
onActivated(() => {
  if (left)
    void load()
  left = false
})
```

定时刷新要在 `onDeactivated` 和 `onBeforeUnmount` 里都停掉，否则切走后还在请求，照 `src/modules/files/views/export-center` 写。数据一变就要看到的，用[实时推送](/advanced/realtime)。

## 一页放几个页签

每个页签写成一个组件，`lazy-mount` 让没点开的页签先不取数：

```vue
<script lang="ts" setup>
const activeTab = ref<'messages' | 'calls'>('messages')
</script>

<template>
  <div class="audit-page">
    <XhTabsRoot v-model:value="activeTab" variant="line" lazy-mount>
      <XhTabsList>
        <XhTabsTrigger value="messages">{{ t('chat.audit.tab_messages') }}</XhTabsTrigger>
        <XhTabsTrigger value="calls">{{ t('chat.audit.tab_calls') }}</XhTabsTrigger>
        <XhTabsIndicator />
      </XhTabsList>
      <XhTabsContent value="messages"><ChatAuditMessagesTab /></XhTabsContent>
      <XhTabsContent value="calls"><ChatAuditCallsTab /></XhTabsContent>
    </XhTabsRoot>
  </div>
</template>
```

页签里放 `SchemaPage` 时表格会没有高度，要把高度一层层传下去，直接抄 `src/modules/chat/views/audit/index.vue` 末尾的样式。按权限显示页签，看 `src/modules/access/views/delegations`。

## 画统计图表

柱状图和折线图用 `XhCartesianChartRoot`，饼图用 `XhPieChartRoot`。给出数据行，再说明哪个字段当横轴、哪个当数值：

```vue
<script lang="ts" setup>
import type { DayRange, NodeStatistics } from './statistics'
import type { CartesianSeries } from '@xihan-ui/headless'
// ~/components：XChartInView、XDateRangePicker；~/composables：toastLoadFailed
// ~/contracts：workflowInstances；./statistics：defaultRange、toStatisticsRequest

const { t, locale } = useI18n()
const range = ref<DayRange>(defaultRange(Date.now()))
const rows = ref<NodeStatistics[]>([])
const series = computed<CartesianSeries[]>(() => [
  { id: 'handled', mark: 'bar', x: 'nodeName', y: 'handled', name: t('workflow.statistics.col_handled') },
])

let seq = 0
async function load() {
  const current = ++seq
  try {
    const result = await workflowInstances.statistics(toStatisticsRequest(range.value, null))
    // 连着换条件时，先发的请求可能后回来，只认最后一次
    if (current === seq)
      rows.value = result.nodes
  }
  catch (error) {
    if (current === seq)
      toastLoadFailed(error)
  }
}
watch(range, load, { immediate: true })
</script>

<template>
  <div>
    <XDateRangePicker :value="range" :clearable="false" @update:value="value => range = value ?? defaultRange(Date.now())" />
    <p v-if="rows.length === 0">{{ t('common.no_data') }}</p>
    <XChartInView v-else>
      <XhCartesianChartRoot :data="rows" :series="series" :locale="locale" :aria-label="t('workflow.statistics.nodes_title')" />
    </XChartInView>
  </div>
</template>
```

`mark` 换成 `line` 就是折线。`XChartInView` 让图表滚进视口再播动画，高度用 `--xh-chart-height` 调。数字卡片加表格的统计页看 `src/modules/workflow/views/statistics`，各种图表看 `src/modules/workbench/views/dashboard/components/charts`。

## 相关

- [页面状态](/basics/page-state)：几个页面共用数据、没保存时提醒、记住用户的选择
- [常用组件与图标](/basics/components)：页面里的按钮、确认框、弹窗表格
- [报表与数据大屏](/mastery/reporting)：不写代码做统计页
