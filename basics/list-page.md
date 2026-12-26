来源：https://basicapp.docs.xihanfun.com/basics/list-page

# 列表页

后台大半页面都是「搜索、表格、分页、批量、导入导出」。这里把它们收成一份定义：你声明有哪些字段、数据从哪来，`SchemaPage` 就派生出整页。一个字段只写一次，搜索框、表格列、导出列、导入模板都用它。

## 写一个最小的列表页

以岗位列表为例，接口已经由后端生成好，前端只写这一个文件：

```vue [src/modules/organization/views/positions/index.vue]
<script lang="ts" setup>
import type { ListFieldSchema, PageSchema } from '~/components'
import type { PageQueryMapping } from '~/contracts'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { SchemaPage } from '~/components'
import { positions as positionsApi, toPageRequest, toSchemaPageResult } from '~/contracts'

defineOptions({ name: 'OrganizationPositionsView' })

const { t } = useI18n()

// 关键字之外的搜索字段，逐个写明后端按什么比较
const QUERY: PageQueryMapping = { filters: { status: 'eq' } }

const resource: PageSchema['resource'] = {
  page: async params => toSchemaPageResult(await positionsApi.list(toPageRequest(params, QUERY)), params),
}

const fields = computed<ListFieldSchema[]>(() => [
  // 只用来搜索、不出列的字段写 visible: false
  { key: 'keyword', title: t('organization.positions.keyword'), dataType: 'string', visible: false, searchable: true },
  { key: 'name', title: t('organization.positions.fields.name'), dataType: 'string', sortable: true },
  { key: 'code', title: t('organization.positions.fields.code'), dataType: 'string', sortable: true },
  {
    key: 'status',
    title: t('organization.positions.fields.status'),
    dataType: 'enum',
    searchable: true,
    options: [
      { label: t('organization.positions.status.active'), value: 'Active' },
      { label: t('organization.positions.status.disabled'), value: 'Disabled' },
    ],
  },
  { key: 'createdAt', title: t('organization.positions.fields.created_at'), dataType: 'datetime', sortable: true },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'organization.positions', // 每个人的表格设置按它保存，全站唯一
  pageName: t('organization.positions.title'),
  rowKey: 'id',
  fields: fields.value,
  resource,
}))
</script>

<template>
  <SchemaPage :schema="schema" />
</template>
```

文件放好后，在后端[登记页面](/basics/page)，菜单里就会出现它。这时已经能用的有：搜索与重置、分页、点列头排序（可以叠加几列）、列的显隐与拖动排序、列宽、密度、全屏，以及把一组搜索条件存成「条件预设」。这些个人设置存在服务端，换台电脑也在。

<FeBaseSchemaPageDiagram />

## 声明字段：搜索、排序与列宽

`dataType` 决定单元格怎么显示、搜索用什么控件。常用的其他属性：

| 属性 | 作用 |
| --- | --- |
| `searchable` / `advancedSearch` | 出现在搜索栏 / 收进「高级搜索」 |
| `searchRange` / `searchMultiple` | 日期按区间搜 / 选项可多选 |
| `sortable` | 点列头排序 |
| `options` / `dictCode` / `optionsLoader` | 选项写死 / 取数据字典 / 异步加载 |
| `width` / `minWidth` / `fixed` | 列宽与固定列 |
| `permission` | 没有这个权限码的人看不到这一列 |
| `render` | 自己画单元格，见下一节 |

区间与多选的字段要在 `QUERY` 里另外登记：

```ts
const QUERY: PageQueryMapping = {
  filters: { name: 'contains' }, // 单值：contains、eq、ge、le
  ranges: ['createdAt'], // 写了 searchRange 的字段
  multiples: ['status'], // 写了 searchMultiple 的字段
}
```

::: warning
搜索字段没在 `QUERY` 里登记会直接报错，不会悄悄丢掉条件。能搜、能排的字段还要后端的[查询](/basics/query)允许，两边对不上时接口返回错误。
:::

## 自定义一列怎么显示

给字段写 `render`，返回文字或用 `h` 画出来的内容。状态着色用现成的 `renderTag`，别的组件从 `@xihan-ui/vue` 或 `~/components` 引入：

```ts
{
  key: 'status',
  // …
  render: row => row.status === 'Active'
    ? renderTag(t('organization.positions.status.active'), 'success')
    : renderTag(t('organization.positions.status.disabled'), 'danger'),
},
{
  key: 'avatarFileId',
  title: t('identity.users.fields.avatar'),
  dataType: 'string',
  width: 80,
  render: row => h(XUserAvatar, { avatar: row.avatarFileId as string | null, name: String(row.displayName), size: 40 }),
}
```

`render` 只管页面上怎么显示，导出不受影响。写了它的列不会自动截断长文字，要截断加 `ellipsis: true`。用 `class` 加的样式写在 `<style scoped>` 里要套一层 `:deep()`，否则不生效。

## 打开页面就带上筛选条件

搜索框没有「缺省值」这个属性，分两种情况办：

- **每个人习惯不同**：在搜索栏选好条件，存成「条件预设」并设为默认，以后进来就是它，不用写代码。
- **这张列表本来就只该看到一部分**：在取数时加上，搜索栏里不出现，用户也去不掉：

```ts
function buildQuery(params: SchemaQueryParams) {
  const request = toPageRequest(params, QUERY)
  return { ...request, filters: [...request.filters, { field: 'status', operator: 'eq', value: 'Active' }] }
}

const resource: PageSchema['resource'] = {
  page: async params => toSchemaPageResult(await positionsApi.list(buildQuery(params)), params),
  export: exportCenter('positions.list', buildQuery), // 导出也用它，不然会比看到的多
}
```

这只是显示上的筛选，不能当权限用：不该看到的数据要在后端按[数据权限](/advanced/data-permission)收窄。

## 加新增、编辑、删除按钮

按钮写在 `actions` 里：`scope: 'page'` 放工具栏，`scope: 'row'` 收进每行末尾的「更多」菜单。点击统一从 `@action` 抛出，写了 `confirm` 的会先弹确认框。

```vue
<script lang="ts" setup>
// 另外引入：
// ~/components：deleteConfirmText，类型 SchemaActionPayload、SchemaPageInstance
// ~/composables：runWithToast；~/request：throwOnFailed；vue：ref
const schemaPageRef = ref<SchemaPageInstance | null>(null)

const resource: PageSchema['resource'] = {
  // …
  remove: async id => throwOnFailed(await positionsApi.delete({ ids: [String(id)] })),
}

const schema = computed<PageSchema>(() => ({
  // …
  actions: [
    { key: 'create', title: t('organization.positions.actions.create'), scope: 'page', tone: 'brand', icon: 'lucide:plus', permission: 'organization.positions.create' },
    { key: 'edit', title: t('common.actions.edit'), scope: 'row', icon: 'lucide:pencil', permission: 'organization.positions.update' },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(t, String(row.name)),
      permission: 'organization.positions.delete',
    },
  ],
}))

function onAction({ key, row }: SchemaActionPayload) {
  if (key === 'delete' && row)
    void runWithToast('delete', () => resource.remove?.(String(row.id)), () => void schemaPageRef.value?.reload())
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <!-- 弹窗、抽屉放在默认插槽里 -->
  </SchemaPage>
</template>
```

没有 `permission` 对应权限的人看不到按钮，后端仍会再校验一次。只在某些行上出现的按钮写 `visible: row => …`。新建和编辑的弹窗见[编辑表单](/basics/form)。

## 点一行打开详情

用 `row-props` 给每一行挂点击事件：

```vue
<script lang="ts" setup>
function rowProps(row: object) {
  return {
    style: 'cursor: pointer;',
    onClick: (event: MouseEvent) => {
      // 点的是勾选框或按钮，不算点这一行
      if ((event.target as HTMLElement).closest('button, a, [data-part="row-select-trigger"], [data-scope="checkbox"]'))
        return
      openDetail(row as PositionRow)
    },
  }
}
</script>

<template>
  <SchemaPage :schema="schema" :row-props="rowProps" @action="onAction" />
</template>
```

键盘点不到行，同时在行菜单里放一个「查看」按钮。详情内容少就在默认插槽里放弹窗，照 `src/modules/organization/views/positions` 写；内容多就跳到单独的[详情页](/basics/custom-page)。

## 批量删除、批量启停

不用写按钮，给出数据操作和权限码，勾选几行后就会出现在浮条上：

```ts
const resource: PageSchema['resource'] = {
  // …
  remove: async id => throwOnFailed(await positionsApi.delete({ ids: [String(id)] })),
  updateStatus: async (id, enabled) => { /* 启用或停用这一条 */ },
}

const schema = computed<PageSchema>(() => ({
  // …
  batchRemovable: true,
  removePermission: 'organization.positions.delete',
  statusPermission: 'organization.positions.update',
}))
```

别的批量操作用 `batchActionButtons` 声明，一份声明同时出行按钮和批量按钮；执行交给 `useBatchAction`，它负责确认、跳过不适用的行、列出哪几条失败和原因：

```ts
const batch = useBatchAction(() => schemaPageRef.value)

// 放进 actions：...batchActionButtons({ … })
const disableButtons = batchActionButtons({
  key: 'disable',
  title: t('identity.external_parties.action_disable'),
  tone: 'danger',
  permission: 'identity.external-parties.update',
  applicable: row => row.status === 'Active',
})

function onAction(payload: SchemaActionPayload) {
  if (payload.key === 'disable') {
    batch.run<ExternalPartyRow>({
      title: t('identity.external_parties.action_disable'),
      tone: 'danger',
      applicable: row => row.status === 'Active',
      labelOf: row => row.name,
      call: ids => externalParties.setStatus({ ids, status: 'Disabled' }),
    }, payload)
  }
}
```

模板的默认插槽里放一个 `<XBatchActionDialog :controller="batch" />`。一次最多提交 100 条。

## 导出与导入

**导出**：写 `exportPermission` 出现「导出」按钮，再给要导出的字段写 `exportable: true`。资源里加一行 `export`，菜单里就多出「导出中心」的 CSV 与 Excel，由后台导完整份数据；不加时只能在浏览器里导 CSV，最多 5000 条。

```ts
// import { exportCenter } from '~/contracts'
export: exportCenter('positions.list', QUERY),
```

**导入**：给字段写 `importable: true`（必填的再写 `required: true`），资源里写 `create`，工具栏就有「导入」和模板下载。浏览器读 CSV，逐行调用它：

```ts
create: record => positionsApi.create({
  code: String(record.code ?? '').trim(),
  name: String(record.name ?? '').trim(),
  order: Number(record.order ?? 0),
}),
```

数据多、要收 Excel 或要整批校验时改用服务端导入，把 `create` 换成 `importCenter: { businessType: 'users.import' }`。后端怎么写见[导入导出](/advanced/import-export)。

## 换成树表

资源写 `tree` 代替 `page`，一次返回整棵树，子行放在 `children` 里；再指定哪一列显示展开箭头：

```ts
type DepartmentNode = ResponseOf<'departments.tree'>['items'][number]

// 接口的节点换成表格的行：字段铺平，子节点放进 children
function toRows(nodes: DepartmentNode[]): Record<string, unknown>[] {
  return nodes.map(node => ({ ...node.department, children: toRows(node.children) }))
}

const schema = computed<PageSchema>(() => ({
  // …
  tree: { defaultExpandAll: false },
  fields: [
    { key: 'name', title: t('organization.departments.fields.name'), dataType: 'string', treeColumn: true },
    // …
  ],
  resource: {
    tree: async ({ filters }) => toRows((await departmentsApi.tree({ keyword: String(filters.keyword ?? '') })).items),
  },
}))
```

树表不分页，其余写法一样，完整例子看 `src/modules/organization/views/departments`。

## 显示合计

后端在列表响应里多给一个 `totals` 数组，每项是一组合计（例如每个币种一项），键与列表的一行相同。前端给要显示的列写 `inTotals: true`，表格底部就会出现合计行。它是整个查询结果的合计，不只是当前页。

## 插入自己的内容

`SchemaPage` 留了几个插槽，不够用时往里加，不用另起一页：

- 默认插槽：弹窗、抽屉。
- `#toolbar="{ reload }"`：工具栏右侧的按钮。
- `#expand="{ row }"`：写了它，每行前面出现展开箭头，点开显示这里的内容。

## 在手机上看

屏幕宽度不超过 767px 时，每一行自动排成一张卡片：操作按钮在卡片顶部，搜索条件收进「高级搜索」，批量按钮收成一个「批量操作」菜单。不用另写代码，想看表格的人可以在「表格设置」里切回去。

## 相关

- [代码生成](/tutorial/code-generation)：从数据表直接生成上面这些文件
