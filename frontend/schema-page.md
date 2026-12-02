来源：https://basicapp.docs.xihanfun.com/frontend/schema-page

# Schema 驱动页面

本页说明列表页引擎 SchemaPage 的页面定义、资源适配器与导入导出，适用于编写列表页的前端开发者。

`SchemaPage`（`~/components`）用一份字段定义（`ListFieldSchema[]`）同时派生搜索、列、导出与导入；列设置、多列排序、密度、条件预设、树表、行速览、批量删除与批量启停都已内置。资源适配器把它的查询参数转成后端的 `PageRequest`。

用户、角色、菜单、租户、套餐、部门、岗位、参数、字典、业务编号、文件、各日志页等列表页都用它。样板见 `src/modules/settings/views/configs`。

## 页面定义

```ts
const schema = computed<PageSchema>(() => ({
  pageCode: 'settings.configs', // 列设置、搜索设置、条件预设、导入历史按它存
  pageName: t('settings.configs.title'),
  rowKey: 'id', // 缺省 basicId，契约的行主键是 id
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'], // 资源适配器
  exportPermission: 'settings.configs.read',
  importPermission: 'settings.configs.create',
  batchRemovable: true,
  removePermission: 'settings.configs.delete',
  statusPermission: 'settings.configs.update',
  actions: [/* 页面级、行级与批量操作 */],
}))
```

`PageSchema` 不带泛型，回调里用 `asRow(row)` 转成本页的行类型。其他项：`pageSize`（缺省 20）、`tree`（`{ childrenKey?, defaultExpandAll? }`，存在即树表）。页面经模板 ref（`SchemaPageInstance`）调用 `reload()` 重新取数，`@action` 接收操作事件。

### 字段

```ts
{ key: 'name', title: t('…'), dataType: 'string', sortable: true, exportable: true, importable: true, required: true, minWidth: 160, order: 1 }
```

| 分组 | 项 |
| --- | --- |
| 基础 | `key`、`title`、`dataType`（`string` / `text` / `number` / `boolean` / `enum` / `date` / `datetime` / `money` / `percent` / `tag` / `json` / `image` / `file` / `avatar` / `email` / `phone` / `url`）、`order` |
| 列 | `visible`、`width` / `minWidth`、`fixed`、`ellipsis`、`render`、`formatter`（`maskPhone` / `maskEmail` / `maskIdCard`）、`treeColumn` |
| 搜索 | `searchable`（常用搜索）、`advancedSearch`（高级搜索）、`searchRange`（日期区间）、`searchMultiple`（多选）、`searchFilterable`（可输入筛选的单选下拉）、`searchPlaceholder` |
| 选项 | `options`、`optionsLoader`（异步加载，同一加载器只请求一次）、`dictCode`（系统字典） |
| 排序 | `sortable`（服务端排序，可多列） |
| 导入导出 | `exportable`、`importable`、`required`（导入必填）、`importHint`（导入模板说明行里的取值提示） |
| 权限 | `permission`：没有该权限时字段隐藏 |

- 只放进搜索、不当列的字段写 `visible: false`；
- 可搜索、可排序的只放后端 `Queries/` 白名单里的字段，否则请求会被后端以 VALIDATION 拒绝；
- `tag` / `enum` 字段按选项出中性标签；要按状态着色的列用 `render` + `renderTag(label, tone)`；
- `render` 用 `h()` 生成的节点不带页面 scope，样式写 `:deep()`。

### 操作

```ts
{ key: 'edit', title: t('common.actions.edit'), scope: 'row', icon: 'lucide:pencil',
  visible: row => editor.isOwn(asRow(row)), permission: 'settings.configs.update' }
```

- `scope: 'page' | 'row' | 'batch'`：工具栏、行操作菜单、勾选后的批量浮条；
- `tone`（组件库语气，如 `brand`、`danger`、`warning`）、`confirm` 与 `confirmText`（行级可传函数，写明操作对象）、`disabled`；
- `permission` 直接填操作的权限码，没有权限的按钮不显示；
- `visible` 处理业务上的可见性（例如租户看到平台参数只能「覆盖此参数」，不能编辑）。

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
| `page` | 分页查询（列表模式） |
| `tree` | 树表一次取整棵（不分页） |
| `remove` | 删除单条；行删除与批量删除都调它 |
| `updateStatus(id, enabled)` | 启停单条；批量启停调它 |
| `create(record)` | 导入时逐行新建 |
| `importCenter` | 服务端导入：批量导入操作 ID、交给它的其余字段与字段的取值形状（与 `create` 二选一） |
| `export` | 接入导出中心：用 `~/contracts` 的 `exportCenter(列表操作 ID, 筛选登记或请求构造, { wholeList?, columnPaths? })` 生成 |

`toPageRequest(params, mapping)`：

| 映射项 | 作用 |
| --- | --- |
| `keyword` | 落到 `PageRequest.keyword` 的搜索字段（缺省 `keyword`） |
| `filters` | 其余搜索字段的运算符：`{ 字段: 'eq' \| 'contains' \| 'ge' \| 'le' }` |
| `ranges` | `searchRange` 的字段：区间拆成后端的 `ge` 与 `le` 两条 |
| `multiples` | `searchMultiple` 的字段：选中值合成 `in`（逗号分隔） |
| `bounds` | 上下限的两个输入框落到同一个后端字段：`{ 搜索键: { field, operator: 'ge' \| 'le' } }`（如日志的最小、最大耗时） |

只接登记过的字段：出现没登记的搜索字段、区间或多选条件即抛错，不静默丢掉条件。区间与多选要后端同样接受。`toSchemaPageResult(result, params)` 把 `{ items, total, page }` 转成 SchemaPage 读的分页结果。

套餐、菜单这类后端不分页的列表，资源在前端切片或本地筛选整棵树；出现后端不支持的条件同样报错。

## 导出与导入

页面声明了 `exportPermission`（填读权限）且当前用户有这个权限，工具栏才出导出按钮。导出的列是标了 `exportable` 的字段，没有标的就导出当前可见列；单元格按字段类型与 `options` 写文本，不走列的 `render`，要导出的值必须在行的同名键上（规则项数这类算出来的列，由资源在分页时算进行里）。

- 只声明了 `exportPermission`：按当前筛选逐页取回，在浏览器里生成 CSV（至多 5000 行；树表导出当前整棵树）。
- 资源还实现了 `export`：导出菜单分 CSV 与 Excel（XLSX）两组，每组有查询结果、当前页、全部三档，向导出中心提交任务（`export-tasks.submit`，`businessType` 是列表操作 ID，如 `users.list`）。后台以当前用户的身份逐页调用同一个列表操作，生成所选格式的文件，进度经 `TaskProgress` 推送到灵动岛，结果在 `/files/export-center` 下载。除部门树之外，声明了导出的列表页都接了导出中心。

`exportCenter()` 的查询快照与列表共用同一份筛选登记（传给 `toPageRequest` 的映射，或页面自己的请求构造，如作业页补运行状态、字典项补 `dictId`）。服务端按字段键从响应的一行里取值，所以：

- `wholeList: true`：列表操作一次返回整份、不分页也不收筛选（权限目录、菜单、套餐），只给「全部」一档；菜单整棵树按先序展开成行。
- `columnPaths`：在浏览器里算出来的字段，响应里没有这个键。给响应里的取值路径（点号接下一层、数组用下标，`|` 分隔几条备选），如作业的 `kind: 'triggers.0.kind'`、委托对象的 `target: 'roleName|permission'`；给 `null` 即导出中心不导这一列（作业的运行状态、约束规则的项数）。本地 CSV 不受影响，照常取行里的值。

`files/tests/views/export-center/page-columns.spec.ts` 挂载每个声明了导出的页面，核对导出的列都能在列表操作的响应里取到值、业务类型都登记在导出中心页的 `KNOWN_BUSINESS_TYPES` 里（导出中心按它把业务类型显示成页面或页签的标题）。

有导入字段且资源实现了 `create` 或 `importCenter` 时出导入按钮，声明了 `importPermission` 的还要有该权限（导入用新建权限）。导入字段缺省是标了 `importable` 的字段；模板与列表列对不上时（列表一列合并显示了几个字段，或导入要的字段列表里没有）在页面上写 `importFields` 显式给出，选项直接写 `options`。导入时可下载按导入字段生成的 CSV 模板：

- `create`：只收 CSV，前端解析、校验必填与取值，并发 4 逐行新建；失败行可下载错误明细，导入完由前端记一条导入历史（`import-histories.create`，记下 `pageCode` 与页面声明的 `resourceCode`）。
- `importCenter`：收 CSV 与 Excel（XLSX），文件上传后交给服务端导入（`import-tasks.submit`，见[导入任务](../backend/file#导入任务)），对话框按秒查进度，结束后列出前 200 条行错误，失败行连同原因在结果文件里下载；导入历史由后端记。导入字段按 `dataType` 换成列的取值形状（数字、布尔、日期、日期时间、JSON，其余是文本），一格多个编码的在 `valueTypes` 里写 `List`；`parameters` 是与行一起交过去的其余字段，日期按当前的显示时区换算。

导入前要页面自己补的输入（如用户导入共用的初始密码）放进 `#import-options` 插槽，`importReady` 返回是否已填好，没填好时「开始导入」不可点。对话框里显示本人在这一页最近几次导入。

## 个人设置

列设置、搜索设置与条件预设按 `pageCode` 存在本地，并写入用户设置（`user-settings`，场景 `Page`）：开着同步时以后端那份为准，换设备打开页面即取到；其他设备上改了，已打开的页面经实时推送（`UserSettingChanged`）即时应用。

排序有三处来源：列设置里每列的升 / 降箭头是这页的默认排序（多列时按列的先后定优先级），点列头排序只在本次浏览有效，条件预设存的是保存那一刻正在用的排序。首次加载时设了默认预设的按预设，否则按默认排序；开着同步时等后端那份回来再定，换了设备也按账号上的默认排序。搜索区「重置」清空筛选后回到默认排序。

条件预设的入口是搜索区的书签按钮，跨设备同步由偏好设置里单独的「条件预设」开关控制（与表格设置分开）：

- 点开后在「预设条件」下列出已存的预设：点名称即套用（筛选、排序与每页条数），悬停能看到它存的筛选与排序；点眼睛预览，下面那块换成它存的条件（名称行收起、保存置灰），再点一次或关掉浮层即还原；星标设为默认（再点一次取消），也可以删除。浮层底部有一段同款说明。
- 「当前条件」第一行填预设名称，下面每个条件一个标签、一行一个，列出现在的筛选（字段名与选项名、日期区间、多选的值）、排序与每页条数，保存的就是这些；右上角保存（在名称框里回车也行），与已有预设同名时覆盖它。
- 设了默认预设的页面在首次加载时就按它查询，不会先按空条件查一遍。开着同步时会等后端那份回来，它和列设置是同一条记录，不多等一趟。
- 页面也可以经模板 ref 调用 `saveView`、`applyView`、`removeView` 与 `setDefaultView`（传 `null` 取消默认）。

## 已知限制

- 树表的批量操作只认勾选的顶层行。

## 下一步

- [契约与请求](./request) · [常用组件](./components) · [权限与脱敏](./permission)
