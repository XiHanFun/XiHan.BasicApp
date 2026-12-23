/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, ResponseOf } from '~/contracts'
import { computed, reactive, ref, watch } from 'vue'
import { exportCenter, numberingRules as rulesApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { blankToNull } from '~/utils'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type RuleRow = ResponseOf<'numbering-rules.list'>['items'][number]
export type AllocationRow = ResponseOf<'numbering-rules.allocations'>['items'][number]
export type DateFormat = RuleRow['dateFormat']
export type ResetCycle = RuleRow['resetCycle']
export type AllocationMode = RuleRow['allocationMode']
export type RuleStatus = RuleRow['status']

export const DATE_FORMATS: readonly DateFormat[] = [
  'None',
  'Yyyy',
  'YyyyMM',
  'YyyyMMdd',
  'YyMM',
  'YyMMdd',
  'MMdd',
]
export const RESET_CYCLES: readonly ResetCycle[] = ['Never', 'Daily', 'Monthly', 'Yearly']
export const ALLOCATION_MODES: readonly AllocationMode[] = ['Strict', 'Segment']

/** 缺省号段大小（后端 SysNumberingRule.DefaultSegmentSize） */
export const DEFAULT_SEGMENT_SIZE = 100

/** 一次预览最多拼多少个号（后端 NumberingFormatter.MaxPreview） */
export const PREVIEW_MAX_COUNT = 50

/** 流水值：1 到 18 位、不以 0 开头的正整数（后端 NumberingPatterns.SequenceValue） */
const SEQUENCE_VALUE = /^[1-9]\d{0,17}$/

/** 日期格式在编号里的样子（`None` 不输出日期段，由页面给文案） */
export function datePattern(format: DateFormat): string {
  switch (format) {
    case 'Yyyy': return 'yyyy'
    case 'YyyyMM': return 'yyyyMM'
    case 'YyyyMMdd': return 'yyyyMMdd'
    case 'YyMM': return 'yyMM'
    case 'YyMMdd': return 'yyMMdd'
    case 'MMdd': return 'MMdd'
    default: return ''
  }
}

/** 弹窗表单：新建与编辑共用一份（编码只在新建时可改；发过号后格式冻结） */
export interface RuleForm {
  code: string
  name: string
  prefix: string
  separator: string
  dateFormat: DateFormat
  /** 数字框清空时为 null，提交按缺省 4 位 */
  serialLength: null | number
  resetCycle: ResetCycle
  timeZoneId: string
  allocationMode: AllocationMode
  /** 数字框清空时为 null，提交按缺省大小 */
  segmentSize: null | number
  allowTenantUse: boolean
  /** 数字框清空时为 null，提交按 0 */
  order: null | number
  description: string
  status: RuleStatus
}

export interface ResetForm {
  nextValue: string
  reason: string
  confirmCode: string
}

export type EditorMode = 'create' | 'edit'

/** 新建规则的初始值，导入时缺的字段也取自这里 */
function emptyRuleForm(): RuleForm {
  return {
    code: '',
    name: '',
    prefix: '',
    separator: '-',
    dateFormat: 'YyyyMMdd',
    serialLength: 4,
    resetCycle: 'Daily',
    timeZoneId: 'UTC',
    allocationMode: 'Strict',
    segmentSize: DEFAULT_SEGMENT_SIZE,
    allowTenantUse: false,
    order: 0,
    description: '',
    status: 'Active',
  }
}

/** 规则表单提交前要校验的字段 */
export type RuleField = 'code' | 'name'

/**
 * 规则表单的全部问题（提交前校验必填），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param mode 弹窗模式：编码只在新建时要填
 */
export function ruleProblems(t: Translate, form: RuleForm, mode: EditorMode): FieldProblems<RuleField> {
  return {
    code: mode === 'create' && !form.code.trim() && t('common.messages.field_required', {
      field: t('settings.numbering_rules.fields.code'),
    }),
    name: !form.name.trim() && t('common.messages.field_required', {
      field: t('settings.numbering_rules.fields.name'),
    }),
  }
}

/**
 * 安全重置表单的全部问题（必填、流水值的写法），字段名 → 文案
 * 值是否大于已发出的最大值与确认码是否对得上由后端判定
 * @param t 翻译
 * @param form 表单
 * @param needsConfirm 是否要回填规则编码（平台规则）
 */
export function resetProblems(t: Translate, form: ResetForm, needsConfirm: boolean): FieldProblems<keyof ResetForm> {
  return {
    nextValue: form.nextValue.trim()
      ? !SEQUENCE_VALUE.test(form.nextValue.trim()) && t('settings.numbering_rules.next_value_invalid')
      : t('common.messages.field_required', {
          field: t('settings.numbering_rules.next_value'),
        }),
    reason: !form.reason.trim() && t('common.messages.field_required', {
      field: t('settings.numbering_rules.reset_reason'),
    }),
    confirmCode: needsConfirm && !form.confirmCode.trim() && t('common.messages.field_required', {
      field: t('settings.numbering_rules.fields.code'),
    }),
  }
}

/** 规则的格式部分（预览与更新都要整组带上） */
function formatOf(form: Pick<RuleForm, 'dateFormat' | 'prefix' | 'resetCycle' | 'separator' | 'serialLength' | 'timeZoneId'>) {
  return {
    prefix: blankToNull(form.prefix),
    separator: form.separator,
    dateFormat: form.dateFormat,
    serialLength: form.serialLength ?? 4,
    resetCycle: form.resetCycle,
    timeZoneId: form.timeZoneId.trim() || 'UTC',
  }
}

/** 编号规则列表的筛选登记 */
const NUMBERING_RULE_QUERY: PageQueryMapping = {
  filters: { owner: 'eq', status: 'eq' },
  multiples: ['resetCycle'],
}

/**
 * SchemaPage 的资源：分页、删除、启停与导入新建
 * 平台列平台规则，租户列自己的与供租户使用的平台规则；关键字匹配编码与名称
 */
export function numberingRulesResource(): SchemaResource<RuleRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await rulesApi.list(toPageRequest(params, NUMBERING_RULE_QUERY)),
      params,
    ),
    export: exportCenter('numbering-rules.list', NUMBERING_RULE_QUERY),
    // 发过号的与另一侧的规则由后端逐项拒绝
    remove: async id => throwOnFailed(await rulesApi.delete({
      ids: [
        String(id),
      ],
    })),
    // 更新是整体覆盖：先取当前值再只改状态（格式原样带回，发过号的规则不会被判成改格式）
    updateStatus: async (id, enabled) => {
      const row = await rulesApi.get({
        id: String(id),
      })
      return rulesApi.update({
        id: row.id,
        name: row.name,
        prefix: row.prefix,
        separator: row.separator,
        dateFormat: row.dateFormat,
        serialLength: row.serialLength,
        resetCycle: row.resetCycle,
        timeZoneId: row.timeZoneId,
        allocationMode: row.allocationMode,
        segmentSize: row.segmentSize,
        allowTenantUse: row.allowTenantUse,
        order: row.order,
        description: row.description,
        status: enabled ? 'Active' : 'Disabled',
      })
    },
    // 导入：importable 字段组装的记录 → 新建请求（缺省值与新建弹窗相同；导入的规则不供租户使用）
    create: (record) => {
      const defaults = emptyRuleForm()
      return rulesApi.create({
        code: String(record.code ?? '').trim(),
        name: String(record.name ?? '').trim(),
        prefix: blankToNull(String(record.prefix ?? '')),
        separator: typeof record.separator === 'string'
          ? record.separator
          : defaults.separator,
        dateFormat: (record.dateFormat as DateFormat | undefined) ?? defaults.dateFormat,
        serialLength: typeof record.serialLength === 'number'
          ? record.serialLength
          : 4,
        resetCycle: (record.resetCycle as ResetCycle | undefined) ?? defaults.resetCycle,
        timeZoneId: String(record.timeZoneId ?? '').trim() || defaults.timeZoneId,
        allowTenantUse: false,
        order: typeof record.order === 'number'
          ? record.order
          : 0,
        description: blankToNull(String(record.description ?? '')),
      })
    },
  }
}

/**
 * 规则的新建与编辑弹窗，两侧都有，可按表单格式预览一个号（不发号）
 * 发过号后格式冻结，只能改名称、说明、状态与是否供租户使用
 * 新建写在调用方这一侧，另一侧的规则只读；只有平台规则能供租户使用
 */
export function useNumberingRuleEditor(isPlatformCaller: () => boolean) {
  const open = ref(false)
  const mode = ref<EditorMode>('create')
  const editing = ref<RuleRow | null>(null)
  const form = reactive<RuleForm>(emptyRuleForm())
  const submitting = ref(false)
  const previewNumber = ref('')
  const previewing = ref(false)

  /** 这条规则是否属于调用方这一侧（只有本侧的能改、能删、能重置） */
  function isOwn(row: RuleRow): boolean {
    return row.isPlatform === isPlatformCaller()
  }

  const isEdit = computed(() => mode.value === 'edit')
  /** 发过号即格式冻结：前缀、分隔符、日期格式、流水位数、重置周期与时区不能再改 */
  const formatFrozen = computed(() => isEdit.value && (editing.value?.hasAllocated ?? false))

  /** 表单回到初始值再盖上要预填的内容，上次试出的号一并清掉 */
  function reset(next: Partial<RuleForm> = {}) {
    Object.assign(form, emptyRuleForm(), next)
    previewNumber.value = ''
  }

  /** 打开空白的新建弹窗 */
  function startCreate() {
    mode.value = 'create'
    editing.value = null
    reset()
    open.value = true
  }

  /** 用这条规则填好表单，打开编辑弹窗 */
  function startEdit(row: RuleRow) {
    mode.value = 'edit'
    editing.value = row
    reset({
      code: row.code,
      name: row.name,
      prefix: row.prefix ?? '',
      separator: row.separator,
      dateFormat: row.dateFormat,
      serialLength: row.serialLength,
      resetCycle: row.resetCycle,
      timeZoneId: row.timeZoneId,
      allocationMode: row.allocationMode,
      segmentSize: row.segmentSize,
      allowTenantUse: row.allowTenantUse,
      order: row.order,
      description: row.description ?? '',
      status: row.status,
    })
    open.value = true
  }

  /** 按表单里的格式拼出第一个号（不发号）；请求失败原样抛出，由页面提示 */
  async function runPreview(): Promise<void> {
    // 上一次还没回来，不重复请求
    if (previewing.value)
      return
    previewing.value = true
    try {
      const result = await rulesApi.preview({
        ...formatOf(form),
        startValue: '1',
        count: 1,
      })
      previewNumber.value = result.numbers[0] ?? ''
    }
    finally {
      previewing.value = false
    }
  }

  /** 保存；失败原样抛出（弹窗保持打开），由页面提示 */
  async function submit(): Promise<void> {
    submitting.value = true
    try {
      const current = editing.value
      const common = {
        name: form.name.trim(),
        ...formatOf(form),
        allocationMode: form.allocationMode,
        segmentSize: form.segmentSize ?? DEFAULT_SEGMENT_SIZE,
        // 只有平台规则能供租户使用
        allowTenantUse: isPlatformCaller() && form.allowTenantUse,
        order: form.order ?? 0,
        description: blankToNull(form.description),
      }
      // 状态只在编辑时提交；编码只在新建时定，之后不能改
      if (mode.value === 'edit' && current) {
        await rulesApi.update({ id: current.id, ...common, status: form.status })
      }
      else {
        await rulesApi.create({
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
    formatFrozen,
    submitting,
    previewNumber,
    previewing,
    isOwn,
    startCreate,
    startEdit,
    runPreview,
    submit,
  }
}

/**
 * 安全重置弹窗，缺省预填当前流水 + 1
 * 下一个值须在位数范围内且大于本周期已发出的最大值；平台规则要回填编码确认，理由必填
 * 18 位流水按字符串传输以免精度丢失
 */
export function useNumberingReset() {
  const open = ref(false)
  const target = ref<RuleRow | null>(null)
  const form = reactive<ResetForm>({ nextValue: '', reason: '', confirmCode: '' })
  const submitting = ref(false)

  /** 平台规则的重置要回填规则编码 */
  const needsConfirm = computed(() => target.value?.isPlatform ?? false)

  /** 对这条规则打开重置弹窗，理由与确认码清空 */
  function start(row: RuleRow) {
    target.value = row
    Object.assign(form, {
      // 流水最多 18 位，超出 number 的精度，用 BigInt 加一
      nextValue: (BigInt(row.currentValue) + 1n).toString(),
      reason: '',
      confirmCode: '',
    })
    open.value = true
  }

  /** 重置；失败原样抛出（弹窗保持打开），由页面提示 */
  async function submit(): Promise<void> {
    const current = target.value
    // 没有目标规则，不提交
    if (!current)
      return
    submitting.value = true
    try {
      await rulesApi.reset({
        id: current.id,
        nextValue: form.nextValue.trim(),
        reason: form.reason.trim(),
        // 租户自己的规则不用确认，不带确认码
        confirmCode: needsConfirm.value
          ? blankToNull(form.confirmCode)
          : null,
      })
      // 重置成功才关弹窗
      open.value = false
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    target,
    form,
    needsConfirm,
    submitting,
    start,
    submit,
  }
}

export type PreviewMode = 'batch' | 'single'

/** 预览结果的公共信息：周期键、日期段与示例流水区间 */
export interface PreviewMetadata {
  periodKey: string
  dateText: null | string
  startValue: string
  endValue: string
}

/** 预览执行的结果：完成、条件没过本地校验（不发请求），或期间换了规则（旧响应作废） */
export type PreviewOutcome = 'done' | 'invalid' | 'stale'

/** 预览条件里要校验的字段 */
export type PreviewField = 'count' | 'startValue'

/** 批量个数：1 到 PREVIEW_MAX_COUNT 的整数 */
function isPreviewCount(count: null | number): count is number {
  return count !== null && Number.isInteger(count) && count >= 1 && count <= PREVIEW_MAX_COUNT
}

/**
 * 预览条件的全部问题（执行前校验），字段名 → 文案
 * @param t 翻译
 * @param input 预览方式、起始流水与批量个数
 * @param input.mode 预览方式：单个预览不看个数
 * @param input.startValue 起始流水
 * @param input.count 批量个数
 */
export function previewProblems(t: Translate, input: { mode: PreviewMode, startValue: string, count: null | number }): FieldProblems<PreviewField> {
  return {
    startValue: !SEQUENCE_VALUE.test(input.startValue.trim()) && t('settings.numbering_rules.preview_invalid_start'),
    count: input.mode === 'batch' && !isPreviewCount(input.count) && t('settings.numbering_rules.preview_invalid_count', { max: PREVIEW_MAX_COUNT }),
  }
}

/**
 * 规则预览面板：按已保存的格式拼单个或一批（1 到 50 个）号，不消耗流水
 * 条件一变就清掉旧结果；版本号隔离快速切换规则时的旧响应
 */
export function useNumberingPreview() {
  /** 批量模式缺省展示十个连续编号 */
  const DEFAULT_BATCH_COUNT = 10
  const rule = ref<RuleRow | null>(null)
  const mode = ref<PreviewMode>('single')
  const startValue = ref('1')
  const count = ref<null | number>(DEFAULT_BATCH_COUNT)
  const loading = ref(false)
  const numbers = ref<string[]>([])
  const metadata = ref<PreviewMetadata | null>(null)
  /** 请求的版本号：换规则、重新执行或卸载都加一，回来的响应版本对不上即作废 */
  let version = 0

  const rows = computed(() => numbers.value.map((number, index) => ({ sequence: index + 1, number })))

  /** 清掉上次的预览结果 */
  function clear() {
    numbers.value = []
    metadata.value = null
  }

  // 输入变化后旧结果已不再对应当前条件，立即清空可避免误读
  watch([mode, startValue, count], clear)

  /** 换一条规则：在途请求作废，预览条件回到缺省、旧结果清空 */
  function load(row: null | RuleRow) {
    version++
    rule.value = row
    mode.value = 'single'
    startValue.value = '1'
    count.value = DEFAULT_BATCH_COUNT
    loading.value = false
    clear()
  }

  /** 执行预览；面板先按 previewProblems 把问题报在字段下方，这里只挡住没过校验的条件；请求失败原样抛出，由面板提示 */
  async function execute(): Promise<PreviewOutcome> {
    const current = rule.value
    // 没有规则或正在执行，这次不算数
    if (!current || loading.value)
      return 'stale'
    const start = startValue.value.trim()
    // 单个预览不看批量个数
    const size = mode.value === 'single'
      ? 1
      : count.value
    if (!SEQUENCE_VALUE.test(start) || !isPreviewCount(size))
      return 'invalid'

    // 记下这次的版本，响应回来时据此判断还算不算数
    const ticket = ++version
    loading.value = true
    clear()
    try {
      const result = await rulesApi.preview({
        prefix: current.prefix?.trim() || null,
        separator: current.separator,
        dateFormat: current.dateFormat,
        serialLength: current.serialLength,
        resetCycle: current.resetCycle,
        timeZoneId: current.timeZoneId,
        startValue: start,
        count: size,
      })
      // 期间换了规则或关了面板，结果作废
      if (ticket !== version)
        return 'stale'
      numbers.value = result.numbers
      metadata.value = {
        periodKey: result.periodKey,
        dateText: result.dateText ?? null,
        startValue: start,
        // 区间终点 = 起点 + 个数 - 1，同样用 BigInt 免得丢精度
        endValue: (BigInt(start) + BigInt(size - 1)).toString(),
      }
      return 'done'
    }
    finally {
      if (ticket === version)
        loading.value = false
    }
  }

  /** 面板卸载：作废在途请求 */
  function dispose() {
    version++
  }

  return {
    rule,
    mode,
    startValue,
    count,
    loading,
    rows,
    metadata,
    load,
    execute,
    dispose,
  }
}

/**
 * 发号记录抽屉：按规则远程分页，记录只读
 * 关键字匹配幂等键、业务类型与业务单据；租户在供租户使用的平台规则下只看到自己发起的
 * 版本号隔离快速切换规则时的旧响应
 */
export function useNumberingAllocations(pageSize = 10) {
  const rule = ref<RuleRow | null>(null)
  const keyword = ref('')
  const page = ref(1)
  const total = ref(0)
  const items = ref<AllocationRow[]>([])
  const loading = ref(false)
  /** 请求的版本号：换规则、翻页、搜索或卸载都加一，回来的响应版本对不上即作废 */
  let version = 0

  /** 取当前页；请求失败原样抛出（被更新的请求取代时不抛），由抽屉提示 */
  async function load(): Promise<void> {
    const current = rule.value
    // 还没选规则，没有可取的
    if (!current)
      return
    const ticket = ++version
    loading.value = true
    try {
      const result = await rulesApi.allocations({
        id: current.id,
        page: { index: page.value, size: pageSize },
        keyword: keyword.value.trim() || null,
      })
      // 后面又发了新请求，这份旧的不写入
      if (ticket !== version)
        return
      items.value = result.items
      total.value = Number(result.total)
    }
    catch (error) {
      // 过期请求的失败不打扰用户
      if (ticket === version)
        throw error
    }
    finally {
      if (ticket === version)
        loading.value = false
    }
  }

  /** 换一条规则：清空关键词与旧记录，从第一页取 */
  function open(row: RuleRow): Promise<void> {
    rule.value = row
    keyword.value = ''
    page.value = 1
    items.value = []
    total.value = 0
    return load()
  }

  /** 换了关键词，从第一页重新取 */
  function search(): Promise<void> {
    page.value = 1
    return load()
  }

  /** 翻到指定页 */
  function changePage(next: number): Promise<void> {
    page.value = next
    return load()
  }

  /** 抽屉卸载：作废在途请求 */
  function dispose() {
    version++
  }

  return {
    rule,
    keyword,
    page,
    pageSize,
    total,
    items,
    loading,
    open,
    search,
    changePage,
    load,
    dispose,
  }
}
