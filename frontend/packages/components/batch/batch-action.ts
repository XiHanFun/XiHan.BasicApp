/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ActionSchema, SchemaPageInstance } from '../schema/types'
import { computed, reactive, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { toast } from '~/composables'

/** 一次最多提交的条数，与后端批量请求的上限一致 */
export const BATCH_LIMIT = 100

/** 批量操作的一条失败 */
export interface BatchFailure {
  id: string
  code: string
  message: string
}

/** 批量操作的结果，与后端 BatchResult 同形 */
export interface BatchOutcome {
  succeeded: readonly string[]
  failed: readonly BatchFailure[]
}

/** 确认框里要填的原因 */
export interface BatchActionReason {
  /** 字段名 */
  label: string
  /** 字段名后面问号里的说明 */
  help?: string
  /** 是否必填 */
  required?: boolean
  /** 长度上限 */
  maxLength?: number
}

/** 一种批量操作：行按钮与批量条共用 */
export interface BatchActionSpec<TRow> {
  /** 操作码：确认框的 fields 插槽据此画这个操作另要填的内容 */
  key?: string
  /** 动作名，如「停用」：确认框标题与确认钮 */
  title: string
  /** 确认钮语气：停用、驳回这类给 danger */
  tone?: 'danger' | 'warning'
  /** 确认框正文，写明对象与条数；缺省为通用句式 */
  confirmText?: (count: number) => string
  /** 确认框里的提醒，如「驳回原因对方看得到」 */
  notice?: string
  /** 全部成功时的提示；缺省为通用句式 */
  doneText?: (count: number) => string
  /** 适用的行：不适用的不提交，确认框里写明跳过几条；与批量按钮的 applicable 用同一判定 */
  applicable?: (row: TRow) => boolean
  /** 结果表里怎样称呼一行，如名称、单号 */
  labelOf: (row: TRow) => string
  /** 行的主键；缺省取 id */
  idOf?: (row: TRow) => string
  /** 要填原因时在确认框里出一个多行输入 */
  reason?: BatchActionReason
  /** 行按钮先确认；重发、认领这类不改业务结果的动作给 false，直接执行（要填原因或另有内容要填时照样弹框） */
  confirmRow?: boolean
  /** 确认框里另有内容要填（如选负责人）：页面在 fields 插槽画字段并自己显示问题，返回 false 即不提交 */
  check?: () => boolean
  /** 提交：ids 是适用的行，reason 是去掉首尾空白的原因（没要求原因时为空串） */
  call: (ids: string[], reason: string) => Promise<BatchOutcome>
}

/** 结果表的一行 */
export interface BatchFailureRow {
  id: string
  label: string
  message: string
}

/** 确认框 → 执行中 → 有失败时的结果框 */
type BatchPhase = 'confirm' | 'result' | 'running'

/** 正在进行的一次操作：哪个操作、从哪里点的、提交哪些行 */
interface BatchRun<TRow> {
  spec: BatchActionSpec<TRow>
  scope: 'batch' | 'row'
  targets: TRow[]
}

/**
 * 没指定主键时取行的 id
 * @param row 行
 */
function defaultId(row: unknown): string {
  return String((row as { id?: unknown }).id ?? '')
}

/**
 * 批量操作的流程：确认（写明条数、跳过的条数，要原因的当场校验）→ 执行（不能关、不能重复点）→ 结果
 *
 * 批量条上全部成功即提示并清空勾选；有失败弹结果框列出哪条为什么，关闭后只留失败的行勾选。
 * 行按钮是同一个操作传一条：成功提示，失败直接提示原因，不弹结果框。界面由 XBatchActionDialog 画
 */
export function useBatchAction(page: () => null | SchemaPageInstance | undefined) {
  const { t } = useI18n()
  const current = shallowRef<BatchRun<unknown> | null>(null)
  const state = reactive({
    open: false,
    phase: 'confirm' as BatchPhase,
    reasonText: '',
    reasonTouched: false,
    succeeded: 0,
    failures: [] as BatchFailureRow[],
  })

  const spec = computed(() => current.value?.spec ?? null)
  const targets = computed(() => current.value?.targets ?? [])
  const count = computed(() => current.value?.targets.length ?? 0)
  const skipped = shallowRef(0)
  const confirmText = computed(() => {
    const active = spec.value
    if (!active)
      return ''
    if (active.confirmText)
      return active.confirmText(count.value)
    const only = current.value?.targets.length === 1
      ? current.value.targets[0]
      : undefined
    return only === undefined
      ? t('component.batch_action.confirm', { label: active.title, count: count.value })
      : t('component.batch_action.confirm_one', {
          label: active.title,
          name: active.labelOf(only),
        })
  })
  const reasonError = computed(() => {
    const reason = spec.value?.reason
    if (!reason?.required || !state.reasonTouched || state.reasonText.trim())
      return undefined
    return t('component.batch_action.reason_required', { label: reason.label })
  })

  /**
   * 开始一次操作
   * @param actionSpec 操作
   * @param payload SchemaPage 上抛的操作
   * @param payload.row 行按钮点的那一行
   * @param payload.rows 批量条选中的行
   */
  function run<TRow>(actionSpec: BatchActionSpec<TRow>, payload: { row?: object, rows?: readonly object[] }) {
    if (state.phase === 'running')
      return
    const rows = (payload.row
      ? [payload.row]
      : payload.rows ?? []) as TRow[]
    const targets = actionSpec.applicable
      ? rows.filter(actionSpec.applicable)
      : rows
    if (targets.length === 0) {
      toast.warning(t('component.batch_action.none_applicable', { label: actionSpec.title }))
      return
    }
    if (targets.length > BATCH_LIMIT) {
      toast.warning(t('component.batch_action.too_many', { max: BATCH_LIMIT }))
      return
    }

    current.value = {
      spec: actionSpec,
      scope: payload.row ? 'row' : 'batch',
      targets,
    } as BatchRun<unknown>
    skipped.value = rows.length - targets.length
    state.reasonText = ''
    state.reasonTouched = false
    state.failures = []
    state.succeeded = 0
    state.phase = 'confirm'
    if (payload.row && actionSpec.confirmRow === false && !actionSpec.reason && !actionSpec.check) {
      void execute()
      return
    }
    state.open = true
  }

  /** 确认框的确认钮 */
  function confirm() {
    const active = current.value
    if (!active || state.phase !== 'confirm')
      return
    state.reasonTouched = true
    const fieldsOk = active.spec.check?.() ?? true
    if (reasonError.value || !fieldsOk)
      return
    void execute()
  }

  /** 提交适用的行：抛错时提示并回到确认框，原因还留着可以再试 */
  async function execute() {
    const active = current.value
    if (!active)
      return
    const idOf = active.spec.idOf ?? defaultId
    state.phase = 'running'
    let outcome: BatchOutcome
    try {
      outcome = await active.spec.call(active.targets.map(idOf), state.reasonText.trim())
    }
    catch (error) {
      state.phase = 'confirm'
      toast.danger((error as Error).message || t('common.messages.operation_failed'))
      return
    }
    await settle(active, outcome)
  }

  /**
   * 展示一次已提交的批量操作的结果：在别的弹窗里选好对象并提交的走这里
   * @param actionSpec 操作：取动作名、称呼与提示
   * @param rows 提交的对象
   * @param outcome 结果
   */
  async function report<TRow>(actionSpec: BatchActionSpec<TRow>, rows: readonly TRow[], outcome: BatchOutcome) {
    const active = {
      spec: actionSpec,
      scope: 'batch',
      targets: [...rows],
    } as BatchRun<unknown>
    current.value = active
    skipped.value = 0
    await settle(active, outcome)
  }

  /**
   * 按结果收尾：全部成功即提示并刷新；行按钮失败直接提示原因；批量条有失败弹结果框
   * @param active 这一次操作
   * @param outcome 结果
   */
  async function settle(active: BatchRun<unknown>, outcome: BatchOutcome) {
    const idOf = active.spec.idOf ?? defaultId
    const done = active.spec.doneText?.(outcome.succeeded.length)
      ?? (active.targets.length === 1
        ? t('component.batch_action.done_one', {
            label: active.spec.title,
            name: active.spec.labelOf(active.targets[0]),
          })
        : t('component.batch_action.done', { label: active.spec.title, count: outcome.succeeded.length }))
    if (outcome.failed.length === 0) {
      state.open = false
      state.phase = 'confirm'
      toast.success(done)
      if (active.scope === 'batch')
        page()?.clearSelection()
      await page()?.reload()
      return
    }
    if (active.scope === 'row') {
      state.open = false
      state.phase = 'confirm'
      toast.danger(outcome.failed[0]!.message)
      await page()?.reload()
      return
    }

    const labels = new Map(active.targets.map(row => [
      idOf(row),
      active.spec.labelOf(row),
    ]))
    state.succeeded = outcome.succeeded.length
    state.failures = outcome.failed.map(failure => ({
      id: failure.id,
      label: labels.get(failure.id) ?? failure.id,
      message: failure.message,
    }))
    state.phase = 'result'
    state.open = true
  }

  /** 关闭：执行中不能关；看完结果关闭时刷新列表，只留失败的行勾选 */
  async function close() {
    if (state.phase === 'running')
      return
    const showedResult = state.phase === 'result'
    state.open = false
    state.phase = 'confirm'
    if (!showedResult)
      return
    const failedIds = state.failures.map(failure => failure.id)
    await page()?.reload()
    page()?.select(failedIds)
  }

  return {
    state,
    spec,
    targets,
    count,
    skipped,
    confirmText,
    reasonError,
    run,
    report,
    confirm,
    close,
  }
}

/** 列表页上的一个批量操作按钮 */
export interface BatchActionButton {
  key: string
  title: string
  icon?: string
  tone?: ActionSchema['tone']
  permission?: string
  /** 适用的行：行按钮只在这些行上出现，批量按钮写明勾选里适用的条数 */
  applicable?: (row: Record<string, unknown>) => boolean
  /** 只出批量按钮，不出行按钮 */
  batchOnly?: boolean
}

/**
 * 同一个操作出行按钮与批量按钮：行按钮传一条、批量条传勾选的行，页面都交给 useBatchAction 的 run
 * @param button 按钮
 */
export function batchActionButtons(button: BatchActionButton): ActionSchema[] {
  const { applicable, batchOnly, ...common } = button
  const batch: ActionSchema = { ...common, scope: 'batch', applicable: applicable ?? (() => true) }
  return batchOnly
    ? [batch]
    : [
        { ...common, scope: 'row', visible: applicable },
        batch,
      ]
}

/** useBatchAction 的返回值，交给 XBatchActionDialog */
export type BatchActionController = ReturnType<typeof useBatchAction>
