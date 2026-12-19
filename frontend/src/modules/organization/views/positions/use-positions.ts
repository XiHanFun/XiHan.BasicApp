/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { exportCenter, positions as positionsApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

export type PositionRow = ResponseOf<'positions.list'>['items'][number]
export type PositionStatus = PositionRow['status']

/** 弹窗表单：新建与编辑共用（编码只在新建时可改；新建不收状态，状态只在编辑时改） */
export interface PositionForm {
  code: string
  name: string
  order: null | number
  description: string
  status: PositionStatus
}

export type PositionEditorMode = 'create' | 'edit'

/** 岗位弹窗提交前要校验的字段 */
export type PositionField = 'code' | 'name'

/**
 * 岗位弹窗的问题：名称必填，编码只在新建时填，字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param isEdit 是否编辑
 */
export function positionFormProblems(t: (key: string, values?: Record<string, unknown>) => string, form: PositionForm, isEdit: boolean): FieldProblems<PositionField> {
  const required = (field: string) => t('common.messages.field_required', { field })
  return {
    name: !form.name.trim() && required(t('organization.positions.fields.name')),
    code: !isEdit && !form.code.trim() && required(t('organization.positions.fields.code')),
  }
}

/** 去掉首尾空白，空的写 null */
function blankToNull(value: string): null | string {
  return value.trim() === ''
    ? null
    : value.trim()
}

/** 新建时的初值 */
function emptyForm(): PositionForm {
  return {
    code: '',
    name: '',
    order: 0,
    description: '',
    status: 'Active',
  }
}

/** 岗位列表的筛选登记 */
const POSITION_QUERY: PageQueryMapping = {
  filters: { status: 'eq' },
}

/**
 * SchemaPage 的资源：分页、删除、启停与导入新建
 * 关键字匹配编码与名称；可排序列是编码、名称、排序与创建时间
 */
export function positionsResource(): SchemaResource<PositionRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await positionsApi.list(toPageRequest(params, POSITION_QUERY)),
      params,
    ),
    export: exportCenter('positions.list', POSITION_QUERY),
    remove: async id => throwOnFailed(await positionsApi.delete({
      ids: [
        String(id),
      ],
    })),
    // 更新是整体替换：先取当前值再只改状态
    updateStatus: async (id, enabled) => {
      const row = await positionsApi.get({
        id: String(id),
      })
      return positionsApi.update({
        id: row.id,
        name: row.name,
        order: row.order,
        description: row.description ?? null,
        status: enabled ? 'Active' : 'Disabled',
      })
    },
    // 导入：importable 字段组装的记录 → 新建请求（缺省值在此兜底；新建的岗位一律启用）
    create: record => positionsApi.create({
      code: String(record.code ?? '').trim(),
      name: String(record.name ?? '').trim(),
      order: typeof record.order === 'number'
        ? record.order
        : 0,
      description: blankToNull(String(record.description ?? '')),
    }),
  }
}

/**
 * 岗位页的编辑弹窗：新建、编辑；保存被拒时抛出，由页面提示
 */
export function usePositionEditor() {
  const open = ref(false)
  const mode = ref<PositionEditorMode>('create')
  const editing = ref<PositionRow | null>(null)
  const form = reactive<PositionForm>(emptyForm())
  const submitting = ref(false)

  const isEdit = computed(() => mode.value === 'edit')

  /** 重置表单，给了值的字段按给的填 */
  function reset(next: Partial<PositionForm> = {}) {
    Object.assign(form, emptyForm(), next)
  }

  /** 打开新建弹窗 */
  function startCreate() {
    mode.value = 'create'
    editing.value = null
    reset()
    open.value = true
  }

  /** 列表行就是完整的岗位（含说明），不必再取详情 */
  function startEdit(row: PositionRow) {
    mode.value = 'edit'
    editing.value = row
    reset({
      code: row.code,
      name: row.name,
      order: row.order,
      description: row.description ?? '',
      status: row.status,
    })
    open.value = true
  }

  /** 保存成功关掉弹窗并返回 true；被拒时抛出，弹窗保持打开 */
  async function submit(): Promise<boolean> {
    submitting.value = true
    try {
      const current = editing.value
      // 编辑不带编码（建好不改），新建不带状态（一律启用）
      if (mode.value === 'edit' && current) {
        await positionsApi.update({
          id: current.id,
          name: form.name.trim(),
          order: form.order ?? 0,
          description: blankToNull(form.description),
          status: form.status,
        })
      }
      else {
        await positionsApi.create({
          code: form.code.trim(),
          name: form.name.trim(),
          order: form.order ?? 0,
          description: blankToNull(form.description),
        })
      }
      // 走到这里才是保存成功；失败直接抛出，弹窗不关
      open.value = false
      return true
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
    startCreate,
    startEdit,
    submit,
  }
}
