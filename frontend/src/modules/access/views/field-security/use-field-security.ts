/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { NOT_SUPPORT_MEMBER_FILTER, sideUserFilters } from '~/constants'
import { departments as departmentsApi, exportCenter, fieldSecurity as fieldSecurityApi, roles as rolesApi, toPageRequest, toSchemaPageResult, users as usersApi } from '~/contracts'
import { throwOnFailed } from '~/request'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type FieldRuleRow = ResponseOf<'field-security.list'>['items'][number]
export type FieldSecurityEntity = ResponseOf<'field-security.entities'>['items'][number]
export type FieldMaskStrategy = FieldRuleRow['strategy']
export type FieldTargetKind = FieldRuleRow['targetKind']
export type FieldRuleStatus = FieldRuleRow['status']
type DepartmentNode = ResponseOf<'departments.tree'>['items'][number]

export const FIELD_MASK_STRATEGIES: readonly FieldMaskStrategy[] = [
  'None',
  'Hidden',
  'FullMask',
  'PartialMask',
  'Hash',
  'Redact',
]
export const FIELD_TARGET_KINDS: readonly FieldTargetKind[] = ['Role', 'User', 'Department']

/** 部分脱敏保留位数上限，与后端一致 */
export const MAX_MASK_KEEP = 32

/** 组合框候选：value 一律是字符串 */
export interface TargetOption {
  value: string
  label: string
  description?: string
}

/** 弹窗表单（新建与编辑共用；缺省隐藏、前 3 后 4） */
export interface FieldRuleForm {
  targetKind: FieldTargetKind
  targetId: string
  entity: string
  field: string
  strategy: FieldMaskStrategy
  keepHead: number
  keepTail: number
  replacement: string
  isEditable: boolean
  status: FieldRuleStatus
  remark: string
}

/** 新建时的缺省值 */
function emptyForm(): FieldRuleForm {
  return {
    targetKind: 'Role',
    targetId: '',
    entity: '',
    field: '',
    strategy: 'Hidden',
    keepHead: 3,
    keepTail: 4,
    replacement: '',
    isEditable: false,
    status: 'Active',
    remark: '',
  }
}

/** 提交前要校验的字段 */
export type FieldRuleField = 'entity' | 'field' | 'keepTail' | 'replacement' | 'targetId'

/**
 * 字段规则表单的全部问题，字段名 → 文案
 * 部分脱敏前后都不保留挂在保留后几位上；显示文字只有替换文字要填
 */
export function fieldRuleProblems(t: Translate, form: FieldRuleForm): FieldProblems<FieldRuleField> {
  return {
    targetId: !form.targetId && t('access.field_security.msg_target_required'),
    entity: !form.entity && t('access.field_security.msg_entity_required'),
    field: !form.field && t('access.field_security.msg_field_required'),
    keepTail: form.strategy === 'PartialMask' && form.keepHead + form.keepTail === 0 && t('access.field_security.msg_keep_zero'),
    replacement: form.strategy === 'Redact' && !form.replacement.trim() && t('access.field_security.msg_replacement_required'),
  }
}

/** 只提交当前读取方式用得到的参数；明文规则一律只读 */
export function toDefinition(form: FieldRuleForm): Omit<RequestOf<'field-security.create'>, 'status'> {
  const partial = form.strategy === 'PartialMask'
  return {
    targetKind: form.targetKind,
    targetId: form.targetId,
    entity: form.entity,
    field: form.field,
    strategy: form.strategy,
    keepHead: partial ? form.keepHead : null,
    keepTail: partial ? form.keepTail : null,
    replacement: form.strategy === 'Redact'
      ? (form.replacement.trim() || null)
      : null,
    isEditable: form.strategy !== 'None' && form.isEditable,
    remark: form.remark.trim() || null,
  }
}

/** 一条规则的整体修改请求：启停也走它（后端是整体覆盖） */
function updateRequest(row: FieldRuleRow, status: FieldRuleStatus): RequestOf<'field-security.update'> {
  return {
    id: row.id,
    targetKind: row.targetKind,
    targetId: row.targetId,
    entity: row.entity,
    field: row.field,
    strategy: row.strategy,
    keepHead: row.keepHead,
    keepTail: row.keepTail,
    replacement: row.replacement,
    isEditable: row.isEditable,
    status,
    remark: row.remark,
  }
}

/** 字段安全规则列表的筛选登记 */
const FIELD_RULE_QUERY: PageQueryMapping = {
  multiples: [
    'entity',
    'targetKind',
    'strategy',
    'status',
  ],
}

/**
 * 字段安全规则的 SchemaPage 资源
 * 作用侧为当前租户或平台；关键字匹配字段名与备注
 */
export function fieldSecurityResource(): SchemaResource<FieldRuleRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await fieldSecurityApi.list(toPageRequest(params, FIELD_RULE_QUERY)),
      params,
    ),
    export: exportCenter('field-security.list', FIELD_RULE_QUERY),
    remove: async id => throwOnFailed(await fieldSecurityApi.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => {
      const row = await fieldSecurityApi.get({
        id: String(id),
      })
      return fieldSecurityApi.update(updateRequest(row, enabled ? 'Active' : 'Disabled'))
    },
  }
}

/** 部门树展平成目标候选；停用的部门不能做目标，不列出（下级照常列） */
export function flattenDepartments(nodes: readonly DepartmentNode[], path: string[] = []): TargetOption[] {
  return nodes.flatMap((node) => {
    const trail = [...path, node.department.name]
    const self = node.department.status === 'Active'
      ? [
          {
            value: node.department.id,
            label: node.department.name,
            description: trail.join(' / '),
          },
        ]
      : []
    return [
      ...self,
      ...flattenDepartments(node.children, trail),
    ]
  })
}

/** 消息树拍平成键（只要文本叶子），给字段显示名的兜底查找用 */
export function messageKeys(messages: unknown, prefix = ''): string[] {
  if (!messages || typeof messages !== 'object')
    return []
  return Object.entries(messages as Record<string, unknown>).flatMap(([key, value]) => {
    const path = prefix
      ? `${prefix}.${key}`
      : key
    return typeof value === 'string'
      ? [path]
      : messageKeys(value, path)
  })
}

/** 通用字段词表的文案键前缀（创建时间、备注、排序这类各页共有的字段） */
export const COMMON_FIELD_PREFIX = 'access.field_security.common_fields.'

/** 字段名 → 文案键的下划线写法，如 createdAt → created_at */
function snakeOf(name: string): string {
  return name.replace(/[A-Z]/g, letter => `_${letter.toLowerCase()}`)
}

/**
 * 字段显示名的文案键：登记的键 → 实体所在页面的同名键 → 通用字段词表，都没有为 null
 * 页面按实体的文案键认：几个页面共用的列名登记在公用的前缀下，按字段的键认不出是哪一页
 * 后端集成测试 FieldSecurityTitlesTests 按同一规则核对每个字段都有译名，改这里时一起改
 */
export function fieldTitleKey(field: { titleKey: string, name: string }, entityTitleKey: string, keys: readonly string[]): string | null {
  const known = new Set(keys)
  if (known.has(field.titleKey))
    return field.titleKey
  const snake = snakeOf(field.name)
  // 实体所在页面的文案里找：键的前两段相同，末段是字段名或带列、详情、表单前缀的
  const namespace = `${entityTitleKey.split('.').slice(0, 2).join('.')}.`
  const tails = new Set([
    snake,
    `col_${snake}`,
    `detail_${snake}`,
    `form_${snake}`,
  ])
  const sibling = keys.find(key => key.startsWith(namespace) && tails.has(key.slice(key.lastIndexOf('.') + 1)))
  if (sibling)
    return sibling
  // 各页共有的字段用通用词表兜底
  const common = `${COMMON_FIELD_PREFIX}${snake}`
  return known.has(common)
    ? common
    : null
}

/** 实体目录：实体、字段下拉的唯一来源，页面打开时取一次 */
export function useFieldSecurityEntities() {
  const entities = ref<FieldSecurityEntity[]>([])
  const loading = ref(false)

  /** 取实体目录；失败抛给页面提示 */
  async function load() {
    loading.value = true
    try {
      entities.value = [
        ...(await fieldSecurityApi.entities({})).items,
      ]
    }
    finally {
      loading.value = false
    }
  }

  /** 按编码找实体；目录还没取到或没有这个实体为 undefined */
  function find(code: string): FieldSecurityEntity | undefined {
    return entities.value.find(entity => entity.code === code)
  }

  return { entities, loading, load, find }
}

/** 字段规则的编辑弹窗：目标按类型远程检索（用户只列本侧账号），实体与字段从目录选 */
export function useFieldRuleEditor(findEntity: (code: string) => FieldSecurityEntity | undefined, isPlatformCaller: () => boolean) {
  const open = ref(false)
  const editing = ref<FieldRuleRow | null>(null)
  const form = reactive<FieldRuleForm>(emptyForm())
  const submitting = ref(false)
  const targetOptions = ref<TargetOption[]>([])
  const targetLoading = ref(false)
  let targetSeq = 0

  const isEdit = computed(() => editing.value !== null)
  const currentEntity = computed(() => findEntity(form.entity))
  const currentField = computed(() => currentEntity.value?.fields.find(field => field.name === form.field))
  const isMasked = computed(() => form.strategy !== 'None')

  /** 当前字段能用的读取方式：非文本只能明文或隐藏；不可空的不能隐藏 */
  function strategyAllowed(strategy: FieldMaskStrategy): boolean {
    const field = currentField.value
    // 还没选字段，先都放开
    if (!field)
      return true
    if (!field.isText && strategy !== 'None' && strategy !== 'Hidden')
      return false
    return field.isNullable || strategy !== 'Hidden'
  }

  /** 表单回到缺省值，再盖上给出的部分 */
  function reset(next: Partial<FieldRuleForm> = {}) {
    Object.assign(form, emptyForm(), next)
  }

  /** 只认最后一次检索的结果，免得慢请求把新结果盖掉 */
  async function searchTargets(keyword: string) {
    const seq = ++targetSeq
    targetLoading.value = true
    try {
      const kw = keyword.trim() || null
      let next: TargetOption[]
      switch (form.targetKind) {
        case 'User': {
          const result = await usersApi.list({
            page: { index: 1, size: 50 },
            filters: [
              ...sideUserFilters(isPlatformCaller()),
              NOT_SUPPORT_MEMBER_FILTER,
            ],
            sorts: [],
            keyword: kw,
          })
          next = result.items.map(user => ({ value: user.id, label: user.displayName, description: `@${user.userName}` }))
          break
        }
        // 取整棵部门树，在本地按名称与所在路径筛
        case 'Department': {
          const tree = await departmentsApi.tree({})
          const all = flattenDepartments(tree.items)
          next = kw
            ? all.filter(option => option.label.toLowerCase().includes(kw.toLowerCase()) || option.description?.toLowerCase().includes(kw.toLowerCase()))
            : all
          break
        }
        default: {
          const result = await rolesApi.list({
            page: { index: 1, size: 50 },
            filters: [
              { field: 'status', operator: 'eq', value: 'Active' },
            ],
            sorts: [],
            keyword: kw,
          })
          next = result.items.map(role => ({ value: role.id, label: role.name, description: role.code }))
          break
        }
      }
      // 期间又检索过或换了目标类型，迟到的结果丢掉
      if (seq === targetSeq)
        targetOptions.value = next
    }
    finally {
      if (seq === targetSeq)
        targetLoading.value = false
    }
  }

  /** 打开新建弹窗，并取第一批目标候选 */
  function startCreate() {
    editing.value = null
    reset()
    targetOptions.value = []
    open.value = true
    return searchTargets('')
  }

  /** 打开编辑弹窗，回填这条规则 */
  function startEdit(row: FieldRuleRow) {
    editing.value = row
    reset({
      targetKind: row.targetKind,
      targetId: row.targetId,
      entity: row.entity,
      field: row.field,
      strategy: row.strategy,
      keepHead: row.keepHead ?? 3,
      keepTail: row.keepTail ?? 4,
      replacement: row.replacement ?? '',
      isEditable: row.isEditable,
      status: row.status,
      remark: row.remark ?? '',
    })
    // 先放入当前目标一条：远程候选还没回来时输入框也念得出它的名字
    targetOptions.value = [
      { value: row.targetId, label: row.targetName ?? row.targetId },
    ]
    open.value = true
  }

  /**
   * 换目标类型：已选的目标作废，按新类型重取候选
   * 联动只响应用户操作：打开编辑时整体回填表单，不能被联动清掉目标与字段
   */
  function changeTargetKind(kind: FieldTargetKind) {
    if (kind === form.targetKind)
      return
    form.targetKind = kind
    form.targetId = ''
    targetOptions.value = []
    void searchTargets('')
  }

  /** 换实体：已选的字段不属于新实体，清掉重选 */
  function changeEntity(code: string) {
    if (code === form.entity)
      return
    form.entity = code
    form.field = ''
  }

  /** 选中的字段不再适用当前读取方式时，退回隐藏或明文 */
  function changeField(name: string) {
    form.field = name
    if (!strategyAllowed(form.strategy)) {
      changeStrategy(strategyAllowed('Hidden')
        ? 'Hidden'
        : 'None')
    }
  }

  /** 明文规则只能是只读，否则什么都没限制 */
  function changeStrategy(strategy: FieldMaskStrategy) {
    form.strategy = strategy
    if (strategy === 'None')
      form.isEditable = false
  }

  /** 保存成功即关闭弹窗；失败原样抛出，由调用处提示 */
  async function submit(): Promise<void> {
    submitting.value = true
    try {
      const current = editing.value
      if (current) {
        await fieldSecurityApi.update({
          id: current.id,
          ...toDefinition(form),
          status: form.status,
        })
      }
      else {
        await fieldSecurityApi.create({
          ...toDefinition(form),
          status: form.status,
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
    isEdit,
    editing,
    form,
    submitting,
    targetOptions,
    targetLoading,
    currentEntity,
    currentField,
    isMasked,
    strategyAllowed,
    searchTargets,
    startCreate,
    startEdit,
    changeTargetKind,
    changeEntity,
    changeField,
    changeStrategy,
    submit,
  }
}
