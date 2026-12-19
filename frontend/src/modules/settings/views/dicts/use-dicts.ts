/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, ResponseOf } from '~/contracts'
import type { TreeSelectOption } from '~/types'
import { computed, reactive, ref } from 'vue'
import { dictItems as dictItemsApi, dicts as dictsApi, exportCenter, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type DictRow = ResponseOf<'dicts.list'>['items'][number]
export type DictItemRow = ResponseOf<'dict-items.tree'>['items'][number]
export type SettingStatus = DictRow['status']

/** 字典项树节点：dict-items.tree 按深度优先平铺（带 parentId），上级选择按 parentId 挂成嵌套 */
export type DictItemNode = DictItemRow & { children?: DictItemNode[] }

/** 弹窗表单：新建与编辑字典共用一份（编码只在新建时可改） */
export interface DictForm {
  code: string
  name: string
  category: string
  description: string
  /** 数字框清空时为 null，提交按 0 */
  order: null | number
  status: SettingStatus
}

/** 弹窗表单：新建与编辑字典项共用一份（项编码只在新建时可改） */
export interface DictItemForm {
  code: string
  name: string
  parentId: null | string
  value: string
  description: string
  metadata: string
  isDefault: boolean
  /** 数字框清空时为 null，提交按 0 */
  order: null | number
  status: SettingStatus
}

export type EditorMode = 'create' | 'edit'

/** 提交前要校验的字段（字典与字典项相同） */
export type DictField = 'code' | 'name'

/**
 * 字典表单的全部问题（提交前校验必填），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param mode 弹窗模式：编码只在新建时要填
 */
export function dictProblems(t: Translate, form: DictForm, mode: EditorMode): FieldProblems<DictField> {
  return {
    code: mode === 'create' && !form.code.trim() && t('common.messages.field_required', {
      field: t('settings.dicts.fields.code'),
    }),
    name: !form.name.trim() && t('common.messages.field_required', {
      field: t('settings.dicts.fields.name'),
    }),
  }
}

/**
 * 字典项表单的全部问题（提交前校验必填），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param mode 弹窗模式：项编码只在新建时要填
 */
export function dictItemProblems(t: Translate, form: DictItemForm, mode: EditorMode): FieldProblems<DictField> {
  return {
    code: mode === 'create' && !form.code.trim() && t('common.messages.field_required', {
      field: t('settings.dicts.item_fields.code'),
    }),
    name: !form.name.trim() && t('common.messages.field_required', {
      field: t('settings.dicts.item_fields.name'),
    }),
  }
}

/** 去掉首尾空白，空的当作没填，提交 null */
function blankToNull(value: string): null | string {
  return value.trim() === ''
    ? null
    : value.trim()
}

/** 新建字典的初始值 */
function emptyDictForm(): DictForm {
  return {
    code: '',
    name: '',
    category: '',
    description: '',
    order: 0,
    status: 'Active',
  }
}

/** 新建字典项的初始值，上级为空即顶层 */
function emptyItemForm(): DictItemForm {
  return {
    code: '',
    name: '',
    parentId: null,
    value: '',
    description: '',
    metadata: '',
    isDefault: false,
    order: 0,
    status: 'Active',
  }
}

/** 把后端的深度优先平铺列表按 parentId 挂成树；上级不在列表里的项按顶层处理 */
export function buildDictItemTree(items: readonly DictItemRow[]): DictItemNode[] {
  // 先把每一项复制成节点并按主键登记，再逐个挂到上级下面
  const nodes = new Map<string, DictItemNode>(items.map(item => [
    item.id,
    { ...item },
  ]))
  const roots: DictItemNode[] = []
  // 按原顺序挂，同一上级下的先后与后端排好的一致
  for (const item of items) {
    const node = nodes.get(item.id)!
    const parent = item.parentId
      ? nodes.get(item.parentId)
      : undefined
    if (parent)
      (parent.children ??= []).push(node)
    else
      roots.push(node)
  }
  return roots
}

/** 在树里按主键找节点 */
export function findDictItem(nodes: readonly DictItemNode[], id: null | string | undefined): DictItemNode | undefined {
  // 没有上级，不用找
  if (!id)
    return undefined
  for (const node of nodes) {
    if (node.id === id)
      return node
    // 这一支往下找，找到就停，不再看后面的
    const found = findDictItem(node.children ?? [], id)
    if (found)
      return found
  }
  return undefined
}

/**
 * 字典项可选的上级，不选即顶层
 * 去掉 `excludeId` 连同整棵子树：项不能挂到自己或自己的下级下面
 */
export function dictItemParentOptions(nodes: readonly DictItemNode[], excludeId?: string): TreeSelectOption[] {
  return nodes
    .filter(node => node.id !== excludeId)
    .map((node) => {
      // 没有下级的不带 children，下拉里就不出展开箭头
      const children = dictItemParentOptions(node.children ?? [], excludeId)
      return {
        value: node.id,
        label: `${node.code} · ${node.name}`,
        ...(children.length
          ? { children }
          : {}),
      }
    })
}

/** 字典列表的筛选登记 */
const DICT_QUERY: PageQueryMapping = {
  filters: {
    category: 'eq',
    owner: 'eq',
    status: 'eq',
    isBuiltIn: 'eq',
  },
}

/**
 * 左栏字典的 SchemaPage 资源：分页、删除、启停与导入新建
 * 读共享：列出平台字典与本侧字典；关键字匹配编码、名称与分类
 */
export function dictsResource(): SchemaResource<DictRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await dictsApi.list(toPageRequest(params, DICT_QUERY)),
      params,
    ),
    export: exportCenter('dicts.list', DICT_QUERY),
    // 内建、还有项、另一侧的字典由后端逐项拒绝
    remove: async id => throwOnFailed(await dictsApi.delete({
      ids: [
        String(id),
      ],
    })),
    // 更新是整体覆盖：先取当前值再只改状态
    updateStatus: async (id, enabled) => {
      const row = await dictsApi.get({
        id: String(id),
      })
      return dictsApi.update({
        id: row.id,
        name: row.name,
        category: row.category,
        description: row.description,
        order: row.order,
        status: enabled ? 'Active' : 'Disabled',
      })
    },
    // 导入：importable 字段组装的记录 → 新建请求（缺省值在此兜底）
    create: record => dictsApi.create({
      code: String(record.code ?? '').trim(),
      name: String(record.name ?? '').trim(),
      category: blankToNull(String(record.category ?? '')),
      description: blankToNull(String(record.description ?? '')),
      order: typeof record.order === 'number'
        ? record.order
        : 0,
    }),
  }
}

/** 当前字典的全部项挂成树：上级下拉与详情里的上级名称从它取 */
export async function loadDictItemTree(dictId: string): Promise<DictItemNode[]> {
  return buildDictItemTree((await dictItemsApi.tree({ dictId })).items)
}

/**
 * 右栏字典项的 SchemaPage 资源，关键字匹配编码、名称与附加值
 * `editable`（字典在调用方这一侧）时才带删除、启停与导入新建，导入的项都在顶层
 */
export function dictItemsResource(dictId: string, editable: boolean): SchemaResource<DictItemRow> {
  /** 列表与导出共用的请求：限定在这本字典里，另按状态筛选 */
  const toRequest = (params: SchemaQueryParams) => {
    const request = toPageRequest(params, {
      filters: { status: 'eq' },
    })
    request.filters.push({ field: 'dictId', operator: 'eq', value: dictId })
    return request
  }
  const page = async (params: SchemaQueryParams) => toSchemaPageResult(await dictItemsApi.list(toRequest(params)), params)
  const exported = exportCenter('dict-items.list', toRequest)
  if (!editable)
    return { page, export: exported }
  return {
    page,
    export: exported,
    // 还有下级的项由后端拒绝
    remove: async id => throwOnFailed(await dictItemsApi.delete({
      ids: [
        String(id),
      ],
    })),
    // 更新是整体覆盖：先取当前值再只改状态
    updateStatus: async (id, enabled) => {
      const row = await dictItemsApi.get({
        id: String(id),
      })
      return dictItemsApi.update({
        id: row.id,
        name: row.name,
        parentId: row.parentId,
        value: row.value,
        description: row.description,
        metadata: row.metadata,
        isDefault: row.isDefault,
        order: row.order,
        status: enabled ? 'Active' : 'Disabled',
      })
    },
    // 导入：importable 字段组装的记录 → 新建请求（导入到当前字典的顶层，缺省值在此兜底）
    create: record => dictItemsApi.create({
      dictId,
      code: String(record.code ?? '').trim(),
      name: String(record.name ?? '').trim(),
      value: blankToNull(String(record.value ?? '')),
      description: blankToNull(String(record.description ?? '')),
      isDefault: record.isDefault === true,
      order: typeof record.order === 'number'
        ? record.order
        : 0,
    }),
  }
}

/**
 * 字典的新建与编辑弹窗，两侧都有
 * 新建写在调用方这一侧，编码在平台与租户之间也不重；另一侧的字典只读
 */
export function useDictEditor(isPlatformCaller: () => boolean) {
  const open = ref(false)
  const mode = ref<EditorMode>('create')
  const editing = ref<DictRow | null>(null)
  const form = reactive<DictForm>(emptyDictForm())
  const submitting = ref(false)

  /** 这个字典是否属于调用方这一侧（只有本侧的字典与它的项能改、能删） */
  function isOwn(row: DictRow | null | undefined): boolean {
    return !!row && row.isPlatform === isPlatformCaller()
  }

  const isEdit = computed(() => mode.value === 'edit')

  /** 表单回到初始值，再盖上要预填的内容 */
  function reset(next: Partial<DictForm> = {}) {
    Object.assign(form, emptyDictForm(), next)
  }

  /** 打开空白的新建弹窗 */
  function startCreate() {
    mode.value = 'create'
    editing.value = null
    reset()
    open.value = true
  }

  /** 用这本字典填好表单，打开编辑弹窗 */
  function startEdit(row: DictRow) {
    mode.value = 'edit'
    editing.value = row
    reset({
      code: row.code,
      name: row.name,
      category: row.category ?? '',
      description: row.description ?? '',
      order: row.order,
      status: row.status,
    })
    open.value = true
  }

  /** 保存；失败原样抛出（弹窗保持打开），由页面提示 */
  async function submit(): Promise<void> {
    submitting.value = true
    try {
      const current = editing.value
      // 编辑改这一本（编码不能改）；新建落在调用方这一侧
      if (mode.value === 'edit' && current) {
        await dictsApi.update({
          id: current.id,
          name: form.name.trim(),
          category: blankToNull(form.category),
          description: blankToNull(form.description),
          order: form.order ?? 0,
          status: form.status,
        })
      }
      else {
        await dictsApi.create({
          code: form.code.trim(),
          name: form.name.trim(),
          category: blankToNull(form.category),
          description: blankToNull(form.description),
          order: form.order ?? 0,
        })
      }
      // 存成才关弹窗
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
    editing,
    form,
    submitting,
    isOwn,
    startCreate,
    startEdit,
    submit,
  }
}

/**
 * 字典项的新建与编辑弹窗，只对本侧字典；新建还要字典启用
 * 上级不能是自己或自己的下级；元数据是 JSON 文本，由后端校验
 */
export function useDictItemEditor() {
  const open = ref(false)
  const mode = ref<EditorMode>('create')
  const dictId = ref<string | null>(null)
  const editing = ref<DictItemRow | null>(null)
  /** 打开弹窗时的项树：上级下拉从它派生 */
  const nodes = ref<DictItemNode[]>([])
  const form = reactive<DictItemForm>(emptyItemForm())
  const submitting = ref(false)

  const isEdit = computed(() => mode.value === 'edit')
  const parentOptions = computed(() => dictItemParentOptions(nodes.value, editing.value?.id))

  /** 表单回到初始值，再盖上要预填的内容 */
  function reset(next: Partial<DictItemForm> = {}) {
    Object.assign(form, emptyItemForm(), next)
  }

  /** 在这本字典下新建项；tree 供上级下拉选用 */
  function startCreate(dict: DictRow, tree: DictItemNode[]) {
    mode.value = 'create'
    dictId.value = dict.id
    editing.value = null
    nodes.value = tree
    reset()
    open.value = true
  }

  /** 用这一项填好表单，打开编辑弹窗；tree 供上级下拉选用 */
  function startEdit(row: DictItemRow, tree: DictItemNode[]) {
    mode.value = 'edit'
    dictId.value = row.dictId
    editing.value = row
    nodes.value = tree
    reset({
      code: row.code,
      name: row.name,
      parentId: row.parentId ?? null,
      value: row.value ?? '',
      description: row.description ?? '',
      metadata: row.metadata ?? '',
      isDefault: row.isDefault,
      order: row.order,
      status: row.status,
    })
    open.value = true
  }

  /** 保存；失败原样抛出（弹窗保持打开），由页面提示 */
  async function submit(): Promise<void> {
    submitting.value = true
    try {
      const current = editing.value
      // 新建与编辑都要交的部分
      const common = {
        name: form.name.trim(),
        parentId: form.parentId || null,
        value: blankToNull(form.value),
        description: blankToNull(form.description),
        metadata: blankToNull(form.metadata),
        isDefault: form.isDefault,
        order: form.order ?? 0,
      }
      // 状态只在编辑时提交；所属字典与编码只在新建时定，之后不能改
      if (mode.value === 'edit' && current) {
        await dictItemsApi.update({ id: current.id, ...common, status: form.status })
      }
      else {
        await dictItemsApi.create({
          dictId: dictId.value ?? '',
          code: form.code.trim(),
          ...common,
        })
      }
      // 存成才关弹窗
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
    editing,
    form,
    parentOptions,
    submitting,
    startCreate,
    startEdit,
    submit,
  }
}
