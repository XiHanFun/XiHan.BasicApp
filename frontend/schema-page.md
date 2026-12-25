来源：https://basicapp.docs.xihanfun.com/frontend/schema-page

# Schema 驱动页面

本页说明列表页引擎 SchemaPage 的页面定义、资源适配器、导入导出与个人设置，适用于编写列表页的前端开发者。

`SchemaPage`（`~/components`）用一份字段定义（`ListFieldSchema[]`）同时派生搜索区、表格列、导出列与导入模板；列设置、多列排序、密度、条件预设、树表、行速览、批量删除与批量启停都已内置。页面只写「有哪些字段、能做哪些操作、数据从哪来」，交互细节由引擎统一处理。

用户、角色、菜单、租户、套餐、部门、岗位、参数、字典、业务编号、文件、各类日志等列表页都用它。样板见 `src/modules/settings/views/configs`，新增一页的完整步骤见[开发流程](./development)。

## 什么时候用 SchemaPage

后台大部分页面是同一个形状：上面一块搜索区，中间一张表，表头有排序，每行有几个操作，勾选后可以批量处理。把这个形状收进一个引擎，和每页手写相比：

| 方面 | SchemaPage | 每页手写 |
| --- | --- | --- |
| 字段来源 | 一份 `fields`，搜索、列、导出、导入同源，改一处全部跟上 | 搜索表单、列定义、导出列各写一份，容易对不上 |
| 一致性 | 列设置、排序、预设、导出导入、批量操作在所有列表页表现一样 | 每页自己实现，行为和样式会慢慢分叉 |
| 后端对齐 | 筛选必须在资源适配器里登记运算符，没登记即报错 | 漏传条件时往往静默查出全部数据 |
| 灵活度 | 布局固定，个性化靠 `render`、插槽与默认插槽里的弹窗 | 完全自由 |
| 学习成本 | 要熟悉 `PageSchema` 与资源方法 | 只要会组件库 |

适合用它的：以「查询 + 表格 + 行操作」为主的管理页，包括主从页（两张 SchemaPage 并排，见字典页 `settings/views/dicts`）和树表（菜单、部门）。

适合手写的：页面主体不是一张表。例如链路追踪（`auditing/views/traces`）是调用树与时间轴，服务器监控（`maintenance/views/server`）是指标面板，站点设置（`settings/views/site`）是一张大表单，代码生成（`codegeneration/views/code-gen`）是分步向导，聊天（`chat/views/conversations`）是会话界面。这些页面仍用 `~/contracts` 调接口、用组件库的组件，只是不经过列表页引擎。

## 结构

<FeBaseSchemaPageDiagram />

一张列表页由三部分组成：

- **页面定义 `PageSchema`**：字段、操作、权限码和资源，通常写成一个 `computed`，文案随界面语言切换。
- **SchemaPage 组件**：读页面定义，派生出搜索区、表格、工具栏、批量浮条、导出导入对话框，并保存本人的列设置与条件预设。
- **资源适配器 `SchemaResource`**：把引擎的查询参数换成 `~/contracts` 的操作调用。它是页面和后端契约之间唯一的接缝，筛选、排序、删除、启停、导入导出都从这里走。

## 快速开始

```vue
<script setup lang="ts">
import type { ConfigRow } from './use-configs'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import { XhFormRoot } from '@xihan-ui/vue'
import { computed, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { renderTag, SchemaPage, XEditModal } from '~/components'
import { runWithToast } from '~/composables'
import { configsResource, useConfigEditor } from './use-configs'

const { t } = useI18n()
const editor = useConfigEditor(isPlatformCaller)
const resource = configsResource()
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
const asRow = (row: object) => row as ConfigRow

const fields = computed<ListFieldSchema[]>(() => [
  { key: 'name', title: t('settings.configs.fields.name'), dataType: 'string', sortable: true, importable: true, required: true, exportable: true, minWidth: 160, order: 1 },
  { key: 'status', title: t('settings.configs.fields.status'), dataType: 'enum', searchable: true, options: statusOptions.value,
    render: row => renderTag(statusLabel(asRow(row).status), asRow(row).status === 'Active' ? 'success' : 'danger'), width: 90, order: 10 },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'settings.configs',
  pageName: t('settings.configs.title'),
  exportPermission: 'settings.configs.read',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    { key: 'create', title: t('settings.configs.actions.create'), scope: 'page', tone: 'brand', icon: 'lucide:plus', permission: 'settings.configs.create' },
    { key: 'edit', title: t('common.actions.edit'), scope: 'row', icon: 'lucide:pencil', visible: row => editor.isOwn(asRow(row)), permission: 'settings.configs.update' },
  ],
}))

function onAction(payload: SchemaActionPayload) {
  const row = payload.row ? asRow(payload.row) : undefined
  switch (payload.key) {
    case 'create':
      editor.startCreate()
      break
    case 'edit':
      if (row)
        editor.startEdit(row)
      break
  }
}

async function onSubmit() {
  // submit 返回 false 表示没有提交，不提示也不刷新；后端拒绝时提示原因，弹窗留着
  await runWithToast('save', () => editor.submit(), () => void schemaPageRef.value?.reload())
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <!-- 默认插槽放本页自己的弹窗与抽屉 -->
    <XEditModal v-model:show="editor.open.value" :title="modalTitle" :loading="editor.submitting.value" :form-id="editFormId">
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" @submit="onSubmit">
        <!-- 每个字段一组 XhFieldRoot，见开发流程的「编辑弹窗」 -->
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>
```

示例摘自样板页 `src/modules/settings/views/configs`，省略了 `statusOptions`、`statusLabel`、`modalTitle`、`isPlatformCaller` 的定义；表单字段的写法见[编辑弹窗](./development#编辑弹窗)。

`PageSchema` 和 `ListFieldSchema` 带行类型参数，但 SchemaPage 的 prop 收的是宽松的行类型，页面一般直接写不带参数的 `PageSchema`，在回调里用 `asRow(row)` 转成本页的行类型。

## 页面定义

| 项 | 说明 |
| --- | --- |
| `pageCode` | 页面唯一码，列设置、搜索设置、条件预设与导入历史都按它存；与后端页面登记的页面码一致 |
| `pageName` | 页面名称（可写文案键），用作本页业务引导一章的标题；本地 CSV 的文件名取 `pageCode` |
| `rowKey` | 行主键字段，缺省 `basicId`；契约的行主键是 `id` 时要写 `'id'` |
| `fields` | 字段定义，见下文 |
| `resource` | 资源适配器，见[资源适配器](#资源适配器) |
| `actions` | 页面级、行级与批量操作 |
| `pageSize` | 缺省每页条数，缺省 20 |
| `tree` | `{ childrenKey?, defaultExpandAll? }`，存在即树表，见[树表](#树表) |
| `exportPermission` / `importPermission` | 导出、导入按钮的权限码，见[导出与导入](#导出与导入) |
| `batchRemovable` / `removePermission` | 开启内置批量删除及其权限码，依赖 `resource.remove` |
| `statusPermission` | 批量启用、停用的权限码，依赖 `resource.updateStatus` |
| `importFields` / `importReady` / `resourceCode` | 导入专用，见[导出与导入](#导出与导入) |
| `guide` | 本页的业务引导步骤，排在列表页通用引导之后 |

### 字段

```ts
{ key: 'name', title: t('…'), dataType: 'string', sortable: true, exportable: true, importable: true, required: true, minWidth: 160, order: 1 }
```

| 分组 | 项 |
| --- | --- |
| 基础 | `key`、`title`、`dataType`（`string` / `text` / `number` / `boolean` / `enum` / `date` / `datetime` / `money` / `percent` / `tag` / `json` / `image` / `file` / `avatar` / `email` / `phone` / `url`）、`order` |
| 列 | `visible`、`width` / `minWidth`、`fixed`、`ellipsis`、`render`、`formatter`（`maskPhone` / `maskEmail` / `maskIdCard`）、`treeColumn`、`inTotals`（合计里也显示这一列，见[合计](#合计)） |
| 搜索 | `searchable`（常用搜索）、`advancedSearch`（高级搜索）、`searchRange`（日期区间）、`searchMultiple`（多选）、`searchFilterable`（可输入筛选的单选下拉）、`searchPlaceholder` |
| 选项 | `options`、`optionsLoader`（异步加载，同一加载器在本页只调一次）、`dictCode`（系统字典） |
| 排序 | `sortable`（服务端排序，可多列） |
| 导入导出 | `exportable`、`importable`、`required`（导入必填）、`importHint`（导入模板说明行里的取值提示） |
| 权限 | `permission`：没有该权限时字段隐藏 |

写字段时注意：

- 只放进搜索、不当列的字段写 `visible: false`。
- 可搜索、可排序的只放后端 `Queries/` 白名单里的字段，否则请求会被后端以 VALIDATION 拒绝。
- `optionsLoader` 或 `dictCode` 取到的选项优先，取不到再用静态 `options`；单元格按值显示名称，搜索区渲染成下拉，导入时按选项文本反查值。
- `tag` / `enum` 字段按选项出中性标签；要按状态着色的列用 `render` + `renderTag(label, tone)`。
- `render` 用 `h()` 生成的节点不带页面 scope，样式写 `:deep()`。
- `formatter` 的打码只是显示格式，不是安全措施。受保护的字段由后端按字段安全规则处理，见[权限与脱敏](./permission#字段安全与脱敏)。

### 操作

```ts
{ key: 'edit', title: t('common.actions.edit'), scope: 'row', icon: 'lucide:pencil',
  visible: row => editor.isOwn(asRow(row)), permission: 'settings.configs.update' }
```

- `scope: 'page' | 'row' | 'batch'`：分别出现在工具栏、行操作菜单、勾选后的批量浮条。批量浮条在页脚，电脑上一排按钮，按钮多时折行；手机上批量启停、页面声明的批量操作与批量删除收进一颗「批量操作」菜单，删除在最后。
- `tone`（组件库语气，如 `brand`、`danger`、`warning`）、`confirm` 与 `confirmText`（行级可传函数，写明操作对象）、`disabled`。
- `permission` 直接填操作的权限码，没有权限的按钮不显示。
- `visible` 处理业务上的可见性，例如租户看到平台参数只能「覆盖此参数」，不能编辑。
- `applicable(row)` 用在批量操作上：声明后按钮写明勾选里适用的条数（如「停用（3）」），一条都不适用或超过 100 条时置灰。事件里的 `rows` 仍是全部勾选的行。

点击后组件发出 `action` 事件，载荷是 `{ key, scope, row?, rows? }`：行操作带 `row`，批量操作带 `rows`。引擎不替页面执行操作，打开弹窗、调接口、刷新都由页面在事件里处理。

### 批量操作 {#批量操作}

后端返回 `BatchResult` 的批量操作用 `useBatchAction` 与 `XBatchActionDialog`（`~/components`），确认、执行与结果的界面不用每页各写：

```vue
<script setup lang="ts">
const pageRef = ref<SchemaPageInstance>()
const batch = useBatchAction(() => pageRef.value)

function onAction({ key, row, rows }: SchemaActionPayload) {
  if (key === 'disable') {
    batch.run<OrderRow>({
      title: t('orders.actions.disable'),
      tone: 'danger',
      applicable: item => item.isEnabled,
      labelOf: item => item.name,
      call: ids => ordersApi.disable({ ids }),
    }, { row, rows })
  }
}
</script>

<template>
  <SchemaPage ref="pageRef" :schema="schema" @action="onAction" />
  <XBatchActionDialog :controller="batch" />
</template>
```

- 按钮用 `batchActionButtons({ key, title, permission, applicable })` 一次给出行按钮与批量按钮，适用的行只写一处；`batchOnly` 只出批量按钮。
- 确认框写明条数与跳过的条数，只提交适用的行，一次至多 100 条（`BATCH_LIMIT`，与后端 `Batches.MaxSize` 一致）。
- 要填原因时给 `reason`；另有内容要填（如选负责人）时在 `fields` 插槽里画字段，`check` 返回 `false` 即不提交。
- 全部成功即提示、清空勾选并刷新；有失败时列出哪条为什么，关闭后只留失败的行勾选。行按钮只传一条，失败直接提示原因。
- 已经在别的弹窗里选好对象并提交的，用 `report(spec, rows, outcome)` 只展示结果。

### 属性插槽与实例方法

| 类型 | 名称 | 用途 |
| --- | --- | --- |
| 属性 | `schema` | 页面定义 |
| 属性 | `rowProps(row, index)` | 给每行附加属性（class、style、事件），主从页用它做整行点选与当前行高亮 |
| 事件 | `action` | 页面级、行级与批量操作 |
| 插槽 | 默认（参数 `reload`） | 本页的弹窗、抽屉 |
| 插槽 | `toolbar`（参数 `reload`） | 工具栏里刷新按钮之前的自定义项 |
| 插槽 | `toolbar-leading` | 工具栏最前面的标签，如主从页里当前选中的主对象名 |
| 插槽 | `import-options` | 导入对话框里页面自己要补的输入 |

经模板 ref 可以调用：

| 方法或状态 | 说明 |
| --- | --- |
| `reload()` | 按当前条件重新取数 |
| `formatRow(row)` | 按字段定义把一行格式化成文本，与导出用的同一套规则 |
| `remove(id)` | 调 `resource.remove` 删除一条，提示成功后刷新（不弹确认，确认由页面自己做） |
| `clearSelection()` | 清空勾选 |
| `select(keys)` | 把勾选换成这些行（按 `rowKey`），批量操作有失败时用它只留失败的行 |
| `filters` | 当前筛选值 |
| `rows` | 当前页的数据，主从页据此同步「当前行」 |
| `presets`、`activePresetCode` | 已存的条件预设与正在用的那条 |
| `savePreset(name)`、`applyPreset(code)`、`removePreset(code)`、`setDefaultPreset(code)` | 条件预设的保存、套用、删除与设为默认（`setDefaultPreset(null)` 取消默认） |

`SchemaPageInstance` 类型声明了 `reload`、`formatRow`、`clearSelection` 与 `select`。要用其余成员时，在页面里按需扩展这个类型。

## 资源适配器

```ts
import type { SchemaQueryParams, SchemaResource } from '~/components'
import { configs as configsApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

export function configsResource(): SchemaResource<ConfigRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await configsApi.list(toPageRequest(params, {
        filters: { group: 'eq', dataType: 'eq', owner: 'eq', status: 'eq', isEncrypted: 'eq' },
      })),
      params,
    ),
    remove: async id => throwOnFailed(await configsApi.delete({ ids: [String(id)] })),
    updateStatus: async (id, enabled) => { /* 先取后改：update 是整体覆盖 */ },
    create: record => configsApi.create({ /* 导入：importable 字段组装的记录 → 新建请求 */ }),
  }
}
```

| 资源方法 | 用途 |
| --- | --- |
| `page` | 分页查询（列表模式），结果可以带 `totals`，见[合计](#合计) |
| `tree` | 树表一次取整棵（不分页） |
| `remove` | 删除单条；行删除与批量删除都调它 |
| `updateStatus(id, enabled)` | 启停单条；批量启停调它 |
| `create(record)` | 导入时逐行新建 |
| `importCenter` | 服务端导入：批量导入操作 ID、交给它的其余字段与字段的取值形状（与 `create` 二选一） |
| `export` | 接入导出中心：用 `~/contracts` 的 `exportCenter(列表操作 ID, 筛选登记或请求构造, { wholeList?, searchOnly?, columnPaths? })` 生成 |

`toPageRequest(params, mapping)` 把引擎的查询参数换成后端的 `PageRequest`：

| 映射项 | 作用 |
| --- | --- |
| `keyword` | 落到 `PageRequest.keyword` 的搜索字段（缺省 `keyword`） |
| `filters` | 其余搜索字段的运算符：`{ 字段: 'eq' \| 'contains' \| 'ge' \| 'le' }` |
| `ranges` | `searchRange` 的字段：区间拆成后端的 `ge` 与 `le` 两条 |
| `multiples` | `searchMultiple` 的字段：选中值合成 `in`（逗号分隔） |
| `bounds` | 上下限的两个输入框落到同一个后端字段：`{ 搜索键: { field, operator: 'ge' \| 'le' } }`（如日志的最小、最大耗时） |

只接登记过的字段：出现没登记的搜索字段、区间或多选条件即抛错，不静默丢掉条件。区间与多选要后端同样接受。`toSchemaPageResult(result, params)` 把 `{ items, total, page }` 转成 SchemaPage 读的分页结果，响应里有 `totals` 时一并带上。

套餐、菜单这类后端不分页的列表，资源在前端切片或本地筛选整棵树；出现后端不支持的条件同样报错。

批量删除与批量启停对勾选的每一行各调一次 `remove` / `updateStatus`，全部结束后汇总提示成功与失败条数并刷新。后端提供了批量操作（如 `configs.delete` 收 `ids` 数组）也按单条调，换来的是每行失败可以单独统计。

## 合计

报表一类的列表要看整个查询结果的合计，不只是这一页的。合计由后端算好、随分页结果一起返回，页面标出要显示的列。

### 后端返回合计

`PageResult<T>` 不带合计，要合计的列表操作自己定义响应：在 `items`、`total`、`page` 之外加一项 `totals`，一组合计一项，字段名与行相同。以按币种合计金额的订单列表为例：

```csharp
/// <summary>
/// 一个币种的合计
/// </summary>
/// <param name="CurrencyCode">币种</param>
/// <param name="Amount">金额</param>
public sealed record OrderTotal(string CurrencyCode, decimal Amount);

/// <summary>
/// 一页订单，连同整个查询结果的合计
/// </summary>
/// <param name="Items">本页的行</param>
/// <param name="Total">满足条件的总行数</param>
/// <param name="Page">本页的页码与页大小</param>
/// <param name="Totals">合计，一个币种一项</param>
public sealed record OrderPage(IReadOnlyList<OrderResponse> Items, long Total, PageInfo Page, IReadOnlyList<OrderTotal> Totals);
```

`Queries/` 里先叠加关键字与筛选，再算合计，最后排序取页：

```csharp
// 关键字与筛选已经接在 query 上，排序还没接
var sums = await query.Clone()
    .GroupBy(o => o.CurrencyCode)
    .OrderBy(o => o.CurrencyCode)
    .Select(o => new { o.CurrencyCode, Amount = SqlFunc.AggregateSum(o.Amount) })
    .ToListAsync(context.CancellationToken).ConfigureAwait(false);

query = query.OrderBy(o => o.CreatedAt, OrderByType.Desc);
var total = new RefAsync<int>();
var rows = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
return new OrderPage([.. rows.Select(OrderResponse.From)], total.Value, request.Page, [.. sums.Select(s => new OrderTotal(s.CurrencyCode, s.Amount))]);
```

- 合计与列表用同一个 `query`，条件才一致；不要拿本页的 `rows` 相加，那只是这一页的。
- 分组前先 `Clone()`：分组会留在原来的查询上，不复制时不报错，但总行数与本页的行都是分组之后的。
- 不能相加的分开成组，如不同币种的金额；没有行时合计是空列表，页面不显示合计。
- `OrderPage` 登记进本包的 `<包>JsonContext`，导出契约后 `totals` 随响应类型生成到前端。

### 页面显示合计

- 资源的 `page` 照常用 `toSchemaPageResult`，它会带上响应里的 `totals`；自己拼分页结果的资源写上 `totals` 即可。
- 给要出现在合计里的字段写 `inTotals: true`：数字列，连同区分各组的列（如币种）。单元格照用这一列的 `render`。

```ts
{ key: 'currencyCode', title: t('…'), dataType: 'enum', inTotals: true },
{ key: 'amount', title: t('…'), dataType: 'number', inTotals: true, render: row => amountText(asRow(row).amount) },
```

合计缺省固定在底部：合计行接在表格底边，与数据列对齐、一起横向滚动，「合计」二字写在第一个没有合计的列；分页栏左侧虚线的「合计」按钮收放这几行。表格设置里可以改成「浮出」并保存：表格底部不再占行，点按钮才弹出，一项一行、一组一列，隐藏了的列也在。

查询失败时合计随行一起清空。树表没有合计。

## 树表

`tree` 存在即进入树表模式：

- 取数走 `resource.tree`，一次返回嵌套数组，不分页，不显示分页器；
- 子行按 `childrenKey`（缺省 `children`）展开，`defaultExpandAll` 缺省为 `true`；
- 字段里用 `treeColumn: true` 标出承载展开箭头的那一列；
- 本地 CSV 导出整棵树。

菜单、部门页是树表。代码生成器也带树表模板（`TreePage.sbn` / `TreeSchema.sbn`），生成的页面与手写的同构。

## 手机上排成卡片

屏幕宽度不到 768px（手机）时，列表一行排成一张卡片：卡头是勾选框、序号与行操作的「更多」，正文一行一个字段，列名在左、值靠右，按表格设置里的显隐与顺序排；列再多也只上下滑动，不用左右拖。页面不用另写什么，字段的 `render` 照用。

- 本页全选在卡片列表顶上，滚动时贴在顶部；勾上的卡片换成品牌淡底，批量操作在页脚的「批量操作」菜单里。
- 树表的卡片按层级缩进，展开开关在卡头；有 `renderExpand` 的卡头多一颗开关，详情接在正文下面。
- 卡片没有列头，排序用表格设置里每列的升 / 降箭头；合计一律点分页栏的「合计」浮出。
- 页面传了 `rowProps` 的（主从页点行看明细），属性落在卡片上，点卡片与点行一样；当前行的样式要对卡片也生效，在同一个类上再写 `--xh-card-bg`。
- 表格设置的第一项「手机显示」可以改回表格，只在手机上出现，保存后随表格设置同步。

## 导出与导入

页面声明了 `exportPermission`（填读权限）且当前用户有这个权限，工具栏才出导出按钮。导出的列是标了 `exportable` 的字段，没有标的就导出当前可见列；单元格按字段类型与 `options` 写文本，不走列的 `render`，要导出的值必须在行的同名键上（规则项数这类算出来的列，由资源在分页时算进行里）。

- 只声明了 `exportPermission`：按当前筛选逐页取回，在浏览器里生成 CSV（至多 5000 行；树表导出当前整棵树）。
- 资源还实现了 `export`：导出菜单分 CSV 与 Excel（XLSX）两组，每组有查询结果、当前页、全部三档，向导出中心提交任务（`export-tasks.submit`，`businessType` 是列表操作 ID，如 `users.list`）。后台以当前用户的身份逐页调用同一个列表操作，生成所选格式的文件，进度经 `TaskProgress` 推送到灵动岛，结果在 `/files/export-center` 下载。除部门树之外，声明了导出的列表页都接了导出中心。

`exportCenter()` 的查询快照与列表共用同一份筛选登记（传给 `toPageRequest` 的映射，或页面自己的请求构造，如作业页补运行状态、字典项补 `dictId`）。服务端按字段键从响应的一行里取值，所以：

- `wholeList: true`：列表操作一次返回整份、不分页也不收筛选（权限目录、菜单、套餐），只给「全部」一档；菜单整棵树按先序展开成行。
- `searchOnly: true`：列表总带着页面自己的条件（如当前模式、日期区间），去掉筛选就不是这张列表了，不给「全部」一档。
- `columnPaths`：在浏览器里算出来的字段，响应里没有这个键。给响应里的取值路径（点号接下一层、数组用下标，`|` 分隔几条备选），如作业的 `kind: 'triggers.0.kind'`、委托对象的 `target: 'roleName|permission'`；给 `null` 即导出中心不导这一列（作业的运行状态、约束规则的项数）。本地 CSV 不受影响，照常取行里的值。
- 时间列：`dataType` 是 `date` 或 `datetime` 的列按显示时区（偏好设置的应用时区）写，与页面、本地 CSV 同样的格式。值是时刻的列即使写了 `render`，也要声明成时间类型，否则导出的是 UTC 原文。

`files/tests/views/export-center/page-columns.spec.ts` 挂载每个声明了导出的页面，核对导出的列都能在列表操作的响应里取到值、时刻的列声明成时间类型、业务类型都登记在导出中心页的 `KNOWN_BUSINESS_TYPES` 里（导出中心按它把业务类型显示成页面或页签的标题）。

有导入字段且资源实现了 `create` 或 `importCenter` 时出导入按钮，声明了 `importPermission` 的还要有该权限（导入用新建权限）。导入字段缺省是标了 `importable` 的字段；模板与列表列对不上时（列表一列合并显示了几个字段，或导入要的字段列表里没有）在页面上写 `importFields` 显式给出，选项直接写 `options`。导入时可下载按导入字段生成的 CSV 模板：

- `create`：只收 CSV，前端解析、校验必填与取值，并发 4 逐行新建；失败行可下载错误明细，导入完由前端记一条导入历史（`import-histories.create`，记下 `pageCode` 与页面声明的 `resourceCode`）。
- `importCenter`：收 CSV 与 Excel（XLSX），文件上传后交给服务端导入（`import-tasks.submit`，见[导入任务](../backend/file#导入任务)），对话框按秒查进度，结束后列出前 200 条行错误，失败行连同原因在结果文件里下载；导入历史由后端记。导入字段按 `dataType` 换成列的取值形状（数字、布尔、日期、日期时间、JSON，其余是文本），一格多个编码的在 `valueTypes` 里写 `List`；`parameters` 是与行一起交过去的其余字段，日期按当前的显示时区换算。

两种导入怎么选：

| 方面 | `create`（前端逐行） | `importCenter`（服务端） |
| --- | --- | --- |
| 文件格式 | CSV | CSV、Excel |
| 数据量 | 适合量不大的文件，导入期间页面要开着 | 适合大文件，任务在服务端执行 |
| 事务与校验 | 每行一次新建请求，复用新建操作的全部校验 | 后端导入器统一校验与写入 |
| 接入成本 | 只要有新建操作 | 后端要提供批量导入操作 |

导入前要页面自己补的输入（如用户导入共用的初始密码）放进 `#import-options` 插槽，`importReady` 返回是否已填好，没填好时「开始导入」不可点。对话框里显示本人在这一页最近几次导入。

## 个人设置

列设置（含合计的位置）、搜索设置与条件预设按 `pageCode` 存在本地，并写入用户设置（`user-settings`，场景 `Page`）：开着同步时以后端那份为准，换设备打开页面即取到；其他设备上改了，已打开的页面经实时推送（`UserSettingChanged`）即时应用。存过设置之后页面又新加的列与筛选项，排在缺省顺序里它前面那一项的后面，不堆到最后。偏好设置「通用」里「搜索设置」「表格设置」「条件预设」各有一个同步开关，缺省都开，关掉的那一类只存在本机。

多选列与序号列（有行展开的连同展开列）始终固定在最左侧，行操作列始终固定在最右侧，不在列设置里调；业务列设为左固定时排在它们后面。

排序有三处来源：列设置里每列的升 / 降箭头是这页的默认排序（多列时按列的先后定优先级），点列头排序只在本次浏览有效，条件预设存的是保存那一刻正在用的排序。首次加载时设了默认预设的按预设，否则按默认排序；开着同步时等后端那份回来再定，换了设备也按账号上的默认排序。搜索区「重置」清空筛选后回到默认排序。

条件预设的入口是搜索区的书签按钮：

- 点开后在「预设条件」下列出已存的预设：点名称即套用（筛选、排序与每页条数），悬停能看到它存的筛选与排序；点眼睛预览，下面那块换成它存的条件（名称行收起、保存置灰），再点一次或关掉浮层即还原；星标设为默认（再点一次取消），也可以删除。浮层底部有一段同款说明。
- 「当前条件」第一行填预设名称，下面每个条件一个标签、一行一个，列出现在的筛选（字段名与选项名、日期区间、多选的值）、排序与每页条数，保存的就是这些；右上角保存（在名称框里回车也行），与已有预设同名时覆盖它。
- 设了默认预设的页面在首次加载时就按它查询，不会先按空条件查一遍。开着同步时会等后端那份回来，它和列设置是同一条记录，不多等一趟。
- 页面也可以经模板 ref 调用 `savePreset`、`applyPreset`、`removePreset` 与 `setDefaultPreset`，见[属性插槽与实例方法](#属性插槽与实例方法)。

`pageCode` 是这些设置的键。改了一页的 `pageCode`，用户在这页存的列设置和预设就对不上了，所以它应当和后端页面码一样稳定。

## 已知限制

- 树表的批量操作只认勾选的顶层行。
- 本地 CSV 导出至多 5000 行，要导更多请接导出中心。
- 页面布局固定为搜索区、工具栏、表格、分页四块，不能在表格上方插入整块自定义区域；需要的话放进默认插槽里的抽屉或另写页面。

## 进阶与大型项目建议

- **资源适配器单独成文件**。放在页面目录的 `use-<资源>.ts`，页面只引用它。筛选登记写一次，同时传给 `toPageRequest` 和 `exportCenter`，列表和导出的条件就不会分叉。
- **字段定义用 `computed`**。标题和选项随界面语言变化，写成常量会在切换语言后停在旧文案。
- **`pageCode` 与后端页面码一致并保持稳定**。它同时是个人设置、导入历史的键，改名会让用户的设置失效。
- **一页一个列表操作**。主从页、带页签的页面里每张表各有自己的 `pageCode` 和资源，不要让两张表共用一个资源实例。
- **批量写入较重时改走服务端**。批量删除、批量启停是逐条请求；数据量大或需要整体事务时，后端提供批量操作，页面用 `batch` 级的自定义操作调用它，确认与结果走[批量操作](#批量操作)。
- **加了导出就跑导出列测试**。`page-columns.spec.ts` 会挂载声明了导出的页面并核对每一列，算出来的列记得给 `columnPaths`。
- **能用代码生成就先生成**。代码生成器的前端模板（`Page.sbn`、`Schema.sbn` 与树表的两份）产出的就是 SchemaPage 页面和资源适配器，生成后再按业务补字段与操作。

## 扩展与二次开发

| 想做的事 | 做法 |
| --- | --- |
| 某列显示成徽标、链接、头像组 | 字段写 `render`，样式写 `:deep()` |
| 工具栏加自定义按钮 | 加 `scope: 'page'` 的操作；要放下拉或开关时用 `toolbar` 插槽 |
| 主从页联动 | 两张 SchemaPage，主表用 `rowProps` 做整行点选，监听主表 ref 的 `rows` 同步当前行，切换后调从表的 `reload()` |
| 详情、编辑弹窗 | 放进默认插槽，保存后调 `reload()` |
| 新的字段显示类型或打码格式 | 改 `packages/components/schema` 的渲染器与类型，所有列表页一起受益；不要在单页里复制一份 |
| 本页的操作引导 | 在 `guide` 里写步骤，目标用 `schemaGuideTarget` 取列头、首行单元格、页面操作与行操作 |
| 搜索字段要特殊映射 | 在资源里自己构造请求，或用 `bounds` 把两个输入框落到同一后端字段 |

通用能力（新的字段类型、新的批量行为）加在 `packages/components/schema`，改完先跑 `pnpm test components`，通过后跑 `pnpm check`，并按仓库约定跑端到端冒烟，因为列表页引擎在主干流程上。组件本身的问题（表格、菜单、对话框）属于组件库，见 [XiHan.UI 文档](https://ui.docs.xihanfun.com/components/)。

## 常见问题

**搜索时报「搜索字段 xxx 没有登记后端筛选运算符」？**
字段标了 `searchable`，但资源的 `toPageRequest` 映射里没有它。在 `filters`（区间、多选分别在 `ranges`、`multiples`）里登记，并确认后端 `Queries/` 允许按它筛选。

**能排序的列一点就报 VALIDATION？**
后端排序白名单里没有这个字段。要么去掉 `sortable`，要么在后端查询里放开它。

**导出按钮不出现？**
页面没写 `exportPermission`，或当前用户没有这个权限码；另外导出列为空（没有 `exportable` 字段且没有可见列）时也不出。

**导出中心导出的某一列是空的？**
这一列是在浏览器里算出来的，响应里没有同名键。给它写 `columnPaths`，或给 `null` 不导这一列。

**换了设备，列设置没跟过来？**
检查偏好设置「通用」里「表格设置」的同步开关；关着时只存在本机。

**行操作写了 `permission` 仍然显示？**
确认填的是后端权限码且当前账号确实没有它。权限码拼写错误会被 `pnpm permissions:check` 拦下。

## 延伸阅读

- [开发流程](./development) · [契约与请求](./request) · [常用组件](./components) · [权限与脱敏](./permission)
- [文件与导入导出](../backend/file) · [管理后台](/concepts/admin-console)
