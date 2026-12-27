/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Tone } from '@xihan-ui/core'
import type { SchemaQueryParams, SchemaResource, SchemaSelectOption } from '~/components'
import type { FieldProblems } from '~/composables'
import type { JobRetryBackoff, JobRunState, JobScheduleKind, JobSource, JobTrigger, PageQueryMapping, PageRequest, RequestOf, ResponseOf, TriggerState } from '~/contracts'
import { exportCenter, jobRuns as jobRunsApi, jobs as jobsApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { jsonTextProblem } from '~/utils'
import { formatSeconds } from '../caches/cache'

export type Translate = (key: string, values?: Record<string, unknown>) => string

/** 一个作业（列表项与 jobs.get 同形） */
export type JobResponse = ResponseOf<'jobs.list'>['items'][number]
export type JobTriggerInfo = JobResponse['triggers'][number]
export type JobRunRow = ResponseOf<'job-runs.list'>['items'][number]
/** jobs.validate-schedule 的结果：规范写法、计划种类与接下来的运行时间（UTC） */
export type SchedulePreview = ResponseOf<'jobs.validate-schedule'>
type PageFilter = PageRequest['filters'][number]

/** 任务的运行状态：后端没有这一列，由运行中次数、暂停与上次结果推出来 */
export type JobRunStatus = 'Running' | 'Paused' | 'Failed' | 'Success' | 'Pending'

/**
 * 列表行：作业本身加上要推出来的几列
 * 分组取作业名第一段（登记它的包），触发类型取第一个触发器，已执行是各触发器触发次数之和，上次执行取上次结果的开始时间
 */
export type JobRow = JobResponse & {
  group: null | string
  kind: JobScheduleKind | null
  runState: JobRunStatus
  executedCount: number
  lastRunAt: null | string
}

/** 由运行中、暂停与上次结果推出列上的运行状态 */
export function deriveRunStatus(job: Pick<JobResponse, 'last' | 'paused' | 'runningCount'>): JobRunStatus {
  // 正在运行优先：暂停只管以后不再触发，不影响正在跑的
  if (job.runningCount > 0)
    return 'Running'
  if (job.paused)
    return 'Paused'
  // 一次都没跑过
  if (!job.last)
    return 'Pending'
  return job.last.succeeded ? 'Success' : 'Failed'
}

/** 任务分组：作业名的第一段，如 auditing.retention 归 auditing */
export function jobGroup(name: string): null | string {
  const dot = name.indexOf('.')
  return dot > 0
    ? name.slice(0, dot)
    : null
}

/** 作业 → 列表行，补上分组、触发类型、运行状态与累计执行次数 */
export function toJobRow(job: JobResponse): JobRow {
  return {
    ...job,
    group: jobGroup(job.name),
    kind: planTrigger(job)?.kind ?? null,
    runState: deriveRunStatus(job),
    executedCount: job.triggers.reduce((sum, trigger) => sum + trigger.fireCount, 0),
    lastRunAt: job.last?.startedAt ?? null,
  }
}

/** 正在运行：不能再立即执行、也不能改启停（暂停的作业仍可立即执行） */
export function isRunning(job: Pick<JobResponse, 'runningCount'>): boolean {
  return job.runningCount > 0
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对

/** 触发类型的文案：手动即立即执行、一次性即定时执行、间隔即循环执行 */
export function kindLabel(t: Translate, kind: JobScheduleKind | null | undefined): string {
  switch (kind) {
    case 'Manual': return t('maintenance.jobs.trigger_immediate')
    case 'Once': return t('maintenance.jobs.trigger_schedule')
    case 'Interval': return t('maintenance.jobs.trigger_recurring')
    case 'Cron': return t('maintenance.jobs.trigger_cron')
    default: return '-'
  }
}

/** 触发类型的搜索选项：后端按 `kind eq` 匹配任一触发器 */
export function kindOptions(t: Translate): { label: string, value: JobScheduleKind }[] {
  return (['Manual', 'Once', 'Interval', 'Cron'] as const).map(kind => ({
    label: kindLabel(t, kind),
    value: kind,
  }))
}

/** 运行状态的文案 */
export function runStatusLabel(t: Translate, status: JobRunStatus): string {
  switch (status) {
    case 'Running': return t('maintenance.jobs.run_running')
    case 'Paused': return t('maintenance.jobs.run_paused')
    case 'Failed': return t('maintenance.jobs.run_failed')
    case 'Success': return t('maintenance.jobs.run_success')
    default: return t('maintenance.jobs.run_pending')
  }
}

/** 运行状态的语气：成功绿、失败红、运行中黄、暂停中性、待执行蓝 */
export function runStatusTone(status: JobRunStatus): Tone {
  switch (status) {
    case 'Success': return 'success'
    case 'Failed': return 'danger'
    case 'Running': return 'warning'
    case 'Paused': return 'neutral'
    default: return 'info'
  }
}

/** 运行状态的搜索选项：后端只能按运行中与暂停筛，其余不给选 */
export function runStatusOptions(t: Translate): { label: string, value: JobRunStatus }[] {
  return (['Running', 'Paused'] as const).map(status => ({
    label: runStatusLabel(t, status),
    value: status,
  }))
}

/** 运行状态的后端筛选；已暂停即暂停且不在运行，与列上推出的一致 */
export function runStatusFilters(value: unknown): PageFilter[] {
  if (value === undefined || value === null || value === '')
    return []
  switch (value) {
    case 'Running': return [
      { field: 'running', operator: 'eq', value: 'true' },
    ]
    case 'Paused': return [
      { field: 'paused', operator: 'eq', value: 'true' },
      { field: 'running', operator: 'eq', value: 'false' },
    ]
    // 后端筛不了的状态直接报错，不悄悄当作没筛
    default: throw new Error(`运行状态 ${String(value)} 没有对应的后端筛选`)
  }
}

/** 启停即恢复 / 暂停，停用的作业不再按计划触发 */
export function enabledLabel(t: Translate, paused: boolean): string {
  return paused
    ? t('common.statuses.disabled')
    : t('common.statuses.enabled')
}

/** 启停的搜索选项：后端按 `paused eq true / false` 匹配，启用即没暂停 */
export function statusOptions(t: Translate): { label: string, value: string }[] {
  return [
    {
      label: t('common.statuses.enabled'),
      value: 'false',
    },
    {
      label: t('common.statuses.disabled'),
      value: 'true',
    },
  ]
}

/**
 * 登记来源的文案
 * 已改计划即代码登记后在运行时改过计划，重启后代码定义没变就保留这次修改
 */
export function sourceLabel(t: Translate, source: JobSource): string {
  switch (source) {
    case 'Runtime': return t('maintenance.jobs.sources.runtime')
    case 'Overridden': return t('maintenance.jobs.sources.overridden')
    default: return t('maintenance.jobs.sources.code')
  }
}

/** 登记来源的语气：已改计划标黄，提醒与代码定义不一致、可恢复 */
export function sourceTone(source: JobSource): Tone {
  switch (source) {
    case 'Runtime': return 'info'
    case 'Overridden': return 'warning'
    default: return 'neutral'
  }
}

/** 登记来源的搜索选项：后端按 `source eq` 匹配 */
export function sourceOptions(t: Translate): { label: string, value: JobSource }[] {
  return (['Code', 'Runtime', 'Overridden'] as const).map(source => ({
    label: sourceLabel(t, source),
    value: source,
  }))
}

/** 新建作业里类型的候选：名称在上、登记键在下，没配名称的只写登记键；jobs.types 已按序数排好 */
export interface JobTypeOption {
  label: string
  value: string
  description?: string
}

/** 取新建作业里类型的候选 */
export async function loadJobTypeOptions(): Promise<JobTypeOption[]> {
  const { items } = await jobsApi.types({})
  return items.map(type => ({
    label: type.title || type.key,
    value: type.key,
    ...(type.title
      ? { description: type.key }
      : {}),
  }))
}

/** 作业类型的搜索选项：筛选框只有一行，写名称；没配名称的写登记键 */
export async function loadJobTypeFilterOptions(): Promise<SchemaSelectOption<string>[]> {
  const { items } = await jobsApi.types({})
  return items.map(type => ({ label: type.title || type.key, value: type.key }))
}

/** 一次运行的状态 */
export function runStateLabel(t: Translate, state: JobRunState): string {
  switch (state) {
    case 'Running': return t('maintenance.jobs.run_running')
    case 'Succeeded': return t('maintenance.jobs.run_success')
    case 'Failed': return t('maintenance.jobs.run_failed')
    case 'Canceled': return t('maintenance.jobs.run_canceled')
    default: return t('maintenance.jobs.run_lost')
  }
}

/** 一次运行的语气：成功绿、失败与失联红、运行中黄、取消中性 */
export function runStateTone(state: JobRunState): Tone {
  switch (state) {
    case 'Succeeded': return 'success'
    case 'Failed':
    case 'Lost': return 'danger'
    case 'Running': return 'warning'
    default: return 'neutral'
  }
}

/** 执行日志里运行状态筛选的选项 */
export function runStateOptions(t: Translate): { label: string, value: JobRunState }[] {
  return ([
    'Running',
    'Succeeded',
    'Failed',
    'Canceled',
    'Lost',
  ] as const).map(state => ({
    label: runStateLabel(t, state),
    value: state,
  }))
}

/** 一次运行怎么触发的：按计划、手动（立即执行）、节点失联后的恢复或失败后的重试 */
export function runTriggerLabel(t: Translate, trigger: JobTrigger): string {
  switch (trigger) {
    case 'Manual': return t('maintenance.jobs.trigger_modes.manual')
    case 'Recovery': return t('maintenance.jobs.trigger_modes.recovery')
    case 'Retry': return t('maintenance.jobs.trigger_modes.retry')
    default: return t('maintenance.jobs.trigger_modes.schedule')
  }
}

/** 触发器状态的文案 */
export function triggerStateLabel(t: Translate, state: TriggerState): string {
  switch (state) {
    case 'Paused': return t('maintenance.jobs.trigger_states.paused')
    case 'Acquired': return t('maintenance.jobs.trigger_states.acquired')
    case 'Blocked': return t('maintenance.jobs.trigger_states.blocked')
    case 'Complete': return t('maintenance.jobs.trigger_states.complete')
    case 'Error': return t('maintenance.jobs.trigger_states.error')
    default: return t('maintenance.jobs.trigger_states.waiting')
  }
}

/** 触发器状态的语气：出错红、即将触发与被阻塞黄、暂停与已结束中性、等待蓝 */
export function triggerStateTone(state: TriggerState): Tone {
  switch (state) {
    case 'Error': return 'danger'
    case 'Acquired':
    case 'Blocked': return 'warning'
    case 'Paused':
    case 'Complete': return 'neutral'
    default: return 'info'
  }
}

/** 耗时：不足一秒按毫秒，否则按秒保留两位；还在运行（null）为 - */
export function formatDuration(ms: null | number | undefined): string {
  if (ms === null || ms === undefined || !Number.isFinite(ms))
    return '-'
  return ms >= 1000
    ? `${(ms / 1000).toFixed(2)} s`
    : `${ms} ms`
}

/**
 * 列表的后端筛选：关键字匹配作业名、显示名与说明；启停精确匹配；触发类型、登记来源与作业类型多选（`in`，逗号分隔）；
 * 运行状态不是后端字段，由 runStatusFilters 换成 running / paused 两条
 */
export const JOB_QUERY: PageQueryMapping = {
  filters: { paused: 'eq' },
  multiples: ['kind', 'source', 'jobType'],
}

/** SchemaPage 的查询 → jobs.list 的分页请求 */
export function toJobsRequest(params: SchemaQueryParams): PageRequest {
  // 运行状态单独换算成 running / paused 两条，不按普通字段下发
  const { runState, ...filters } = params.filters
  const request = toPageRequest({ ...params, filters }, JOB_QUERY)
  request.filters.push(...runStatusFilters(runState))
  return request
}

/** 作业的 SchemaPage 资源：分页与启停；作业在代码里登记，没有增删改 */
export function jobResource(): SchemaResource<JobRow> {
  return {
    page: async (params: SchemaQueryParams) => {
      const result = await jobsApi.list(toJobsRequest(params))
      return toSchemaPageResult({
        ...result,
        items: result.items.map(toJobRow),
      }, params)
    },
    // 分组、运行状态与执行次数在浏览器里算，导出中心不导；触发类型与上次运行取响应里的原值
    export: exportCenter('jobs.list', toJobsRequest, {
      columnPaths: {
        group: null,
        runState: null,
        executedCount: null,
        kind: 'triggers.0.kind',
        lastRunAt: 'last.startedAt',
      },
    }),
    /** 启停即恢复 / 暂停；逐项失败翻成文案抛出 */
    updateStatus: async (id, enabled) => {
      const request = {
        ids: [
          String(id),
        ],
      }
      throwOnFailed(enabled
        ? await jobsApi.resume(request)
        : await jobsApi.pause(request))
    },
  }
}

/** 详情：按作业名取最新一份 */
export async function getJob(name: string): Promise<JobRow> {
  return toJobRow(await jobsApi.get({ id: name }))
}

/**
 * 立即执行：排进一次性的手动触发器，由任一节点执行、不等结果
 * 返回的触发器名即运行历史里的触发器名
 */
export async function triggerJob(name: string): Promise<string> {
  return (await jobsApi.trigger({ id: name })).trigger
}

/** 框架临时排进的触发器名前缀：立即执行、故障恢复与失败重试，与后端改计划时的判定一致 */
const TRANSIENT_TRIGGER_PREFIXES = ['manual-', 'recovery-', 'retry-']

/** 计划触发器：框架临时排进的不算，改计划时后端也保留它们 */
function planTriggers(job: Pick<JobResponse, 'triggers'>): JobResponse['triggers'] {
  return job.triggers.filter(trigger => !TRANSIENT_TRIGGER_PREFIXES.some(prefix => trigger.name.startsWith(prefix)))
}

/** 首个计划触发器：列表的触发类型、行展开与改计划的初值都看它；没有计划为 undefined */
export function planTrigger(job: Pick<JobResponse, 'triggers'>): JobResponse['triggers'][number] | undefined {
  return planTriggers(job)[0]
}

/** 计划触发器的个数 */
export function activeTriggerCount(job: Pick<JobResponse, 'triggers'>): number {
  return planTriggers(job).length
}

/**
 * 能否修改计划：后端只换唯一一个计划触发器的计划
 * 多个即 MAINTENANCE_CONFLICT_002；没有触发器的按缺省名登记一个
 */
export function canReschedule(job: Pick<JobResponse, 'triggers'>): boolean {
  return activeTriggerCount(job) <= 1
}

/** 能否恢复代码计划：只有已改计划的作业有可恢复的代码定义 */
export function canRestore(job: Pick<JobResponse, 'source'>): boolean {
  return job.source === 'Overridden'
}

/** 修改计划弹窗的表单：计划（Cron 表达式或计划写法）与时区（只对 Cron 表达式生效，空即 UTC） */
export interface ScheduleForm {
  expression: string
  timeZone: string
}

/** 修改计划弹窗的初值：Cron 拆成表达式与时区，其余取计划的文本写法 */
export function scheduleFormOf(job: Pick<JobResponse, 'triggers'>): ScheduleForm {
  const trigger = planTrigger(job)
  // 还没有计划，从空白填起
  if (!trigger)
    return { expression: '', timeZone: '' }
  if (trigger.kind === 'Cron' && trigger.cron)
    return { expression: trigger.cron, timeZone: trigger.timeZone ?? '' }
  return { expression: trigger.schedule, timeZone: '' }
}

/** 计划去空白；时区去空白后留空即不填（后端按 UTC） */
function scheduleParts(form: ScheduleForm): { expression: string, timeZone: null | string } {
  const timeZone = form.timeZone.trim()
  return {
    expression: form.expression.trim(),
    timeZone: timeZone || null,
  }
}

/** 修改计划弹窗的表单：计划与时区，加上重试与时限（后端按请求整体替换） */
export type RescheduleForm = ScheduleForm & RetryForm

/** jobs.reschedule 的请求：作业名进路由值 `{id}`，请求体是计划、时区、重试与时限 */
export function toRescheduleRequest(name: string, form: RescheduleForm): RequestOf<'jobs.reschedule'> {
  return {
    id: name,
    ...scheduleParts(form),
    ...retryParts(form),
  }
}

/** 修改计划、重试与时限：其余登记与暂停状态不变，返回改后的作业 */
export async function rescheduleJob(name: string, form: RescheduleForm): Promise<JobRow> {
  return toJobRow(await jobsApi.reschedule(toRescheduleRequest(name, form)))
}

/** 预览列出的下次运行个数 */
export const SCHEDULE_PREVIEW_COUNT = 5

/** 校验计划并列出接下来的运行时间，不改作业；写错即 MAINTENANCE_VALIDATION_002 */
export async function previewSchedule(form: ScheduleForm): Promise<SchedulePreview> {
  return jobsApi.validateSchedule({
    ...scheduleParts(form),
    count: SCHEDULE_PREVIEW_COUNT,
  })
}

/**
 * 按作业名批量恢复代码计划，暂停状态保留
 * 丢弃运行时改过的计划、按代码定义重新登记；逐项失败翻成文案抛出
 */
export async function restoreJobs(names: readonly string[]): Promise<void> {
  throwOnFailed(await jobsApi.restore({
    ids: [...names],
  }))
}

/** 间隔秒数写成 `every [d.]hh:mm:ss`，后端按 TimeSpan 的 c 格式解析 */
export function intervalExpression(seconds: number): string {
  // 至少一秒，小数舍去
  const total = Math.max(1, Math.floor(seconds))
  const days = Math.floor(total / 86400)
  const pad = (value: number) => String(value).padStart(2, '0')
  const clock = `${pad(Math.floor(total / 3600) % 24)}:${pad(Math.floor(total / 60) % 60)}:${pad(total % 60)}`
  return `every ${days > 0
    ? `${days}.`
    : ''}${clock}`
}

/** 计划文本里的间隔秒数：不是 `every …` 的写法为空 */
export function intervalSecondsOf(expression: string): number | null {
  const match = /^every\s+(?:(\d+)\.)?(\d{1,2}):(\d{2}):(\d{2})(?:\.\d+)?(?:\s|$)/.exec(expression.trim())
  if (!match)
    return null
  const [, days, hours, minutes, seconds] = match
  return Number(days ?? 0) * 86400 + Number(hours) * 3600 + Number(minutes) * 60 + Number(seconds)
}

// ── 重试与执行时限 ─────────

/** 重试次数上限（与框架一致） */
export const MAX_RETRIES = 100

/** 重试等待与执行时限的秒数上限：30 天（与后端一致） */
export const MAX_RETRY_SECONDS = 2_592_000

/** 新设重试时的缺省间隔（与后端请求的缺省一致） */
export const DEFAULT_RETRY_DELAY_SECONDS = 60

/** 重试与执行时限的表单：时限与重试次数留空即不限时、不重试；间隔、退避与等待上限只在重试时用 */
export interface RetryForm {
  timeoutSeconds: null | number
  maxRetries: null | number
  retryDelaySeconds: null | number
  retryBackoff: JobRetryBackoff
  retryMaxDelaySeconds: null | number
}

/** 新建时的初值：不限时、不重试 */
export function blankRetry(): RetryForm {
  return {
    timeoutSeconds: null,
    maxRetries: null,
    retryDelaySeconds: DEFAULT_RETRY_DELAY_SECONDS,
    retryBackoff: 'Fixed',
    retryMaxDelaySeconds: null,
  }
}

/** 修改弹窗的初值：int64 统一按 Number 读；不重试时间隔取缺省，便于勾上重试 */
export function retryFormOf(job: Pick<JobResponse, 'retry' | 'timeoutSeconds'>): RetryForm {
  const retry = job.retry
  /** int64 换成数字，没有为空 */
  const seconds = (value: null | number | undefined) => (value === null || value === undefined
    ? null
    : Number(value))
  return {
    timeoutSeconds: seconds(job.timeoutSeconds),
    maxRetries: retry ? retry.maxRetries : null,
    retryDelaySeconds: retry
      ? Number(retry.delaySeconds)
      : DEFAULT_RETRY_DELAY_SECONDS,
    retryBackoff: retry?.backoff ?? 'Fixed',
    retryMaxDelaySeconds: seconds(retry?.maxDelaySeconds),
  }
}

/** 重试与时限里要提交前校验的字段（次数、时限与等待上限由数字框限在范围内） */
export type RetryField = 'retryDelaySeconds'

/**
 * 重试设置的问题：设了重试次数就要填间隔
 * @param t 翻译
 * @param form 重试与时限
 */
export function retryProblems(t: Translate, form: RetryForm): FieldProblems<RetryField> {
  return {
    retryDelaySeconds: form.maxRetries !== null && form.retryDelaySeconds === null && t('common.messages.field_required', {
      field: t('maintenance.jobs.retry_delay_label'),
    }),
  }
}

/** 请求里的重试与时限：不重试只发时限；等待上限只对指数退避有意义 */
function retryParts(form: RetryForm): Pick<RequestOf<'jobs.create'>, 'maxRetries' | 'retryBackoff' | 'retryDelaySeconds' | 'retryMaxDelaySeconds' | 'timeoutSeconds'> {
  // 不重试：间隔、等待方式与上限都不带
  if (form.maxRetries === null || form.retryDelaySeconds === null)
    return { timeoutSeconds: form.timeoutSeconds, maxRetries: null }
  return {
    timeoutSeconds: form.timeoutSeconds,
    maxRetries: form.maxRetries,
    retryDelaySeconds: form.retryDelaySeconds,
    retryBackoff: form.retryBackoff,
    retryMaxDelaySeconds: form.retryBackoff === 'Exponential'
      ? form.retryMaxDelaySeconds
      : null,
  }
}

/** 等待方式的文案 */
export function backoffLabel(t: Translate, backoff: JobRetryBackoff): string {
  return backoff === 'Exponential'
    ? t('maintenance.jobs.retry_backoffs.exponential')
    : t('maintenance.jobs.retry_backoffs.fixed')
}

/** 等待方式的选项 */
export function backoffOptions(t: Translate): { label: string, value: JobRetryBackoff }[] {
  return (['Fixed', 'Exponential'] as const).map(value => ({
    label: backoffLabel(t, value),
    value,
  }))
}

/** 详情里的重试策略文案 */
export function retryText(t: Translate, job: Pick<JobResponse, 'retry'>): string {
  const retry = job.retry
  if (!retry)
    return t('maintenance.jobs.no_retry')
  const delay = formatSeconds(t, Number(retry.delaySeconds))
  if (retry.backoff !== 'Exponential')
    return t('maintenance.jobs.retry_fixed_value', { count: retry.maxRetries, delay })
  if (retry.maxDelaySeconds === null || retry.maxDelaySeconds === undefined)
    return t('maintenance.jobs.retry_exponential_value', { count: retry.maxRetries, delay })
  return t('maintenance.jobs.retry_exponential_capped_value', {
    count: retry.maxRetries,
    delay,
    max: formatSeconds(t, Number(retry.maxDelaySeconds)),
  })
}

/** 详情里的执行时限：不限或可读时长 */
export function timeoutText(t: Translate, job: Pick<JobResponse, 'timeoutSeconds'>): string {
  return job.timeoutSeconds === null || job.timeoutSeconds === undefined
    ? t('maintenance.jobs.no_timeout')
    : formatSeconds(t, Number(job.timeoutSeconds))
}

/** HTTP 调用作业的类型键（与后端登记的一致）：新建时参数换成结构化的字段 */
export const HTTP_CALL_JOB_TYPE = 'http-call'

/** HTTP 调用能用的方法 */
export const HTTP_CALL_METHODS = [
  'GET',
  'POST',
  'PUT',
  'PATCH',
  'DELETE',
  'HEAD',
] as const

/** HTTP 调用的方法 */
export type HttpCallMethod = typeof HTTP_CALL_METHODS[number]

/** HTTP 调用等响应的秒数上限（与后端一致，缺省 30） */
export const HTTP_CALL_MAX_TIMEOUT = 300

/** HTTP 调用的请求头个数上限（明文与密钥合计，与后端一致） */
export const HTTP_CALL_MAX_HEADERS = 32

/** 一行请求头：勾了密钥的值由后端加密存储，之后不再回显 */
export interface HttpHeaderRow {
  name: string
  value: string
  secret: boolean
}

/** HTTP 调用的参数：地址、方法、请求头、请求体与等响应的秒数（留空按缺省） */
export interface HttpCallForm {
  url: string
  method: HttpCallMethod
  headers: HttpHeaderRow[]
  body: string
  timeoutSeconds: number | null
}

/** 空的 HTTP 调用参数 */
export function blankHttpCall(): HttpCallForm {
  return {
    url: '',
    method: 'GET',
    headers: [],
    body: '',
    timeoutSeconds: null,
  }
}

/** 方法能否带请求体：GET 与 HEAD 不能 */
export function httpCallHasBody(method: HttpCallMethod): boolean {
  return method !== 'GET' && method !== 'HEAD'
}

/** 名字与值都空着的请求头行不算数 */
function filledHeaders(rows: HttpHeaderRow[]): HttpHeaderRow[] {
  return rows.filter(row => row.name.trim() || row.value)
}

/**
 * HTTP 调用的作业参数（JSON 对象的文本）
 * 勾了密钥的请求头进 secretHeaders，其余进 headers；不能带请求体的方法不带，留空的项不写
 * @param form 参数表单
 */
export function httpCallData(form: HttpCallForm): string {
  const headers: Record<string, string> = {}
  const secretHeaders: Record<string, string> = {}
  // 密钥与明文分开放：后端只加密 secretHeaders 里的
  for (const row of filledHeaders(form.headers))
    (row.secret ? secretHeaders : headers)[row.name.trim()] = row.value
  const body = httpCallHasBody(form.method) && form.body.trim()
    ? form.body
    : null
  return JSON.stringify({
    url: form.url.trim(),
    method: form.method,
    ...(Object.keys(headers).length > 0
      ? { headers }
      : {}),
    ...(Object.keys(secretHeaders).length > 0
      ? { secretHeaders }
      : {}),
    ...(body === null
      ? {}
      : { body }),
    ...(form.timeoutSeconds === null
      ? {}
      : { timeoutSeconds: form.timeoutSeconds }),
  })
}

/** 请求头名的文法（RFC 9110 的 token，与后端一致） */
const HEADER_NAME = /^[\w!#$%&'*+.^`|~-]{1,128}$/

/** http 或 https 的绝对地址，不带用户信息 */
function isHttpUrl(text: string): boolean {
  try {
    const url = new URL(text)
    return (url.protocol === 'http:' || url.protocol === 'https:') && !url.username && !url.password
  }
  catch {
    return false
  }
}

/** HTTP 调用参数提交前要校验的字段 */
export type HttpCallField = 'httpBody' | 'httpHeaders' | 'httpUrl'

/** 请求体是不是按 JSON 发：没写 Content-Type 即 JSON，写了的看类型 */
export function httpCallBodyIsJson(form: Pick<HttpCallForm, 'headers'>): boolean {
  const contentType = form.headers.find(row => row.name.trim().toLowerCase() === 'content-type')?.value.trim()
  return !contentType || /[/+]json\b/i.test(contentType)
}

/**
 * HTTP 调用参数的问题，字段名 → 文案；保留的请求头与内容类型这类细则由后端判定
 * @param t 翻译
 * @param form 参数表单
 */
export function httpCallProblems(t: Translate, form: HttpCallForm): FieldProblems<HttpCallField> {
  const url = form.url.trim()
  const rows = filledHeaders(form.headers)
  // 请求头名不分大小写，按小写查重复
  const names = rows.map(row => row.name.trim().toLowerCase())
  return {
    httpUrl: url
      ? !isHttpUrl(url) && t('maintenance.jobs.http.url_invalid')
      : t('common.messages.field_required', {
          field: t('maintenance.jobs.http.url'),
        }),
    httpHeaders: rows.some(row => !HEADER_NAME.test(row.name.trim()) || /[\r\n]/.test(row.value))
      ? t('maintenance.jobs.http.header_invalid')
      : new Set(names).size !== names.length && t('maintenance.jobs.http.header_duplicate'),
    // 不带请求体的方法与别的内容类型不看
    httpBody: httpCallHasBody(form.method) && httpCallBodyIsJson(form) && jsonTextProblem(t, form.body),
  }
}

/** 新建作业的表单：作业名、类型、计划与时区、参数（JSON 对象的文本，HTTP 调用另用结构化的参数）、并发、重试与时限及说明 */
export interface JobCreateForm extends ScheduleForm, RetryForm {
  name: string
  jobType: string
  data: string
  http: HttpCallForm
  allowConcurrent: boolean
  description: string
}

/** 新建作业提交前要校验的字段 */
export type JobCreateField = 'data' | 'expression' | 'jobType' | 'name' | HttpCallField | RetryField

/** 作业名的文法（与框架的 JobName 一致）：小写字母或数字开头，只含小写字母、数字、点、连字符与下划线，最长 128 */
const JOB_NAME = /^[a-z0-9][a-z0-9._-]{0,127}$/

/**
 * 新建作业表单的全部问题（提交前校验），字段名 → 文案
 * 作业名重复、类型没登记与计划写错由后端判定
 * @param t 翻译
 * @param form 表单
 */
export function jobCreateProblems(t: Translate, form: JobCreateForm): FieldProblems<JobCreateField> {
  const name = form.name.trim()
  return {
    name: name
      ? !JOB_NAME.test(name) && t('maintenance.jobs.name_invalid')
      : t('common.messages.field_required', {
          field: t('maintenance.jobs.task_code'),
        }),
    jobType: !form.jobType && t('common.messages.field_required', {
      field: t('maintenance.jobs.job_type'),
    }),
    expression: !form.expression.trim() && t('maintenance.jobs.expression_required'),
    ...(form.jobType === HTTP_CALL_JOB_TYPE
      ? httpCallProblems(t, form.http)
      : {
          data: jsonTextProblem(t, form.data, 'object'),
        }),
    ...retryProblems(t, form),
  }
}

/** 修改计划提交前要校验的字段 */
export type RescheduleField = 'expression' | RetryField

/**
 * 修改计划表单的全部问题（提交前校验），字段名 → 文案；计划写错由后端判定
 * @param t 翻译
 * @param form 表单
 */
export function rescheduleProblems(t: Translate, form: RescheduleForm): FieldProblems<RescheduleField> {
  return {
    expression: !form.expression.trim() && t('maintenance.jobs.expression_required'),
    ...retryProblems(t, form),
  }
}

/** jobs.create 的请求：空的参数与说明不填 */
export function toCreateRequest(form: JobCreateForm): RequestOf<'jobs.create'> {
  const data = form.data.trim()
  const description = form.description.trim()
  return {
    name: form.name.trim(),
    jobType: form.jobType,
    ...scheduleParts(form),
    data: form.jobType === HTTP_CALL_JOB_TYPE
      ? httpCallData(form.http)
      : data || null,
    allowConcurrent: form.allowConcurrent,
    ...retryParts(form),
    description: description || null,
  }
}

/** 新建运行时作业 */
export async function createJob(form: JobCreateForm): Promise<JobResponse> {
  return jobsApi.create(toCreateRequest(form))
}

/** 删除一个运行时作业（DELETE jobs?ids=）；代码登记的与不存在的带着原因抛出 */
export async function deleteJob(name: string): Promise<void> {
  throwOnFailed(await jobsApi.delete({
    ids: [name],
  }))
}

/** 能否删除：只有运行时登记的作业 */
export function canDelete(job: Pick<JobResponse, 'source'>): boolean {
  return job.source === 'Runtime'
}

/** 执行日志「是否出错」的选项：后端按 `failed eq true / false`（有无错误码）筛 */
export function runFailedOptions(t: Translate): { label: string, value: string }[] {
  return [
    {
      label: t('maintenance.jobs.log_failed_options.yes'),
      value: 'true',
    },
    {
      label: t('maintenance.jobs.log_failed_options.no'),
      value: 'false',
    },
  ]
}

/**
 * 执行日志抽屉的查询：按作业过滤，状态单选，是否出错（有无错误码）、触发器名与节点精确匹配，
 * 关键字匹配触发器名、节点与错误；后端按计划时间倒序，总数为真实总数
 */
export interface JobRunsQuery {
  job: string
  page: number
  pageSize: number
  state: JobRunState | null
  failed: boolean | null
  triggerName: string
  node: string
  keyword: string
}

/** 执行日志的分页请求：限定这个作业，填了的条件才带上 */
export function toJobRunsRequest(query: JobRunsQuery): PageRequest {
  const filters: PageFilter[] = [
    { field: 'job', operator: 'eq', value: query.job },
  ]
  if (query.state)
    filters.push({ field: 'state', operator: 'eq', value: query.state })
  if (query.failed !== null) {
    filters.push({
      field: 'failed',
      operator: 'eq',
      value: String(query.failed),
    })
  }
  const triggerName = query.triggerName.trim()
  if (triggerName)
    filters.push({ field: 'triggerName', operator: 'eq', value: triggerName })
  const node = query.node.trim()
  if (node)
    filters.push({ field: 'node', operator: 'eq', value: node })
  const keyword = query.keyword.trim()
  return {
    page: { index: query.page, size: query.pageSize },
    filters,
    sorts: [],
    keyword: keyword || null,
  }
}

/** 取一页执行日志，总数换成数字 */
export async function listJobRuns(query: JobRunsQuery): Promise<{ items: JobRunRow[], total: number }> {
  const result = await jobRunsApi.list(toJobRunsRequest(query))
  return {
    items: result.items,
    total: Number(result.total),
  }
}
