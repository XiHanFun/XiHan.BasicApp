<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { MenuNode } from '@xihan-ui/headless'
import type { ActionSchema, ListFieldSchema, PageSchema, SchemaActionPayload, SchemaColumn } from './types'
import type { PresetSnapshot } from './usePresetManager'
import type { TableDensity } from './useTableSettings'
import type { ExportValueType } from '~/types'
import type { ApiId } from '~/types/contracts'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhButtonSuffix, XhCardContent, XhCardRoot, XhMenuRoot, XhSkeletonItem, XhSkeletonRoot } from '@xihan-ui/vue'
import { computed, onMounted, ref, useSlots, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { dialog, toast, useIsMobile, usePageGuide } from '~/composables'
import { islandStart } from '~/composables/useDynamicIsland'
import { usePermission } from '~/hooks'
import { Icon } from '~/iconify'
import { useAppContext, useAppStore } from '~/stores'
import { deepClone, exportValueType, getDisplayTimeZone } from '~/utils'
import { BATCH_LIMIT } from '../batch/batch-action'
import { VNodeRender } from '../common/VNodeRender'
import XIconButton from '../common/XIconButton.vue'
import { actionMenuPrefix } from './action-menu'
import { actionMenuTone } from './action-tone'
import { schemaGuideChapter, schemaPageGuideChapter } from './guide'
import { formatFieldText } from './renderer'
import { renderRowActionMenu } from './row-action-menu'
import SchemaActionPanel from './SchemaActionPanel.vue'
import SchemaImportDialog from './SchemaImportDialog.vue'
import SchemaPresetMenu from './SchemaPresetMenu.vue'
import SchemaSearchPanel from './SchemaSearchPanel.vue'
import SchemaSearchSettings from './SchemaSearchSettings.vue'
import SchemaTablePanel from './SchemaTablePanel.vue'
import SchemaTableSettings from './SchemaTableSettings.vue'
import { indexColWidth, PREFIX_COL_W, queryFiltersFromSchema, toColumns, toExportFields, toImportFields } from './selectors'
import { usePresetManager } from './usePresetManager'
import { useSchemaDictionaries } from './useSchemaDictionaries'
import { useSchemaExport } from './useSchemaExport'
import { useSchemaTable } from './useSchemaTable'
import { useSearchSettings } from './useSearchSettings'
import { useTableSettings } from './useTableSettings'

/**
 * Schema 驱动的列表页引擎：一份 PageSchema 铺出搜索、操作、表格、分页与导入导出
 *
 * 页面级、行级与批量操作统一经 action 事件上抛，具体逻辑由页面处理
 */
defineOptions({ name: 'SchemaPage' })

const props = defineProps<{
  /** 页面单一事实源 */
  schema: PageSchema<Row>
  /** 逐行附加属性（class / style / 事件）：主从页用它做整行点选与当前行高亮 */
  rowProps?: (row: Row, rowIndex: number) => Record<string, unknown>
}>()

const emit = defineEmits<{
  /** 操作事件（页面级/行级/批量级统一上抛，由页面处理具体逻辑） */
  action: [payload: SchemaActionPayload<Row>]
}>()

// 行类型在框架边界放宽：页面侧以 PageSchema<ConcreteDto> 定义时保有完整类型安全；
// 此处用宽松行类型规避 Vue 泛型组件 prop 协变限制（具名 DTO 无索引签名，不兼容 Record<string, unknown>）
// eslint-disable-next-line ts/no-explicit-any
type Row = Record<string, any>

const { t, te } = useI18n()
const { hasPermission } = usePermission()
const appStore = useAppStore()

const firstLoaded = ref(false)
const checkedKeys = ref<Array<string | number>>([])
/** 页面根：页面引导的锚点只在它里面找 */
const pageRootRef = ref<HTMLElement | null>(null)

const table = useSchemaTable<Row>(props.schema)
const { loading, rows, total, totals, page, pageSize, filters, sorts, search, reset, changePage, changePageSize, changeSort, remove } = table

/**
 * 异步选项：按字段的 dictCode（系统字典）或 optionsLoader 取选项并注入 field.options，
 * 单元格按值映射名称、搜索区渲染为下拉。取到的优先，为空时回退字段静态 options
 */
const dictionaries = useSchemaDictionaries(() => props.schema.fields)
const resolvedFields = computed<ListFieldSchema[]>(() =>
  props.schema.fields.map((field) => {
    // 字段脱敏已由服务端在响应里落地，前端不再二次打码
    if (!field.dictCode && !field.optionsLoader) {
      return field
    }
    const options = dictionaries.optionsFor(field)
    return options && options !== field.options
      ? { ...field, options }
      : field
  }),
)
const resolvedSchema = computed<PageSchema<Row>>(() => ({ ...props.schema, fields: resolvedFields.value }))

/** 搜索字段池：所有 searchable 或 advancedSearch 且有权限的字段（保持 schema order） */
const searchPool = computed<ListFieldSchema[]>(() =>
  [...resolvedFields.value]
    .filter(f => (f.searchable || f.advancedSearch) && (!f.permission || hasPermission(f.permission)))
    .sort((a, b) => (a.order ?? 0) - (b.order ?? 0)),
)

/** 搜索设置（固定/排序，按 pageCode 持久化）→ 派生常用/高级字段 */
const searchSettings = useSearchSettings(props.schema.pageCode, searchPool)
const searchFields = searchSettings.commonFields
const advancedFields = searchSettings.advancedFields

/** 表格可选列字段（可见 + 有权限），作为列设置来源 */
const columnFields = computed<ListFieldSchema[]>(() =>
  resolvedFields.value.filter(f => f.visible !== false && (!f.permission || hasPermission(f.permission))),
)

/** 当前主体能读的全部字段（含表格隐藏列与只供搜索的字段） */
const readableFields = computed<ListFieldSchema[]>(() =>
  resolvedFields.value.filter(f => !f.permission || hasPermission(f.permission)),
)

/**
 * 悬停速览字段：全部可读字段（含表格隐藏列——速览的增量价值），脱敏已由服务端落地
 * 受偏好「表格悬停速览」开关控制：关闭时返回空列表，下游据此停用悬停行为
 */
const peekFields = computed<ListFieldSchema[]>(() =>
  appStore.tableRowPeek
    ? readableFields.value
    : [],
)

/** 列设置（显隐/顺序/固定/密度/风格/多选/序号/合计位置/列宽/每列默认排序，按 pageCode 持久化）。多选默认打开 */
const settings = useTableSettings(props.schema.pageCode, columnFields, { defaultSelectable: true })

const { isMobile } = useIsMobile()
/** 手机上一行排成一张卡片（表格设置里可改回表格）：表格面板与骨架屏按同一个判定 */
const cardMode = computed(() => isMobile.value && settings.mobileLayout.value === 'cards')

// 初始默认排序先取本地的（restore 同步执行），首次加载前等后端那份回来再取一次（见 onMounted）；列头排序与套用预设只改本次会话
if (settings.defaultSorts.value.length) {
  sorts.value = [...settings.defaultSorts.value]
}

// 首次加载之后其它设备推来默认排序：用户还没自己排序时才应用并刷新（避免覆盖用户当前排序）
watch(() => settings.defaultSorts.value, (ds) => {
  if (ds.length && firstLoaded.value && !sorts.value.length) {
    changeSort([...ds])
  }
})

/** 列内排序图标循环（无 → 升 → 降）并立即重新取数，优先级按列顺序 */
function onCycleSort(key: string) {
  settings.cycleSort(key)
  changeSort([...settings.defaultSorts.value])
}

/**
 * 表格重挂载令牌：拖拽列宽会写进表格面板自己的 draggedWidths（它盖住 column.width），
 * 当通过「列宽输入框 / 恢复默认」改宽度时需重建表格清掉该缓存，新值才生效
 */
const tableRemountKey = ref(0)
/** 本会话被拖拽过的列（宽度已被面板内的 draggedWidths 接管，需重挂载才能被输入框覆盖） */
const draggedColumnKeys = new Set<string>()

/** 重建表格，清掉面板里记着的拖拽列宽 */
function remountTable() {
  tableRemountKey.value += 1
  draggedColumnKeys.clear()
}

/** 拖拽列宽 → 即时写入列设置（待「保存」落库）；记录该列已被拖拽 */
function onColumnResize(key: string, width: number) {
  draggedColumnKeys.add(key)
  settings.setWidth(key, width)
}

/** 输入框改列宽 → 写入列设置；若该列曾被拖拽，重建表格以清掉面板内的拖拽覆盖 */
function onColumnWidthInput(key: string, width: number | undefined) {
  settings.setWidth(key, width)
  if (draggedColumnKeys.has(key)) {
    remountTable()
  }
}

/** 恢复默认：重置设置并重建表格，清掉面板内的列宽拖拽覆盖 */
function onResetTableSettings() {
  settings.resetDefault()
  remountTable()
}

/** 表格设置落库（本地 + 后端），调整本身即时生效；同步反馈归灵动岛 */
function onSaveTableSettings() {
  settings.save()
}

/** 搜索设置落库（本地 + 后端），调整本身即时生效；同步反馈归灵动岛 */
function onSaveSearchSettings() {
  searchSettings.save()
}

/**
 * 页面引导：先是列表页通用的一章，页面写了 guide 再接本页的业务一章
 * 首批数据回来、表格与搜索区按同步后的设置摆好之后才算就绪，自动播放等它
 */
usePageGuide({
  root: () => pageRootRef.value,
  ready: () => firstLoaded.value && settings.ready.value && searchSettings.ready.value,
  chapters: () => props.schema.guide
    ? [
        schemaGuideChapter,
        schemaPageGuideChapter(props.schema.pageCode, () => te(props.schema.pageName)
          ? t(props.schema.pageName)
          : props.schema.pageName, props.schema.guide),
      ]
    : [schemaGuideChapter],
})

/** 局部全屏 */
const isFullscreen = ref(false)
/** 切换局部全屏 */
function toggleFullscreen() {
  isFullscreen.value = !isFullscreen.value
}

/**
 * 条件预设：把筛选、排序与每页条数存成命名方案，按 pageCode 存本地并随「条件预设」同步开关跨端同步
 * 设了默认的预设在首次加载时套用；搜索区的条件预设按钮与模板 ref 上的 savePreset / applyPreset 都走这里
 */
const presetManager = usePresetManager(props.schema.pageCode)

/** 搜索区重置：清空筛选后回到默认排序 */
function resetSearch() {
  reset([...settings.defaultSorts.value])
}

/** 当前的筛选、排序与每页条数：条件预设浮层据此说明「保存的是什么」 */
const currentConditions = computed<PresetSnapshot>(() => ({
  filters: { ...filters },
  sorts: sorts.value,
  pageSize: pageSize.value,
}))

/** 当前列表状态的快照（深拷贝，之后改筛选不影响已存的预设） */
function currentSnapshot(): PresetSnapshot {
  return deepClone({
    filters: { ...filters },
    sorts: [...sorts.value],
    pageSize: pageSize.value,
  })
}

/** 保存当前列表状态为命名方案：同名的覆盖它的快照，并成为当前预设 */
function savePreset(name: string) {
  const trimmed = name.trim()
  const existing = presetManager.presets.value.find(preset => preset.name === trimmed)
  // 同名的覆盖它的快照，没有同名才新建
  if (existing)
    presetManager.updatePreset(existing.code, currentSnapshot())
  const code = existing?.code ?? presetManager.addPreset(trimmed, currentSnapshot()).code
  presetManager.applyPreset(code)
}

/** 把快照落到表格状态（不查询） */
function restoreSnapshot(snapshot: PresetSnapshot) {
  // 置 null 而非 delete：保持搜索控件受控，避免控件回退到自己的内部值而残留旧选择（同 reset）
  for (const key of Object.keys(filters)) {
    filters[key] = null
  }
  Object.assign(filters, deepClone(snapshot.filters))
  sorts.value = snapshot.sorts
    ? [...snapshot.sorts]
    : []
  if (snapshot.pageSize) {
    pageSize.value = snapshot.pageSize
  }
}

/** 套用预设：落地快照到表格状态并刷新 */
function applyPreset(code: string) {
  const snapshot = presetManager.applyPreset(code)
  if (!snapshot) {
    return
  }
  restoreSnapshot(snapshot)
  search()
}

/** 行级操作（有权限） */
const rowActions = computed(() =>
  (props.schema.actions ?? []).filter(a => a.scope === 'row' && (!a.permission || hasPermission(a.permission))),
)

/** 批量操作（有权限） */
const batchActions = computed(() =>
  (props.schema.actions ?? []).filter(a => a.scope === 'batch' && (!a.permission || hasPermission(a.permission))),
)

/** 选中的行对象 */
const selectedRows = computed(() => {
  const rowKey = props.schema.rowKey ?? 'basicId'
  const keySet = new Set(checkedKeys.value)
  return rows.value.filter(row => keySet.has((row as Record<string, unknown>)[rowKey] as string | number))
})

/** 列：schema 派生列（应用列设置：显隐/顺序/固定）+ 行操作列 */
const columns = computed<SchemaColumn<Row>[]>(() => {
  const base = toColumns(resolvedSchema.value, hasPermission, {
    visibleKeys: settings.visibleKeys.value,
    columnOrder: settings.columnOrder.value,
    fixedMap: settings.fixedMap.value,
    widthMap: settings.widthMap.value,
  })
  if (rowActions.value.length === 0) {
    return base
  }
  const actionColumn: SchemaColumn<Row> = {
    key: '__actions__',
    title: t('component.schema_page.actions_column'),
    width: 90,
    fixed: 'right',
    render: (row: Row) => renderRowActions(row),
  }
  return [...base, actionColumn]
})

/** 合计里列哪几项：标了 inTotals 的列，不随本人的列显隐变 */
const totalsColumns = computed<SchemaColumn<Row>[]>(() =>
  toColumns(resolvedSchema.value, hasPermission).filter(column => column.inTotals))

/** 行展开：页面提供 #expand 作用域插槽时启用（行前出现展开箭头，展开渲染该插槽内容） */
const slots = useSlots()
const renderExpand = computed(() => (slots.expand
  ? (row: Row) => slots.expand!({ row })
  : undefined))

/** 这一行能用的操作：页面声明的 visible 逐行判断 */
function visibleRowActions(row: Row): ActionSchema<Row>[] {
  return rowActions.value.filter(a => !a.visible || a.visible(row))
}

/** 行操作列：收成一颗「更多」菜单，选中后派发对应的行级操作 */
function renderRowActions(row: Row) {
  const actions = visibleRowActions(row).map(a => ({
    key: a.key,
    title: a.title,
    icon: a.icon,
    tone: a.tone,
    disabled: a.disabled
      ? a.disabled(row)
      : false,
  }))
  return renderRowActionMenu(actions, t('component.schema_page.more'), key => dispatchAction(key, { key, scope: 'row', row }))
}

/** 派发操作：声明了 confirm 的先二次确认再上抛，页面不必各自写确认框 */
function dispatchAction(key: string, payload: SchemaActionPayload<Row>) {
  const action = (props.schema.actions ?? []).find(item => item.key === key && item.scope === payload.scope)
  if (!action?.confirm) {
    emit('action', payload)
    return
  }

  // 确认文案可以按行拼；没给就用通用的那句
  const content = typeof action.confirmText === 'function'
    ? (payload.row
        ? action.confirmText(payload.row)
        : undefined)
    : action.confirmText
  void dialog.confirm({
    title: action.title,
    content: content ?? t('component.schema_page.action_confirm'),
    badge: 'warning',
    tone: action.tone === 'danger'
      ? 'danger'
      : undefined,
    okText: t('component.schema_page.confirm'),
    cancelText: t('component.schema_page.cancel'),
    onOk: () => {
      emit('action', payload)
    },
  })
}

/** 工具栏上的页面级操作 */
function onPageAction(key: string) {
  dispatchAction(key, { key, scope: 'page' })
}

/** 页面声明的批量操作，带上当前选中的行 */
function onBatchAction(key: string) {
  dispatchAction(key, { key, scope: 'batch', rows: selectedRows.value })
}

/** 清空选择 */
function clearSelection() {
  checkedKeys.value = []
}

/** 把勾选换成这些行（按 rowKey） */
function select(keys: ReadonlyArray<number | string>) {
  checkedKeys.value = [...keys]
}

/** 声明了 applicable 的批量操作：勾选里适用的条数 */
function batchApplicableCount(action: ActionSchema<Row>): number | undefined {
  return action.applicable
    ? selectedRows.value.filter(action.applicable).length
    : undefined
}

/** 批量按钮的文字：声明了 applicable 的带上适用条数 */
function batchActionTitle(action: ActionSchema<Row>): string {
  const count = batchApplicableCount(action)
  return count === undefined
    ? action.title
    : t('component.schema_page.batch_action_count', { label: action.title, count })
}

/** 一条都不适用，或适用的超过一次能提交的条数时置灰 */
function batchActionDisabled(action: ActionSchema<Row>): boolean {
  const count = batchApplicableCount(action)
  return count !== undefined && (count === 0 || count > BATCH_LIMIT)
}

/** 内置批量删除：依赖 resource.remove + schema.batchRemovable */
const canBatchRemove = computed(() => !!props.schema.batchRemovable && !!props.schema.resource.remove && (!props.schema.removePermission || hasPermission(props.schema.removePermission)))
const batchRemoving = ref(false)

/** 批量启停：依赖 resource.updateStatus，按 statusPermission 门控 */
const canBatchStatus = computed(() => !!props.schema.resource.updateStatus && (!props.schema.statusPermission || hasPermission(props.schema.statusPermission)))
const batchStatusUpdating = ref(false)

/** 内置批量删除：确认后逐行删除，按成败条数汇总提示 */
function handleBatchRemove() {
  const targets = selectedRows.value
  const removeFn = props.schema.resource.remove
  if (targets.length === 0 || !removeFn) {
    return
  }
  const rowKey = props.schema.rowKey ?? 'basicId'
  void dialog.confirm({
    title: t('component.schema_page.batch_delete_title'),
    content: t('component.schema_page.batch_delete_content', { count: targets.length }),
    badge: 'warning',
    tone: 'danger',
    okText: t('component.schema_page.batch_delete_confirm'),
    cancelText: t('common.actions.cancel'),
    /** 确认后并发删除；个别失败不影响其余，全部有了结果再收尾 */
    onOk: async () => {
      batchRemoving.value = true
      try {
        const results = await Promise.allSettled(
          targets.map(row => removeFn((row as Record<string, unknown>)[rowKey] as ApiId)),
        )
        const failed = results.filter(r => r.status === 'rejected').length
        if (failed === 0) {
          toast.success(t('component.schema_page.deleted_count', { count: targets.length }))
        }
        else {
          toast.warning(t('component.schema_page.delete_partial', { success: targets.length - failed, failed }))
        }
        // 不管成败都清掉选择并重新取数，列表以后端为准
        clearSelection()
        await table.load()
      }
      finally {
        batchRemoving.value = false
      }
    },
  })
}

/** 批量启停：对选中行逐个调用 resource.updateStatus(id, enabled)，并发执行后汇总 */
function handleBatchStatus(enabled: boolean) {
  const targets = selectedRows.value
  const updateFn = props.schema.resource.updateStatus
  if (targets.length === 0 || !updateFn) {
    return
  }
  const rowKey = props.schema.rowKey ?? 'basicId'
  const label = enabled
    ? t('component.schema_page.label_enable')
    : t('component.schema_page.label_disable')
  void dialog.confirm({
    title: t('component.schema_page.batch_action_title', { label }),
    content: t('component.schema_page.batch_action_content', { label, count: targets.length }),
    badge: 'warning',
    okText: t('component.schema_page.batch_status_confirm', { label }),
    cancelText: t('common.actions.cancel'),
    /** 确认后并发改状态；个别失败不影响其余，全部有了结果再收尾 */
    onOk: async () => {
      batchStatusUpdating.value = true
      try {
        const results = await Promise.allSettled(
          targets.map(row => updateFn((row as Record<string, unknown>)[rowKey] as ApiId, enabled)),
        )
        const failed = results.filter(r => r.status === 'rejected').length
        if (failed === 0) {
          toast.success(t('component.schema_page.status_done_count', { label, count: targets.length }))
        }
        else {
          toast.warning(t('component.schema_page.status_partial', { label, success: targets.length - failed, failed }))
        }
        // 不管成败都清掉选择并重新取数，列表以后端为准
        clearSelection()
        await table.load()
      }
      finally {
        batchStatusUpdating.value = false
      }
    },
  })
}

/** 内置批量操作在菜单里的键，与页面声明的批量操作分开 */
const BATCH_MENU_ENABLE = '__batch_enable__'
const BATCH_MENU_DISABLE = '__batch_disable__'
const BATCH_MENU_DELETE = '__batch_delete__'

/** 手机上一排按钮放不下：批量启停、页面声明的批量操作与批量删除收进一颗「批量操作」菜单，删除放最后 */
const batchMenuOptions = computed<MenuNode[]>(() => [
  ...(canBatchStatus.value
    ? [
        {
          value: BATCH_MENU_ENABLE,
          label: t('component.schema_page.batch_enable'),
        },
        {
          value: BATCH_MENU_DISABLE,
          label: t('component.schema_page.batch_disable'),
          tone: 'warning' as const,
        },
      ]
    : []),
  ...batchActions.value.map(action => ({
    value: action.key,
    label: batchActionTitle(action),
    tone: actionMenuTone(action.tone),
    disabled: batchActionDisabled(action),
  })),
  ...(canBatchRemove.value
    ? [
        {
          value: BATCH_MENU_DELETE,
          label: t('component.schema_page.batch_delete'),
          tone: 'danger' as const,
        },
      ]
    : []),
])
const batchMenuPrefix = computed(() => actionMenuPrefix(batchActions.value))

/** 批量菜单选中一项：内置的三项各走各的处理，其余是页面声明的批量操作 */
function onBatchMenuSelect(value: string) {
  if (value === BATCH_MENU_ENABLE)
    handleBatchStatus(true)
  else if (value === BATCH_MENU_DISABLE)
    handleBatchStatus(false)
  else if (value === BATCH_MENU_DELETE)
    handleBatchRemove()
  else
    onBatchAction(value)
}

/** 重新取数，供页面在增删改之后调用 */
function reload() {
  return table.load()
}

/** 导出字段（exportable + 权限） */
const exportFields = computed(() => toExportFields(resolvedSchema.value, hasPermission))

/** 有效导出列：页面声明了 exportable 则用之，否则回退为当前可见列（"导出所见"） */
const effectiveExportFields = computed(() => exportFields.value.length ? exportFields.value : columnFields.value)

/** 取导出行：列表模式翻页拉全集（受安全上限约束）；树形模式展平当前树 */
async function fetchExportRows(): Promise<Row[]> {
  const childrenKey = props.schema.tree?.childrenKey ?? 'children'
  if (table.isTree) {
    const flat: Row[] = []
    /** 深度优先把树摊平，父在前、子在后 */
    const walk = (nodes: Row[]) => {
      for (const node of nodes) {
        flat.push(node)
        const children = (node as Record<string, unknown>)[childrenKey] as Row[] | undefined
        if (children?.length) {
          walk(children)
        }
      }
    }
    walk(rows.value)
    return flat
  }
  const pageFn = props.schema.resource.page
  // 一次返回整份的列表没有分页接口，导手里已有的行
  if (!pageFn) {
    return [...rows.value]
  }
  // 按当前筛选与排序逐页取，最多取 5000 条
  const size = pageSize.value
  const cap = 5000
  const target = Math.min(total.value || cap, cap)
  const collected: Row[] = []
  let current = 1
  while (collected.length < target) {
    const result = await pageFn({
      page: current,
      pageSize: size,
      sorts: [...sorts.value],
      filters: { ...filters },
      // 导出复用列表的区间/多选过滤，保证导出范围与界面筛选一致
      conditionFilters: queryFiltersFromSchema(props.schema.fields, filters),
    })
    const items = result.items ?? []
    // 空页或不满一页说明已经取到头，不再往后翻
    if (items.length === 0) {
      break
    }
    collected.push(...items)
    if (items.length < size) {
      break
    }
    current += 1
  }
  return collected
}

const { exporting, exportCsv } = useSchemaExport<Row>({
  fields: () => effectiveExportFields.value,
  fileName: () => props.schema.pageCode,
  fetchRows: fetchExportRows,
})

// ── 导出中心：提交异步导出（resource.export 存在时启用「提交到导出中心」入口） ──
const appContext = useAppContext()
const canSubmitExport = computed(() => !!props.schema.resource.export)
const submittingExport = ref(false)

/** 导出中心的文件格式（与 exportTaskApi 的 format 同值） */
const EXPORT_FORMATS = [
  { format: 0, group: 'csv', label: 'component.schema_page.export_group_csv' },
  { format: 1, group: 'xlsx', label: 'component.schema_page.export_group_xlsx' },
] as const

/** 导出中心的范围：0 当前页 / 1 查询结果 / 2 全部；一次返回整份的列表只有「全部」，总带着条件的没有「全部」 */
const exportScopes = computed(() => props.schema.resource.export?.wholeList
  ? [
      { scope: 2, label: 'component.schema_page.export_all' },
    ]
  : [
      { scope: 1, label: 'component.schema_page.export_results' },
      { scope: 0, label: 'component.schema_page.export_current_page' },
      ...(props.schema.resource.export?.searchOnly
        ? []
        : [
            { scope: 2, label: 'component.schema_page.export_all' },
          ]),
    ])

/** 菜单值 center:<范围>:<格式> */
const exportMenuOptions = computed<MenuNode[]>(() => [
  // 每种格式一组、组内各档范围，组与组之间画分隔线
  ...EXPORT_FORMATS.flatMap(({ format, group, label }, index) => exportScopes.value.map((item, position) => ({
    value: `center:${item.scope}:${format}`,
    label: t(item.label),
    group,
    ...(position === 0
      ? {
          groupLabel: t(label),
          separatorBefore: index > 0,
        }
      : {}),
  }))),
  // 本地 CSV 与提交到导出中心不是一类事，条前画一条分隔线
  {
    value: 'local',
    label: t('component.schema_page.export_csv_local'),
    separatorBefore: true,
  },
])

/** 导出列定义：响应里的取值路径/标题/取值形状 + 枚举/字典 valueMap（原始值 → label，供服务端渲染）；浏览器里算出来、没有路径的字段不导 */
function buildExportColumns() {
  const paths = props.schema.resource.export?.columnPaths ?? {}
  return effectiveExportFields.value.filter(field => paths[field.key] !== null).map((field) => {
    const column: { key: string, title: string, valueMap?: Record<string, string>, type: ExportValueType } = {
      key: paths[field.key] ?? field.key,
      title: field.title,
      type: exportValueType(field.dataType),
    }
    if (field.options?.length) {
      column.valueMap = Object.fromEntries(field.options.map(option => [
        String(option.value),
        option.label,
      ]))
    }
    return column
  })
}

/** 提交导出任务到导出中心（scope：0 当前页 / 1 查询结果 / 2 全部；format：0 CSV / 1 XLSX） */
async function submitExport(scope: number, format: number) {
  const cfg = props.schema.resource.export
  if (!cfg) {
    return
  }
  const params = {
    page: page.value,
    pageSize: pageSize.value,
    sorts: [...sorts.value],
    filters: { ...filters },
    // 导出复用列表的区间/多选过滤，保证导出范围与界面筛选一致
    conditionFilters: queryFiltersFromSchema(props.schema.fields, filters),
  }
  const query = cfg.buildQuery
    ? cfg.buildQuery(params)
    : params
  submittingExport.value = true
  const task = islandStart('export:submit', t('island.export.submitting'), { icon: 'lucide:download', progress: 0 })
  try {
    await appContext.apis.exportTaskApi.submit({
      businessType: cfg.businessType,
      scope,
      format,
      querySnapshot: JSON.stringify(query),
      columns: buildExportColumns(),
      // 与页面显示时间用同一个时区
      timeZone: getDisplayTimeZone(),
    })
    task.success(t('island.export.submitted'), {
      detail: t('island.export.submitted_detail'),
    })
  }
  catch (error) {
    task.error(t('island.export.submit_failed'), { detail: (error as Error).message })
  }
  finally {
    submittingExport.value = false
  }
}

/** 导出菜单选中一项：本地生成 CSV，或按选定的范围与格式提交到导出中心 */
function onExportSelect(key: string) {
  if (key === 'local') {
    void exportCsv()
    return
  }
  if (key.startsWith('center:')) {
    const [, scope, format] = key.split(':')
    void submitExport(Number(scope), Number(format))
  }
}

/** 导出按钮权限门控（严格）：仅在页面声明了 exportPermission 且当前用户拥有该权限时才显示导出 */
const canExportPermitted = computed(() => !!props.schema.exportPermission && hasPermission(props.schema.exportPermission))
/** 导入按钮权限门控：声明了 importPermission 则需有权限才显示（导入仅在有导入字段、resource.create 或 importCenter 时存在） */
const canImportPermitted = computed(() => !props.schema.importPermission || hasPermission(props.schema.importPermission))

/** 导入：有导入字段（显式的 importFields 或 importable 字段）、resource.create 或 importCenter 存在、导入权限通过时，工具栏出现内置导入按钮 */
const importFields = computed(() => toImportFields(resolvedSchema.value, hasPermission))
const canImport = computed(() => importFields.value.length > 0
  && (!!props.schema.resource.create || !!props.schema.resource.importCenter)
  && canImportPermitted.value)
const importVisible = ref(false)

/** 导入完毕：有成功行则刷新列表 */
function onImportFinished(summary: { total: number, success: number, failed: number }) {
  if (summary.success > 0) {
    void table.load()
  }
}

onMounted(async () => {
  void dictionaries.resolve()
  // 首次加载用的排序：设了默认预设的按预设，否则按默认排序；开着同步时等后端的表格设置与预设都回来（同一条记录，不多等一趟）再定
  await Promise.all([presetManager.settled, settings.settled])
  sorts.value = [...settings.defaultSorts.value]
  const preferred = presetManager.presets.value.find(preset => preset.isDefault)
  const snapshot = preferred
    ? presetManager.applyPreset(preferred.code)
    : undefined
  if (snapshot)
    restoreSnapshot(snapshot)
  await table.load()
  firstLoaded.value = true
})

/**
 * 按字段把一行格式化成显示文本，供打印这类要显示值的场景
 * 选项列取名称、日期按格式、布尔为是/否，空值为空串；隐藏字段（只供搜索或导入）同样格式化
 */
function formatRow(row: object): Record<string, string> {
  const result: Record<string, string> = {}
  for (const field of resolvedFields.value) {
    const raw = (row as Record<string, unknown>)[field.key]
    result[field.key] = raw == null || raw === ''
      ? ''
      : formatFieldText(field, row as Row)
  }
  return result
}

defineExpose({
  reload,
  formatRow,
  remove,
  clearSelection,
  select,
  filters,
  // 当前页数据：主从页据此同步「当前行」（选中项被过滤掉时改选首条）
  rows,
  // 条件预设（搜索区有内置入口，页面也可以自己调）
  presets: presetManager.presets,
  activePresetCode: presetManager.activeCode,
  savePreset,
  applyPreset,
  removePreset: presetManager.removePreset,
  setDefaultPreset: presetManager.setDefault,
})

// 列表骨架屏：列宽/列数/行高全部对应真实表格 —— 从 columns 派生每列宽度，行高随密度（sm/md/lg）
const SKELETON_ROWS = 14
const SKELETON_ROW_HEIGHT: Record<TableDensity, number> = { sm: 40, md: 48, lg: 56 }
// 单元格内骨架条占列宽的比例（按列位置循环，模拟不同长度的内容）
const SKELETON_CELL_FILL = [
  '62%',
  '48%',
  '80%',
  '55%',
  '70%',
  '45%',
  '75%',
  '58%',
  '66%',
  '50%',
]

const skeletonRowHeight = computed(() => SKELETON_ROW_HEIGHT[settings.density.value])

/** 卡片骨架：几张卡、每张几行，值的骨架条按行轮换长短 */
const SKELETON_CARDS = 3
const SKELETON_CARD_LINES = 4
const SKELETON_CARD_FILL = ['46%', '34%', '52%', '28%']

const skeletonColumns = computed(() => {
  // 前缀列（展开/多选/序号）不在 columns 里——它们由表格面板按开关插入，骨架屏照同一套开关补上
  const prefix: Array<{ key: string, width: string, control: boolean, fill: string }> = []
  if (renderExpand.value) {
    prefix.push({
      key: '__expand__',
      width: `${PREFIX_COL_W}px`,
      control: true,
      fill: '',
    })
  }
  if (settings.selectable.value) {
    prefix.push({
      key: '__select__',
      width: `${PREFIX_COL_W}px`,
      control: true,
      fill: '',
    })
  }
  if (settings.showIndex.value) {
    prefix.push({
      key: '__index__',
      width: `${indexColWidth(Boolean(props.schema.tree))}px`,
      control: false,
      fill: '40%',
    })
  }
  return [
    ...prefix,
    ...columns.value.map((col, i) => ({
      key: col.key,
      // 按真实列宽，无宽度则 flex 平分剩余空间
      width: col.width === undefined
        ? ''
        : `${col.width}px`,
      control: false,
      fill: SKELETON_CELL_FILL[i % SKELETON_CELL_FILL.length] as string,
    })),
  ]
})
</script>

<template>
  <div ref="pageRootRef" class="flex overflow-hidden flex-col gap-2 p-3 h-full" :class="{ 'xh-schema-fullscreen': isFullscreen }">
    <!-- 搜索面板：与表格同款卡片容器；overflow 放开，高级条件浮层才不被卡片裁掉
         开着搜索设置同步时等后端那份回来再出，免得先按本地旧的常用 / 高级划分摆出来再换 -->
    <Transition name="app-arrive">
      <XhCardRoot
        v-if="searchSettings.ready.value && (searchFields.length || advancedFields.length)"
        class="xh-schema-card"
        variant="outline"
        style="overflow: visible"
        data-guide="schema.search"
      >
        <XhCardContent>
          <SchemaSearchPanel
            :advanced-fields="advancedFields"
            :common-fields="searchFields"
            :model="filters"
            @reset="resetSearch"
            @search="search"
          >
            <template #settings>
              <SchemaSearchSettings
                :settings="searchSettings.settings.value"
                @move="searchSettings.move"
                @reset="searchSettings.resetDefault"
                @toggle-pin="searchSettings.togglePin"
                @toggle-visible="searchSettings.toggleVisible"
                @save="onSaveSearchSettings"
              />
              <SchemaPresetMenu
                :presets="presetManager.presets.value"
                :active-code="presetManager.activeCode.value"
                :fields="readableFields"
                :current="currentConditions"
                @apply="applyPreset"
                @save="savePreset"
                @set-default="presetManager.setDefault"
                @remove="presetManager.removePreset"
              />
            </template>
          </SchemaSearchPanel>
        </XhCardContent>
      </XhCardRoot>
    </Transition>

    <!-- 工具条与表格同一张定高卡片（flex-1 + height:0）：工具条在上按自身高度，余下的高度都给表格 -->
    <XhCardRoot class="xh-schema-card flex-1" variant="outline" style="height: 0">
      <!-- 操作工具栏：页面级操作按钮 + 内置工具（刷新/导入/导出/列设置/全屏） -->
      <XhCardContent class="xh-schema-card__toolbar" data-guide="schema.toolbar">
        <SchemaActionPanel :actions="schema.actions ?? []" @action="onPageAction">
          <!-- 页面自定义的前置标签（如主从页的当前对象名） -->
          <template v-if="$slots['toolbar-leading']" #leading>
            <slot name="toolbar-leading" />
          </template>
          <template #toolbar>
            <!-- 页面自定义工具栏项 -->
            <slot name="toolbar" :reload="reload" />
            <XIconButton
              icon="lucide:refresh-cw"
              data-guide="schema.refresh"
              :label="t('common.actions.refresh')"
              @click="reload"
            />
            <XIconButton
              v-if="canImport"
              icon="lucide:upload"
              data-guide="schema.import"
              :label="schema.resource.importCenter ? t('component.schema_page.import_file') : t('component.schema_page.import_csv')"
              @click="importVisible = true"
            />
            <!-- 导出按钮：仅在页面声明 exportPermission 且用户有该权限时显示（精准门控）；
                 已登记导出 Provider 的页面额外提供「提交到导出中心」异步入口，否则本地同步 CSV -->
            <template v-if="effectiveExportFields.length && canExportPermitted">
              <!-- 两种格式各三档再加本地导出，超过组件库缺省的 20rem 上限：按落定那一侧的可用高度铺开 -->
              <XhMenuRoot
                v-if="canSubmitExport"
                trigger-as-child
                fit-available-height
                :collection="exportMenuOptions"
                @item-select="(details: { value: string }) => onExportSelect(details.value)"
              >
                <template #trigger>
                  <XhButton class="x-icon-btn" variant="ghost" size="sm" icon-only data-guide="schema.export" :aria-label="t('component.schema_page.export_menu')">
                    <Icon icon="lucide:download" />
                  </XhButton>
                </template>
              </XhMenuRoot>
              <!-- 未登记页面：维持本地同步 CSV 导出 -->
              <XIconButton
                v-else
                icon="lucide:download"
                data-guide="schema.export"
                :label="t('component.schema_page.export_csv')"
                :loading="exporting"
                @click="exportCsv"
              />
            </template>
            <SchemaTableSettings
              :columns="settings.columns.value"
              :density="settings.density.value"
              :table-style="settings.style.value"
              :align="settings.align.value"
              :selectable="settings.selectable.value"
              :show-index="settings.showIndex.value"
              :totals-placement="totalsColumns.length > 0 ? settings.totalsPlacement.value : undefined"
              :mobile-layout="settings.mobileLayout.value"
              @move="settings.move"
              @reset="onResetTableSettings"
              @set-density="settings.setDensity"
              @set-fixed="settings.setFixed"
              @set-width="onColumnWidthInput"
              @set-style="settings.setStyle"
              @set-align="settings.setAlign"
              @set-selectable="settings.setSelectable"
              @set-show-index="settings.setShowIndex"
              @set-totals-placement="settings.setTotalsPlacement"
              @set-mobile-layout="settings.setMobileLayout"
              @cycle-sort="onCycleSort"
              @toggle-visible="settings.toggleVisible"
              @save="onSaveTableSettings"
            />
            <XIconButton
              :icon="isFullscreen ? 'lucide:minimize' : 'lucide:maximize'"
              data-guide="schema.fullscreen"
              :label="isFullscreen ? t('component.schema_page.exit_fullscreen') : t('component.schema_page.enter_fullscreen')"
              @click="toggleFullscreen"
            />
          </template>
        </SchemaActionPanel>
      </XhCardContent>

      <!-- 表格容器：占满余下高度的 flex 列，滚动只发生在表格内部 -->
      <XhCardContent class="xh-schema-card__body--table" data-guide="schema.table">
        <!-- 列表骨架屏：列宽/行高对应真实表格，逐行逐列，形似即将加载出来的数据
             开着表格设置同步时也等后端那份回来，免得先按本地旧的列顺序、显隐与宽度摆出表格再换 -->
        <!-- 骨架即撤、表格淡入 -->
        <Transition name="app-fade">
          <!-- 手机上排成卡片时骨架也是几张卡片：卡头一条，正文几行「列名—值」 -->
          <XhSkeletonRoot v-if="(!firstLoaded || !settings.ready.value) && cardMode" class="xh-table-skeleton xh-card-skeleton" aria-hidden="true">
            <div v-for="card in SKELETON_CARDS" :key="card" class="xh-skel-card">
              <div class="xh-skel-card__head">
                <XhSkeletonItem v-if="settings.selectable.value" class="xh-skel-bar xh-skel-bar--square size-4.5" />
                <XhSkeletonItem class="xh-skel-bar h-3.5" style="inline-size: 24%" />
              </div>
              <div v-for="line in SKELETON_CARD_LINES" :key="line" class="xh-skel-card__line">
                <XhSkeletonItem class="xh-skel-bar h-3.5" style="inline-size: 22%" />
                <XhSkeletonItem class="xh-skel-bar h-3.5" :style="{ inlineSize: SKELETON_CARD_FILL[(card + line) % SKELETON_CARD_FILL.length] }" />
              </div>
            </div>
          </XhSkeletonRoot>
          <XhSkeletonRoot v-else-if="!firstLoaded || !settings.ready.value" class="xh-table-skeleton" aria-hidden="true">
            <div class="xh-skel-row xh-skel-row--head" :style="{ height: `${skeletonRowHeight}px` }">
              <div
                v-for="col in skeletonColumns"
                :key="`h-${col.key}`"
                class="xh-skel-cell"
                :style="col.width ? { flex: `0 0 ${col.width}` } : { flex: '1 1 0' }"
              >
                <XhSkeletonItem v-if="!col.control" class="xh-skel-bar h-3.5" style="inline-size: 52%" />
              </div>
            </div>
            <div
              v-for="row in SKELETON_ROWS"
              :key="row"
              class="xh-skel-row"
              :style="{ height: `${skeletonRowHeight}px` }"
            >
              <div
                v-for="col in skeletonColumns"
                :key="`r${row}-${col.key}`"
                class="xh-skel-cell"
                :style="col.width ? { flex: `0 0 ${col.width}` } : { flex: '1 1 0' }"
              >
                <XhSkeletonItem v-if="col.control" class="xh-skel-bar xh-skel-bar--square size-4.5" />
                <XhSkeletonItem v-else class="xh-skel-bar h-4.5" :style="{ inlineSize: col.fill }" />
              </div>
            </div>
          </XhSkeletonRoot>
          <!-- 表格：列表/树形两种模式（树形不分页、按 childrenKey 展开） -->
          <SchemaTablePanel
            v-else
            v-model:checked-keys="checkedKeys"
            :columns="columns"
            :data="rows"
            :density="settings.density.value"
            :striped="settings.style.value.striped"
            :bordered="settings.style.value.bordered"
            :split="settings.style.value.split"
            :align="settings.align.value"
            :show-index="settings.showIndex.value"
            :loading="loading"
            :page="page"
            :page-size="pageSize"
            :row-key="schema.rowKey ?? 'basicId'"
            :selectable="settings.selectable.value"
            :sorts="sorts"
            :total="total"
            :totals="totals"
            :totals-columns="totalsColumns"
            :totals-placement="settings.totalsPlacement.value"
            :cards="cardMode"
            :tree="!!schema.tree"
            :children-key="schema.tree?.childrenKey ?? 'children'"
            :default-expand-all="schema.tree?.defaultExpandAll ?? true"
            :remount-key="tableRemountKey"
            :row-props="rowProps"
            :peek-fields="peekFields"
            :render-expand="renderExpand"
            @sort="changeSort"
            @update:page="changePage"
            @update:page-size="changePageSize"
            @resize-column="onColumnResize"
          >
            <!-- 批量浮条：放在页脚，选中后不挤压表格空间 -->
            <template v-if="checkedKeys.length" #footer-actions>
              <div class="xh-batch-bar app-arrive">
                <span class="xh-batch-bar__count">{{ t('component.schema_page.selected_count_prefix') }} <strong>{{ checkedKeys.length }}</strong> {{ t('component.schema_page.selected_count_suffix') }}</span>
                <XhButton variant="ghost" size="sm" @click="clearSelection">
                  {{ t('component.schema_page.clear_selection') }}
                </XhButton>
                <!-- 手机上一排按钮放不下，收进一颗菜单（与行上的「更多」同款）；菜单按落定那一侧的可用高度铺开 -->
                <XhMenuRoot
                  v-if="isMobile && batchMenuOptions.length"
                  trigger-as-child
                  fit-available-height
                  :collection="batchMenuOptions"
                  @item-select="(details: { value: string }) => onBatchMenuSelect(details.value)"
                >
                  <template #trigger>
                    <XhButton size="sm" variant="outline" :loading="batchStatusUpdating || batchRemoving">
                      <XhButtonIndicator />
                      <XhButtonLabel>{{ t('component.schema_page.batch_menu') }}</XhButtonLabel>
                      <XhButtonSuffix><Icon icon="lucide:chevron-down" /></XhButtonSuffix>
                    </XhButton>
                  </template>
                  <template v-if="batchMenuPrefix" #item-prefix="node">
                    <VNodeRender :content="batchMenuPrefix!(node)" />
                  </template>
                </XhMenuRoot>
                <template v-else>
                  <XhButton
                    v-if="canBatchStatus"
                    size="sm"
                    variant="solid"
                    tone="success"
                    :loading="batchStatusUpdating"
                    @click="handleBatchStatus(true)"
                  >
                    <XhButtonIndicator />
                    <XhButtonLabel>{{ t('component.schema_page.batch_enable') }}</XhButtonLabel>
                  </XhButton>
                  <XhButton
                    v-if="canBatchStatus"
                    size="sm"
                    variant="solid"
                    tone="warning"
                    :loading="batchStatusUpdating"
                    @click="handleBatchStatus(false)"
                  >
                    <XhButtonIndicator />
                    <XhButtonLabel>{{ t('component.schema_page.batch_disable') }}</XhButtonLabel>
                  </XhButton>
                  <XhButton
                    v-if="canBatchRemove"
                    size="sm"
                    variant="solid"
                    tone="danger"
                    :loading="batchRemoving"
                    @click="handleBatchRemove"
                  >
                    <XhButtonIndicator />
                    <XhButtonLabel>{{ t('component.schema_page.batch_delete') }}</XhButtonLabel>
                  </XhButton>
                  <XhButton
                    v-for="action in batchActions"
                    :key="action.key"
                    size="sm"
                    variant="outline"
                    :tone="action.tone ?? 'neutral'"
                    :disabled="batchActionDisabled(action)"
                    @click="onBatchAction(action.key)"
                  >
                    {{ batchActionTitle(action) }}
                  </XhButton>
                </template>
              </div>
            </template>
          </SchemaTablePanel>
        </Transition>
      </XhCardContent>
    </XhCardRoot>

    <!-- 内置导入对话框（模板下载/解析/预校验/批量创建） -->
    <SchemaImportDialog
      v-if="canImport"
      v-model:show="importVisible"
      :create="schema.resource.create"
      :import-center="schema.resource.importCenter"
      :ready="schema.importReady"
      :fields="importFields"
      :page-code="schema.pageCode"
      :resource-code="schema.resourceCode"
      @finished="onImportFinished"
    >
      <template v-if="$slots['import-options']" #options>
        <slot name="import-options" />
      </template>
    </SchemaImportDialog>

    <!-- 默认插槽：承载页面自有弹窗/抽屉 -->
    <slot :reload="reload" />
  </div>
</template>

<style scoped>
/* 卡片内边距：Card 皮肤把内边距放在根上（--xh-card-p，缺省 surface-pad-lg），管理页的卡片走更紧的档
 * 只改这一个公开槽，随密度轴换档（紧凑 8/12、宽松 12/16）；不要再给 content 叠一层内边距，会双倍 */
.xh-schema-card {
  --xh-card-p: var(--xh-surface-pad-md) var(--xh-surface-pad-lg);
}

/* 工具条：高度随按钮，下边不留内衬，与表格的间隔由表格那一段的上内衬给 */
.xh-schema-card__toolbar {
  flex: none;
  padding-block-end: 0;
}

/* 表格那一段：占满余下高度的 flex 列，内部滚动；上内衬收一档，工具条与表格靠得近，看得出是一组 */
.xh-schema-card__body--table {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
  padding-block-start: var(--xh-surface-pad-sm);
}

/* 列表骨架屏：列宽/行高对应真实表格，单元格内边距 + 行分割线还原表格观感，填满表格区并裁剪溢出 */
.xh-table-skeleton {
  display: flex;
  flex: 1;
  flex-direction: column;
  overflow: hidden;
}

.xh-skel-row {
  display: flex;
  align-items: center;
  border-bottom: 1px solid var(--xh-border-subtle);
}

.xh-skel-row--head {
  border-bottom: 1px solid var(--xh-border-default);
}

.xh-skel-cell {
  box-sizing: border-box;
  min-width: 0;
  padding: 0 var(--xh-space-3);
}

/* 卡片骨架：与表格面板里的卡片同一副外形与间距 */
.xh-card-skeleton {
  gap: var(--xh-space-2_5);
}

.xh-skel-card {
  display: flex;
  flex: none;
  flex-direction: column;
  gap: var(--xh-space-3);
  padding: var(--xh-space-3);
  border: var(--xh-stroke-thin) solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
}

.xh-skel-card__head,
.xh-skel-card__line {
  display: flex;
  gap: var(--xh-space-3);
  align-items: center;
  justify-content: space-between;
}

.xh-skel-card__head {
  justify-content: flex-start;
}

.xh-skel-bar {
  border-radius: var(--xh-radius-full);
}

.xh-skel-bar--square {
  border-radius: var(--xh-shape-inset);
}

/* 按钮多、文案长时自己折行，不撑出页脚 */
.xh-batch-bar {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-2);
  align-items: center;
}

.xh-batch-bar__count {
  font-size: var(--xh-font-size-sm);
  color: var(--xh-fg-default);
  white-space: nowrap;
}

.xh-batch-bar__count strong {
  font-weight: var(--xh-font-weight-semibold);
}

.xh-schema-fullscreen {
  position: fixed;
  inset: 0;
  z-index: 1000;
  color: var(--xh-fg-default);
  background: var(--xh-bg-surface);
}
</style>
