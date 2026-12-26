来源：https://basicapp.docs.xihanfun.com/basics/components

# 常用组件与图标

按钮、确认框、消息提示、弹窗里的表格、图标，后台页面反复要用的都有现成的，外观和交互全站一致。这里讲去哪找、怎么用。

## 先去哪里找

按这个顺序，前一处有就不往后找：

1. **`~/components` 里的 `X*`**：应用自己的业务组合，如 `XDataTable`、`XUserAvatar`。用时要 import。
2. **[XiHan.UI](https://ui.docs.xihanfun.com) 的 `Xh*`**：按钮、标签页、抽屉这些基础部件。模板里直接写，不用 import；在脚本的渲染函数里用时，才从 `@xihan-ui/vue` 引入。
3. **都没有才自己写**。只有这个模块用的放 `src/modules/<包>/components/`，几个模块都要用的放 `packages/components/`，名字以 `X` 开头。

项目只用这一套组件库，不要再装别的。缺一种基础控件、或者组件本身有问题，到组件库里加、到组件库里修，不在页面里另造一个，本地联调见[联调框架与组件库](/engineering/source-debugging)。

<FeUiComponentChoiceDiagram />

## 放一个按钮：先确认，再提示结果

```vue
<script lang="ts" setup>
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, Icon } from '~/components'
import { confirmDanger, runWithToast } from '~/composables'
import { positions as positionsApi } from '~/contracts'
import { usePermission } from '~/hooks'
import { throwOnFailed } from '~/request'

const props = defineProps<{ id: string, name: string }>()
const emit = defineEmits<{ removed: [] }>()
const { t } = useI18n()
const { hasPermission } = usePermission()

async function remove() {
  // 用户点了取消返回 false
  if (!await confirmDanger({ title: t('common.actions.delete'), content: deleteConfirmText(t, props.name) }))
    return
  // 成功提示后执行第三个参数，失败提示后端给的原因
  await runWithToast(
    'delete',
    async () => throwOnFailed(await positionsApi.delete({ ids: [props.id] })),
    () => emit('removed'),
  )
}
</script>

<template>
  <XhButton v-if="hasPermission('organization.positions.delete')" variant="outline" tone="danger" size="sm" @click="remove">
    <XhButtonPrefix>
      <Icon icon="lucide:trash-2" />
    </XhButtonPrefix>
    <XhButtonLabel>{{ t('common.actions.delete') }}</XhButtonLabel>
  </XhButton>
</template>
```

按钮的 `variant` 定形态（`solid`、`outline`、`subtle`、`ghost`），`tone` 定语气（`brand`、`danger` 等）。只有图标的按钮用 `XIconButton`，`label` 既是悬停提示，也是读屏软件读的名字：

```vue
<XIconButton icon="lucide:refresh-cw" :label="t('common.actions.refresh')" @click="reload" />
```

## 弹提示、弹确认框

都从 `~/composables` 引入，组件外（如请求拦截、store）也能调：

| 场景 | 用什么 |
| --- | --- |
| 用户刚点了一下，告诉他结果 | `toast.success / info / warning / danger`，在页面顶部 |
| 系统主动推来的消息 | `notification.info(title, { … })`，在右下角 |
| 做之前先问一句 | `dialog.confirm`；删除一类用 `confirmDanger` |
| 问一两个值 | `prompt({ title, fields, onOk })`，返回填的值，取消返回 `null` |
| 要等一会儿、有进度的事 | [灵动岛](/mastery/dynamic-island) |

保存、删除、启停直接用上面的 `runWithToast`，不用自己写成功与失败的提示。

## 弹窗和抽屉里的表格

整页列表用[列表页](/basics/list-page)，弹窗、抽屉里的小表格用 `XDataTable`，两者长得一样：

```vue
<script lang="ts" setup>
import type { XDataTableColumn } from '~/components'
// …
interface Member { id: string, name: string, active: boolean }

const columns = computed<XDataTableColumn<Member>[]>(() => [
  { key: 'name', title: t('identity.external_parties.col_name'), minWidth: 160 },
  {
    key: 'actions',
    title: t('component.schema_page.actions_column'),
    width: 90,
    render: row => renderRowActionMenu(
      [{ key: 'remove', title: t('common.actions.delete'), icon: 'lucide:trash-2', tone: 'danger' }],
      t('component.schema_page.more'),
      key => onRowAction(key, row),
    ),
  },
])
</script>

<template>
  <XDataTable row-key="id" :columns="columns" :data="members" :loading="loading" />
</template>
```

`row-key` 要写，缺省取的是 `basicId`。要分页就传 `:pagination`。

## 用图标

图标写成「图标集:名称」。菜单、操作按钮、通知里的图标都是这样一个字符串，页面里用 `Icon` 画出来：

```vue
<Icon icon="lucide:briefcase" width="20" />
```

写好了却是空的，多半是名字拼错，或图标集不在下面这几个里。图标打包在前端里，不联网，内网部署照常显示。能用的图标集有 `lucide`、`tabler`、`mdi`、`simple-icons`、`carbon`、`ep`、`heroicons`，优先用 `lucide`，风格统一。大小和颜色跟着文字走。

不知道有哪些图标，打开「菜单管理」新增一项，点图标那一格，里面能按名字搜。想在自己的表单里也让用户这样选，用 `<IconPicker v-model="form.icon" />`。

要加一套图标：在 `frontend/` 装上 `@iconify-json/<图标集>`，再到 `packages/iconify/offline.ts` 的 `ICON_SET_META` 和 `PACKAGE_LOADERS` 各加一行。

## 还有哪些现成的

- **显示**：`XUserAvatar` 头像（没有图时显示名字首字）、`XJsonBlock` 可折叠的 JSON、`renderTag` 表格里的彩色标签。
- **提示**：`XTooltip` 悬停说明、`XHelpTip` 问号、`XPopconfirm` 按钮旁边的小确认框。
- **长内容编辑**：`XContentEditorField`，表单里只占一小块，点开在大弹窗里编辑；代码、Markdown、富文本编辑器分别是 `XCodeEditor`、`XMdEditor`、`XRichTextEditor`。
- **授权**：`XPermissionTransfer`、`XGrantTransfer`，左右两栏挪动。
- **函数**：`copyToClipboard`、`formatDate`、`orDash`（空值显示短横）、`downloadBlob`，都在 `~/utils`。

每个组件的属性写在源码的 `defineProps` 上，逐条有注释，目录是 `packages/components/common/`。

## 相关

- [编辑表单](/basics/form)：输入框、下拉、日期这些控件怎么选
- [布局、主题与样式](/basics/theme)：自己写样式时颜色和间距从哪取
