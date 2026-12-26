来源：https://basicapp.docs.xihanfun.com/basics/form

# 编辑表单

新建和编辑大多在弹窗里做。`XEditModal` 管标题、保存和加载状态，`XhFormRoot` 管排布与提交，你只写字段、校验和保存。

## 写一个编辑弹窗

接着[列表页](/basics/list-page)的岗位例子，新建与编辑共用一个弹窗：

::: code-group

```vue [components/PositionEditModal.vue]
<script lang="ts" setup>
import type { ResponseOf } from '~/contracts'
import { reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XInput, XNumberInput } from '~/components'
import { runWithToast, useFieldErrors } from '~/composables'
import { positions as positionsApi } from '~/contracts'

type PositionRow = ResponseOf<'positions.list'>['items'][number]

defineOptions({ name: 'PositionEditModal' })
const emit = defineEmits<{ saved: [] }>()
const { t } = useI18n()

const open = ref(false)
const saving = ref(false)
const editing = ref<PositionRow | null>(null) // null 即新建
const form = reactive({ code: '', name: '', order: 0 as number | null })

const formId = useId()
// 返回「字段名 → 错误文案」，没问题的给 false
const errors = useFieldErrors({
  root: formId,
  validate: () => ({
    name: !form.name.trim() && t('common.messages.field_required', { field: t('organization.positions.fields.name') }),
    code: !form.code.trim() && t('common.messages.field_required', { field: t('organization.positions.fields.code') }),
  }),
})

function start(row: PositionRow | null) {
  editing.value = row
  Object.assign(form, { code: row?.code ?? '', name: row?.name ?? '', order: row?.order ?? 0 })
  errors.clear()
  open.value = true
}

async function save() {
  const body = { name: form.name.trim(), order: form.order ?? 0 }
  const row = editing.value
  // 更新是整体替换：表单里没有的字段（状态、说明）要原样带回
  if (row)
    await positionsApi.update({ id: row.id, status: row.status, description: row.description, ...body })
  else
    await positionsApi.create({ code: form.code.trim(), ...body })
}

async function onSubmit() {
  if (!errors.check())
    return
  saving.value = true
  // 成功才执行第三个参数；失败只提示原因，弹窗不关
  await runWithToast('save', save, () => {
    open.value = false
    emit('saved')
  })
  saving.value = false
}

defineExpose({ start })
</script>

<template>
  <!-- form-id 让弹窗的保存钮成为这张表单的提交钮 -->
  <XEditModal
    v-model:show="open"
    :title="editing ? t('organization.positions.edit_title') : t('organization.positions.create_title')"
    :loading="saving"
    :form-id="formId"
  >
    <XhFormRoot :id="formId" class="xh-edit-form-grid" novalidate @submit="onSubmit">
      <XhFieldRoot :invalid="errors.invalid('name')" required>
        <XhFieldLabel>{{ t('organization.positions.fields.name') }}</XhFieldLabel>
        <XhFieldControl>
          <XInput v-model:value="form.name" name="name" clearable />
        </XhFieldControl>
        <XhFieldErrorText>{{ errors.error('name') }}</XhFieldErrorText>
      </XhFieldRoot>
      <!-- 编码同样写，编辑时加 :disabled="!!editing"；两列排布，xh-span-2 占一整行 -->
      <XhFieldRoot class="xh-span-2">
        <XhFieldLabel>{{ t('organization.positions.fields.order') }}</XhFieldLabel>
        <XhFieldControl>
          <XNumberInput v-model:value="form.order" name="order" :min="0" />
        </XhFieldControl>
      </XhFieldRoot>
    </XhFormRoot>
  </XEditModal>
</template>
```

```vue [index.vue]
<script lang="ts" setup>
const editorRef = ref<InstanceType<typeof PositionEditModal> | null>(null)

function onAction({ key, row }: SchemaActionPayload) {
  if (key === 'create')
    editorRef.value?.start(null)
  else if (key === 'edit' && row)
    editorRef.value?.start(row as PositionRow)
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <PositionEditModal ref="editorRef" @saved="schemaPageRef?.reload()" />
  </SchemaPage>
</template>
```

:::

## 校验写在哪，错误显示在哪

- **前端能查出来的**都写进 `validate`，包括几个字段一起看的，如「结束不能早于开始」。提交时显示在字段下方，改对后自动消失。想一离开字段就提示，加 `@focusout="errors.reveal('code')"`。
- **后端返回的**（编码重复、没有权限）由 `runWithToast` 显示成顶部的轻提示，这句话怎么来的见[错误处理](/basics/error)。

## 选哪个控件

都从 `~/components` 引入，值用 `v-model:value` 绑定：

| 要填什么 | 控件 |
| --- | --- |
| 文本、密码、多行 | `XInput`，用 `type` 区分 |
| 数字 | `XNumberInput` |
| 下拉框，单选或多选 | `XSelect`，多选写 `multiple` |
| 选用户、选单据，边输边找 | `XCombobox` |
| 选部门这类有上下级的 | `XTreeSelect` |
| 两三个选项一眼看全 | `XSegmented` |
| 是与否 | `XhSwitch`（用 `v-model:checked`） |
| 日期、日期区间、时刻 | `XDatePicker`、`XDateRangePicker`、`XTimeField` |
| 一张图或一个附件 | `XFileRefUpload`，写法见[文件](/advanced/file) |

::: warning
`XhFieldControl` 里要恰好放一个输入控件。旁边再放个按钮会直接报错，整张表单出不来；按钮放到它外面。
:::

## 下拉框的选项从哪来

- 固定的几个值：直接写 `options`。
- 数据字典：`useDictOptions`，见[字典](/advanced/settings)。
- 别的接口，一次能取完：`useAsyncOptions(loadPositions)`，`loadPositions` 返回 `[{ label, value }]`。

部门是一棵树，给 `XTreeSelect` 用要转一下：

```ts
type DepartmentNode = ResponseOf<'departments.tree'>['items'][number]

function toOptions(nodes: DepartmentNode[]): TreeSelectOption[] {
  return nodes.map(node => ({ label: node.department.name, value: node.department.id, children: toOptions(node.children) }))
}
const departmentOptions = ref<TreeSelectOption[]>([]) // 类型来自 ~/types
departmentsApi.tree({ keyword: null }).then(({ items }) => departmentOptions.value = toOptions(items), toastLoadFailed)
```

## 选用户：边输边查

数据一次取不完时，给 `XCombobox` 写上 `remote`，按输入的字去后端查：

```ts
const userOptions = ref<SelectOption[]>([]) // 类型来自 ~/types

async function searchUsers(keyword: string) {
  try {
    const { items } = await usersApi.list({ page: { index: 1, size: 20 }, filters: [], sorts: [], keyword })
    userOptions.value = items.map(user => ({ label: user.displayName, value: user.id }))
  }
  catch (error) {
    toastLoadFailed(error)
  }
}
```

```vue
<XCombobox v-model:value="form.leaderId" remote clearable :options="userOptions" @search="searchUsers" />
```

- 打开弹窗时先调一次 `searchUsers('')`，不然打字前下拉是空的。
- 编辑时框里显示一串 ID，是选项里没有已选的那个人，照 `src/modules/organization/views/departments/use-departments.ts` 的 `searchLeaders` 补进去。
- 使用的人要有 `identity.users.read`，部门树要 `organization.departments.read`，没有会提示没有权限。

## 日期怎么存取

`XDatePicker` 的值是毫秒数，接口要的是 UTC 时间，打开和提交时各转一次；要选到时分加 `show-time`：

```ts
form.expiresAt = row.expiresAt ? Date.parse(row.expiresAt) : null
const expiresAt = form.expiresAt === null ? null : new Date(form.expiresAt).toISOString()
```

## 选了这个，那个跟着变

写在控件的事件里，不要用 `watch`：编辑回填时它也会触发，把原值清掉。

```ts
// <XTreeSelect :value="form.departmentId" @update:value="changeDepartment" …
function changeDepartment(id: string | number | null) {
  form.departmentId = id
  form.positionId = null
}
```

用 `v-if` 藏起来的字段，`validate` 里也要加同样的条件，否则点保存没反应，又看不到错误。

## 主单带几行明细

明细放一个数组，每行给一个自己的 `key`，用下标当 `key`，删中间一行时内容会串：

```ts
let nextKey = 0
const newLine = () => ({ key: nextKey++, name: '', quantity: 1 as number | null })
const lines = ref([newLine()])
```

写在 `XhFormRoot` 后面：

```vue
<div v-for="(line, index) in lines" :key="line.key" class="flex gap-2">
  <XInput v-model:value="line.name" :aria-label="t('orders.line_name')" />
  <XNumberInput v-model:value="line.quantity" :min="1" :aria-label="t('orders.quantity')" />
  <XIconButton icon="lucide:x" tone="danger" :label="t('common.actions.delete')" @click="lines.splice(index, 1)" />
</div>
<XhButton variant="dashed" size="sm" @click="lines.push(newLine())">{{ t('orders.add_line') }}</XhButton>
```

主单和明细放进同一个请求提交，后端在一个[事务](/basics/transaction)里存。带逐行标红的完整例子看 `src/modules/access/views/constraint-rules`。

## 给字段加说明

把 `XhFieldLabel` 换成 `XFieldLabel`，说明写在它的 `help` 上，字段名后面会出现一个问号。
