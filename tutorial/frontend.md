来源：https://basicapp.docs.xihanfun.com/tutorial/frontend

# 第一个功能：前端

接着[后端篇](/tutorial/backend)做「仓库管理」的页面：带搜索、排序、分页的列表，加上新增、编辑和删除。请求函数和类型由后端契约生成，表格由一份字段声明派生，要写的主要是两个文件和一份文案。

除了导出契约，下面的命令都在 `frontend/` 目录执行；文件路径从 `frontend/src/modules/wms/` 算起。

## 1. 更新契约

先让前端认得后端新加的接口。**停掉后端**，不然编译时会报 `MSB3027` 文件被占用。然后在仓库根目录导出契约，再生成前端代码：

```powershell
dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"
```

```powershell
cd frontend; pnpm gen:contracts
```

**应该看到**：`packages/contracts/operations.ts` 里有五行 `warehouses.*`。没有就是后端还没装上这个包，回上一篇第 9 步。

现在可以写 `import { warehouses } from '~/contracts'` 了，五个操作和它们的类型都在里面。以后每次改了后端的请求、响应或权限码，都要重做这一步。

## 2. 建模块目录

`src/modules/` 下一个目录对应后端一个包，目录名是小写包名。先放启动文件和中文文案：

::: code-group

```ts [setup.ts]
import { registerModuleLocales } from '~/locales'

/** 仓储包的启动钩子：登记本包文案 */
export default function setup(): void {
  registerModuleLocales(import.meta.glob<{ default: Record<string, unknown> }>('./locales/*.ts'))
}
```

```ts [locales/zh-CN.ts]
export default {
  wms: {
    warehouses: {
      title: '仓库管理',
      create_title: '新增仓库',
      edit_title: '编辑仓库',
      keyword: '关键字',
      keyword_placeholder: '编码或名称',
      actions: {
        create: '新增仓库',
      },
      fields: {
        code: '编码',
        name: '名称',
        address: '地址',
        status: '状态',
        created_at: '创建时间',
      },
      status: {
        active: '启用',
        disabled: '停用',
      },
    },
  },
}
```

:::

`wms.warehouses.title` 就是后端 `WmsPages` 里登记的标题键，菜单和标签页都用它。

和后端一样，10 种语言的键要一致，先复制出另外九份，之后再翻译：

```powershell
cd src/modules/wms/locales; 'en-US','zh-TW','ja-JP','ko-KR','de-DE','fr-FR','es-ES','pt-BR','ru-RU' | ForEach-Object { Copy-Item zh-CN.ts "$_.ts" }; cd ../../../..
```

执行 `pnpm i18n:check`，**应该看到**「通过」。少了文件或少了键，它会逐个点名。

## 3. 取数据与保存

把和接口打交道的部分放进 `use-warehouses.ts`，页面只管显示：

```ts [views/warehouses/use-warehouses.ts]
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { PageQueryMapping, ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { toPageRequest, toSchemaPageResult, warehouses as warehousesApi } from '~/contracts'
import { throwOnFailed } from '~/request'
import { blankToNull } from '~/utils'

export type WarehouseRow = ResponseOf<'warehouses.list'>['items'][number]
export type WarehouseStatus = WarehouseRow['status']

/** 搜索字段按什么比较，要在后端 WarehouseQueries 支持的范围里 */
const WAREHOUSE_QUERY: PageQueryMapping = {
  filters: { status: 'eq' },
}

/** 列表页的数据源：怎么取一页、怎么删一行 */
export function warehousesResource(): SchemaResource<WarehouseRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await warehousesApi.list(toPageRequest(params, WAREHOUSE_QUERY)),
      params,
    ),
    // 批量接口部分失败时也返回成功，throwOnFailed 把失败的挑出来报错
    remove: async id => throwOnFailed(await warehousesApi.delete({
      ids: [
        String(id),
      ],
    })),
  }
}

/** 新增与编辑共用的弹窗 */
export function useWarehouseEditor() {
  const open = ref(false)
  const submitting = ref(false)
  const editing = ref<WarehouseRow | null>(null)
  const form = reactive({
    code: '',
    name: '',
    address: '',
    status: 'Active' as WarehouseStatus,
  })
  const isEdit = computed(() => editing.value !== null)

  /** 打开弹窗：给了行就是编辑，没给就是新增 */
  function start(row: WarehouseRow | null = null) {
    editing.value = row
    form.code = row?.code ?? ''
    form.name = row?.name ?? ''
    form.address = row?.address ?? ''
    form.status = row?.status ?? 'Active'
    open.value = true
  }

  /** 保存：成功才关弹窗，失败抛给页面提示 */
  async function submit(): Promise<void> {
    submitting.value = true
    try {
      const name = form.name.trim()
      const address = blankToNull(form.address)
      if (editing.value) {
        await warehousesApi.update({
          id: editing.value.id,
          name,
          address,
          status: form.status,
        })
      }
      else {
        await warehousesApi.create({
          code: form.code.trim(),
          name,
          address,
        })
      }
      open.value = false
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    submitting,
    form,
    isEdit,
    start,
    submit,
  }
}
```

## 4. 写页面

后端登记的路由是 `/wms/warehouses`，所以文件放在 `views/warehouses/index.vue`：

```vue [views/warehouses/index.vue]
<script lang="ts" setup>
import type { WarehouseRow, WarehouseStatus } from './use-warehouses'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { computed, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, renderTag, SchemaPage, XEditModal, XInput, XSelect } from '~/components'
import { runWithToast, useFieldErrors } from '~/composables'
import { useWarehouseEditor, warehousesResource } from './use-warehouses'

defineOptions({ name: 'WmsWarehousesView' })

const { t } = useI18n()
const resource = warehousesResource()
const editor = useWarehouseEditor()
const page = ref<SchemaPageInstance | null>(null)

/** SchemaPage 的行类型是宽的，用到时转成本页的行 */
const asRow = (row: object) => row as WarehouseRow

function statusLabel(status: WarehouseStatus): string {
  return status === 'Active'
    ? t('wms.warehouses.status.active')
    : t('wms.warehouses.status.disabled')
}

const statusOptions = computed(() => (['Active', 'Disabled'] as const).map(value => ({
  label: statusLabel(value),
  value,
})))

/** 一个字段声明一次，搜索框和表格列都从这里来 */
const fields = computed<ListFieldSchema[]>(() => [
  // 只用来搜索、不出列
  {
    key: 'keyword',
    title: t('wms.warehouses.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('wms.warehouses.keyword_placeholder'),
  },
  {
    key: 'code',
    title: t('wms.warehouses.fields.code'),
    dataType: 'string',
    sortable: true,
    minWidth: 140,
  },
  {
    key: 'name',
    title: t('wms.warehouses.fields.name'),
    dataType: 'string',
    sortable: true,
    minWidth: 180,
  },
  {
    key: 'address',
    title: t('wms.warehouses.fields.address'),
    dataType: 'string',
    minWidth: 220,
  },
  {
    key: 'status',
    title: t('wms.warehouses.fields.status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    render: row => renderTag(statusLabel(asRow(row).status), asRow(row).status === 'Active'
      ? 'success'
      : 'danger'),
    width: 100,
  },
  {
    key: 'createdAt',
    title: t('wms.warehouses.fields.created_at'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'wms.warehouses',
  pageName: t('wms.warehouses.title'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  batchRemovable: true,
  removePermission: 'wms.warehouses.delete',
  // 没有对应权限的人看不到按钮
  actions: [
    {
      key: 'create',
      title: t('wms.warehouses.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'wms.warehouses.create',
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'wms.warehouses.update',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:trash-2',
      permission: 'wms.warehouses.delete',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).name),
    },
  ],
}))

/** 弹窗的保存按钮靠这个 id 找到表单 */
const formId = useId()
const required = (field: string) => t('common.messages.field_required', { field })

/** 前端查出的问题显示在字段下方，没问题的给 false */
const errors = useFieldErrors({
  root: formId,
  validate: () => ({
    code: !editor.isEdit.value && !editor.form.code.trim() && required(t('wms.warehouses.fields.code')),
    name: !editor.form.name.trim() && required(t('wms.warehouses.fields.name')),
  }),
})

function reload() {
  void page.value?.reload()
}

function openEditor(row: WarehouseRow | null = null) {
  errors.clear()
  editor.start(row)
}

/** 按钮点击都到这里，删除已经确认过了 */
function onAction({ key, row }: SchemaActionPayload) {
  if (key === 'create')
    openEditor()
  else if (key === 'edit' && row)
    openEditor(asRow(row))
  else if (key === 'delete' && row)
    void runWithToast('delete', () => resource.remove?.(asRow(row).id), reload)
}

/** 成功提示并刷新列表；后端拒绝时提示原因，弹窗不关 */
async function onSubmit() {
  if (errors.check())
    await runWithToast('save', () => editor.submit(), reload)
}
</script>

<template>
  <SchemaPage ref="page" :schema="schema" @action="onAction">
    <XEditModal
      v-model:show="editor.open.value"
      :title="editor.isEdit.value ? t('wms.warehouses.edit_title') : t('wms.warehouses.create_title')"
      :loading="editor.submitting.value"
      :form-id="formId"
    >
      <XhFormRoot :id="formId" class="xh-edit-form-grid" @submit="onSubmit">
        <XhFieldRoot :invalid="errors.invalid('code')" :required="!editor.isEdit.value">
          <XhFieldLabel>{{ t('wms.warehouses.fields.code') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.code" name="code" :disabled="editor.isEdit.value" />
          </XhFieldControl>
          <XhFieldErrorText>{{ errors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="errors.invalid('name')" required>
          <XhFieldLabel>{{ t('wms.warehouses.fields.name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.name" name="name" />
          </XhFieldControl>
          <XhFieldErrorText>{{ errors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-if="editor.isEdit.value">
          <XhFieldLabel>{{ t('wms.warehouses.fields.status') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="editor.form.status" name="status" :options="statusOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('wms.warehouses.fields.address') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.address" name="address" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>
```

不用注册路由，也不用改菜单，两样都由后端登记的页面生成。

执行 `pnpm type-check`，**应该看到**没有任何报错。报 `not assignable to parameter of type 'never'`，说明契约里没有这几个接口，回第 1 步。

## 5. 让租户看到它

仓库的权限码是给租户的，平台账号 `superadmin` 看不到这个菜单。租户能用哪些功能又由套餐决定，新功能要先放行一次：

1. 重启后端，它会把新页面写进菜单。
2. 用 `superadmin` 登录，打开「租户管理 › 套餐管理」，在租户所用套餐（如企业版）那一行点「更多 › 权限白名单」。
3. 左边勾上「仓库」，点中间的 `›` 移到「已放行」，保存。
4. 退出，用租户账号登录。

**应该看到**：左侧出现「仓库管理」，点开就能新增、搜索、编辑和删除。试一下重复的编码：保存时提示「仓库编码 'SH-01' 已被占用。」，弹窗不关。这句话来自后端的文案文件。

不对的时候照现象找：

| 现象 | 原因 |
| --- | --- |
| 「权限白名单」里找不到「仓库」 | 后端没重启，或 `WmsFeature` 里没有 `AddPermissionCatalog` |
| 菜单里没有「仓库管理」，直接输地址是「页面不存在」 | 套餐没放行，或者登录的是平台账号；都对就看 `WmsFeature` 里有没有 `AddPageCatalog` |
| 菜单有，点开是「页面不存在」 | 文件不在 `views/warehouses/index.vue`，浏览器控制台会写出它在找哪个文件 |
| 菜单有，点了没反应，还停在原来的页面 | 页面代码加载失败，多半是契约没更新或 `import` 写错。控制台不会报错，执行 `pnpm type-check` 看原因 |
| 菜单和列名显示成 `wms.warehouses.title` | 少了 `setup.ts`，或文案里没有这个键 |
| 提示「搜索字段 status 没有登记后端筛选运算符」 | `WAREHOUSE_QUERY` 里没写这个字段 |

## 提交之前

先补上版权头，再跑全部门禁：

```powershell
node scripts/check-headers.mjs --write
```

```powershell
pnpm check
```

它会查类型、排版、文案、权限码和契约是否一致。排版问题用 `pnpm lint:fix` 自动修。契约和生成的文件跟后端代码一起提交。

## 相关

- 加导入导出、批量操作，换成树表：[列表页](/basics/list-page)
- 更多字段控件、下拉选项从哪来：[编辑表单](/basics/form)
- 下一张表不想手写：[代码生成](/tutorial/code-generation)
