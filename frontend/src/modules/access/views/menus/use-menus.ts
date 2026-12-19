/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import type { TreeSelectOption } from '~/types'
import { computed, reactive, ref } from 'vue'
import { exportCenter, menus as menusApi } from '~/contracts'
import { throwOnFailed } from '~/request'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type MenuRow = ResponseOf<'menus.list'>['items'][number]
export type MenuKind = MenuRow['kind']
export type MenuStatus = MenuRow['status']
/** 运营能新建的种类：页面菜单来自页面登记，不在这里新建 */
export type OperatorKind = Exclude<MenuKind, 'Page'>

export const MENU_KINDS: readonly MenuKind[] = ['Directory', 'Page', 'Link', 'Embed']
export const OPERATOR_KINDS: readonly OperatorKind[] = ['Directory', 'Link', 'Embed']
/** 带外部地址的种类：外链新标签打开，内嵌在应用里的 iframe 中打开 */
export function takesUrl(kind: MenuKind): boolean {
  return kind === 'Link' || kind === 'Embed'
}

export const MENU_STATUSES: readonly MenuStatus[] = ['Active', 'Disabled']

/** 运营节点的编码存为 custom.<名>（后端补前缀） */
export const CUSTOM_CODE_PREFIX = 'custom.'

/** 去掉首尾空白，空的写 null */
function blankToNull(value: string): null | string {
  return value.trim() === ''
    ? null
    : value.trim()
}

/** 深度优先摊平整棵树（上级菜单的候选、子页面判定都在摊平后的序列里找） */
export function flattenMenus(nodes: readonly MenuRow[], out: MenuRow[] = []): MenuRow[] {
  for (const node of nodes) {
    out.push(node)
    flattenMenus(node.children, out)
  }
  return out
}

/** 本地筛选登记的字段：menus.list 一次返回整棵树、不收筛选参数，搜索在取回的整树上做 */
const LOCAL_FILTERS = new Set([
  'keyword',
  'kind',
  'status',
  'isVisible',
  'isCustomized',
])

/** 搜索条件算不算没填 */
function isBlank(value: unknown): boolean {
  return value === undefined || value === null || (typeof value === 'string' && value.trim() === '')
}

/** 「是 / 否」条件与节点的布尔值是否相符；搜索框交来的可能是布尔，也可能是字符串 */
function matchesBoolean(value: unknown, actual: boolean): boolean {
  return String(value) === String(actual)
}

/**
 * 按搜索条件在本地筛整棵菜单树
 * 命中的节点连同祖先链留下，看得出层级；关键字匹配显示标题、编码、路由与外链地址
 * 没登记的字段、区间 / 多选出现即报错，不静默丢条件
 */
export function filterMenuTree(nodes: readonly MenuRow[], params: Pick<SchemaQueryParams, 'conditionFilters' | 'filters'>, titleOf: (node: MenuRow) => string): MenuRow[] {
  if (params.conditionFilters?.length)
    throw new Error('菜单树不支持区间 / 多选搜索：页面字段不要声明 searchRange / searchMultiple')
  const active = Object.entries(params.filters).filter(([, value]) => !isBlank(value))
  for (const [field] of active) {
    if (!LOCAL_FILTERS.has(field))
      throw new Error(`搜索字段 ${field} 没有登记菜单树的本地筛选`)
  }
  // 没有条件就显示整棵树
  if (active.length === 0)
    return [...nodes]
  const filters = Object.fromEntries(active)
  const keyword = isBlank(filters.keyword)
    ? null
    : String(filters.keyword).trim().toLowerCase()
  /** 节点自己是否满足全部条件 */
  const matches = (node: MenuRow): boolean => {
    if (keyword !== null && ![
      titleOf(node),
      node.code,
      node.route,
      node.externalUrl ?? '',
    ].some(text => text.toLowerCase().includes(keyword))) {
      return false
    }
    if (!isBlank(filters.kind) && node.kind !== filters.kind)
      return false
    if (!isBlank(filters.status) && node.status !== filters.status)
      return false
    if (!isBlank(filters.isVisible) && !matchesBoolean(filters.isVisible, node.isVisible))
      return false
    return isBlank(filters.isCustomized) || matchesBoolean(filters.isCustomized, node.isCustomized)
  }
  /** 自下而上筛：自己命中，或还有下级留下的，就留下 */
  const walk = (list: readonly MenuRow[]): MenuRow[] => list.flatMap((node) => {
    const children = walk(node.children)
    return matches(node) || children.length > 0
      ? [
          { ...node, children },
        ]
      : []
  })
  return walk(nodes)
}

/**
 * 菜单的 SchemaPage 资源（树形模式），整树含隐藏与运营节点、在本地筛选
 * 删除只对运营节点生效
 * 整树另交给 onLoaded：上级目录候选与子页面判定按整树算，不受搜索影响
 */
export function menusResource(titleOf: (node: MenuRow) => string, onLoaded: (nodes: MenuRow[]) => void = () => {}): SchemaResource<MenuRow> {
  return {
    tree: async (params: SchemaQueryParams) => {
      // 先把整棵树交出去，再按条件筛出要显示的
      const { items } = await menusApi.list({})
      onLoaded(items)
      return filterMenuTree(items, params, titleOf)
    },
    // 整棵树按先序展开成行
    export: exportCenter('menus.list', () => ({}), { wholeList: true }),
    remove: async id => throwOnFailed(await menusApi.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => menusApi.setStatus({
      id: String(id),
      status: enabled ? 'Active' : 'Disabled',
    }),
  }
}

/** 恢复默认：页面节点回到登记的展示并清掉定制标记 */
export function resetMenu(id: string): Promise<MenuRow> {
  return menusApi.reset({ id })
}

/** 弹窗表单：新建目录 / 外链与编辑共用一份（种类与编码只在新建时可填） */
export interface MenuForm {
  kind: MenuKind
  code: string
  title: string
  icon: string
  order: number
  /** 所属目录；null 即顶层 */
  parentId: null | string
  externalUrl: string
  permission: string
  isVisible: boolean
  keepAlive: boolean
  isAffix: boolean
  /** 只在新建时可填；已有节点的启停走行操作（menus.set-status） */
  status: MenuStatus
  badge: string
  /** 徽标语气；null 即不指定（文字徽标取中性、圆点取提醒红） */
  badgeType: null | string
  badgeDot: boolean
}

export type MenuEditorMode = 'create' | 'edit'

/** 提交前要校验的字段 */
export type MenuField = 'code' | 'externalUrl' | 'title'

/**
 * 菜单表单的全部问题（必填项），字段名 → 文案
 * 编码只在新建时填；带文案键的节点标题可留空；外链与内嵌要填地址
 */
export function menuProblems(t: Translate, form: MenuForm, state: { isEdit: boolean, hasTitleKey: boolean }): FieldProblems<MenuField> {
  const required = (field: string) => t('common.messages.field_required', { field })
  return {
    code: !state.isEdit && !form.code.trim() && required(t('access.menus.fields.code')),
    title: !state.hasTitleKey && !form.title.trim() && required(t('access.menus.fields.title')),
    externalUrl: takesUrl(form.kind) && !form.externalUrl.trim() && required(t('access.menus.fields.url')),
  }
}

/** 新建时的缺省值 */
function emptyForm(): MenuForm {
  return {
    kind: 'Directory',
    code: '',
    title: '',
    icon: '',
    order: 0,
    parentId: null,
    externalUrl: '',
    permission: '',
    isVisible: true,
    keepAlive: false,
    isAffix: false,
    status: 'Active',
    badge: '',
    badgeType: null,
    badgeDot: false,
  }
}

/**
 * 菜单的编辑弹窗（平台侧）：新建目录或外链、编辑节点
 * 页面节点只改展示，改过即定制；路由、组件与权限来自页面登记，不送
 * 子页面钉在登记的父页面下，所属目录不能改
 */
export function useMenuEditor(isChildPage: (node: MenuRow) => boolean) {
  const open = ref(false)
  const mode = ref<MenuEditorMode>('create')
  const editing = ref<MenuRow | null>(null)
  const form = reactive<MenuForm>(emptyForm())
  const submitting = ref(false)

  const isEdit = computed(() => mode.value === 'edit')
  const isPage = computed(() => form.kind === 'Page')
  /** 页面节点与内置的目录、外链带文案键：标题可留空，留空即按语言取；运营建的节点标题必填 */
  const hasTitleKey = computed(() => !!editing.value?.titleKey)
  /** 子页面不能离开登记的父页面；其余节点的所属目录都可以改 */
  const parentLocked = computed(() => editing.value !== null && isChildPage(editing.value))

  /** 表单回到缺省值，再盖上给出的部分 */
  function reset(next: Partial<MenuForm> = {}) {
    Object.assign(form, emptyForm(), next)
  }

  /** 新建：缺省目录、放在顶层；在某个目录行上新建即挂在该目录下 */
  function startCreate(kind: OperatorKind = 'Directory', parentId: null | string = null) {
    mode.value = 'create'
    editing.value = null
    reset({
      kind,
      parentId,
    })
    open.value = true
  }

  /** 打开编辑弹窗，回填这个节点 */
  function startEdit(row: MenuRow) {
    mode.value = 'edit'
    editing.value = row
    reset({
      kind: row.kind,
      code: row.code,
      title: row.title ?? '',
      icon: row.icon ?? '',
      order: row.order,
      parentId: row.parentId ?? null,
      externalUrl: row.externalUrl ?? '',
      permission: row.permission ?? '',
      isVisible: row.isVisible,
      keepAlive: row.keepAlive,
      isAffix: row.isAffix,
      status: row.status,
      badge: row.badge ?? '',
      badgeType: row.badgeType ?? null,
      badgeDot: row.badgeDot,
    })
    open.value = true
  }

  /** 新建时切换种类：所属目录照留（目录与外链都可以挂在目录下） */
  function changeKind(kind: OperatorKind) {
    form.kind = kind
  }

  /** 保存成功即关闭弹窗；失败原样抛出，由调用处提示 */
  async function submit(): Promise<void> {
    submitting.value = true
    try {
      const hasUrl = takesUrl(form.kind)
      const current = editing.value
      if (mode.value === 'edit' && current) {
        await menusApi.update({
          id: current.id,
          title: blankToNull(form.title),
          icon: blankToNull(form.icon),
          order: form.order,
          parentId: form.parentId,
          isVisible: form.isVisible,
          keepAlive: form.keepAlive,
          isAffix: form.isAffix,
          externalUrl: hasUrl
            ? blankToNull(form.externalUrl)
            : null,
          // 页面的权限码来自页面登记，不随编辑提交
          permission: current.kind === 'Page'
            ? null
            : blankToNull(form.permission),
          badge: blankToNull(form.badge),
          badgeType: form.badgeType,
          badgeDot: form.badgeDot,
        })
      }
      else {
        await menusApi.create({
          kind: form.kind,
          code: form.code.trim(),
          title: form.title.trim(),
          icon: blankToNull(form.icon),
          order: form.order,
          parentId: form.parentId,
          externalUrl: hasUrl
            ? blankToNull(form.externalUrl)
            : null,
          permission: blankToNull(form.permission),
          isVisible: form.isVisible,
          // 新建的只会是运营节点，其中只有内嵌会开标签页，能固定在标签栏
          isAffix: form.kind === 'Embed' && form.isAffix,
          status: form.status,
          badge: blankToNull(form.badge),
          badgeType: form.badgeType,
          badgeDot: form.badgeDot,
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
    mode,
    isEdit,
    isPage,
    hasTitleKey,
    parentLocked,
    editing,
    form,
    submitting,
    startCreate,
    startEdit,
    changeKind,
    submit,
  }
}

/** 不受搜索影响的整棵菜单树，给所属目录候选与子页面判定 */
export function useMenuTree() {
  const nodes = ref<MenuRow[]>([])
  const flat = computed(() => flattenMenus(nodes.value))

  /** 按 ID 找节点；顶层节点没有上级，传空得空 */
  function find(id: null | string | undefined): MenuRow | undefined {
    return id
      ? flat.value.find(node => node.id === id)
      : undefined
  }

  /** 是不是挂在另一个页面下的子页面 */
  function isChildPage(node: MenuRow): boolean {
    return node.kind === 'Page' && find(node.parentId)?.kind === 'Page'
  }

  /**
   * 所属目录的候选树，只留目录
   * excludeId（正在编辑的目录）连子树一起去掉：目录不能挂到自己或下级目录下
   */
  function directoryOptions(titleOf: (node: MenuRow) => string, excludeId: null | string = null): TreeSelectOption[] {
    /** 逐层留下目录；没有下级目录的不带 children */
    const build = (items: readonly MenuRow[]): TreeSelectOption[] => items
      .filter(node => node.kind === 'Directory' && node.id !== excludeId)
      .map((node) => {
        const children = build(node.children)
        return {
          value: node.id,
          label: titleOf(node),
          children: children.length > 0
            ? children
            : undefined,
        }
      })
    return build(nodes.value)
  }

  /** 换上列表刚取回的整棵树 */
  function setNodes(next: MenuRow[]) {
    nodes.value = next
  }

  return {
    nodes,
    flat,
    directoryOptions,
    find,
    isChildPage,
    setNodes,
  }
}
