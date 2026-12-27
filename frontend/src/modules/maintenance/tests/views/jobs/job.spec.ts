import type { JobResponse, JobRunRow } from '@/modules/maintenance/views/jobs/job'
import { describe, expect, it } from 'vitest'
import {
  activeTriggerCount,
  backoffOptions,
  blankHttpCall,
  blankRetry,
  canDelete,
  canReschedule,
  canRestore,
  deleteJob,
  deriveRunStatus,
  enabledLabel,
  formatDuration,
  getJob,
  HTTP_CALL_JOB_TYPE,
  httpCallData,
  httpCallProblems,
  intervalExpression,
  intervalSecondsOf,
  isRunning,
  jobCreateProblems,
  jobGroup,
  jobResource,
  kindLabel,
  kindOptions,
  listJobRuns,
  loadJobTypeFilterOptions,
  loadJobTypeOptions,
  previewSchedule,
  rescheduleJob,
  rescheduleProblems,
  restoreJobs,
  retryFormOf,
  retryProblems,
  retryText,
  runFailedOptions,
  runStateLabel,
  runStateTone,
  runStatusFilters,
  runStatusLabel,
  runStatusOptions,
  runStatusTone,
  runTriggerLabel,
  scheduleFormOf,
  sourceLabel,
  sourceOptions,
  sourceTone,
  statusOptions,
  timeoutText,
  toCreateRequest,
  toJobRow,
  toJobRunsRequest,
  toJobsRequest,
  toRescheduleRequest,
  triggerJob,
  triggerStateTone,
} from '@/modules/maintenance/views/jobs/job'
import { configureRequest } from '~/request'
import { QueryOperator } from '~/types/contracts'

/** 假翻译：键原样返回，带参数时拼上参数便于断言 */
function t(key: string, values?: Record<string, unknown>) {
  return values
    ? `${key}:${JSON.stringify(values)}`
    : key
}

/** 只留报了问题的字段 */
function problemsOf(problems: Record<string, false | null | string | undefined>) {
  return Object.fromEntries(Object.entries(problems).filter(([, message]) => message))
}

function json(status: number, body: object): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

function stub(...responses: object[]): { method: string, url: string, body: unknown }[] {
  const calls: { method: string, url: string, body: unknown }[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      calls.push({
        method: init?.method ?? 'GET',
        url: String(url),
        body: init?.body
          ? JSON.parse(String(init.body))
          : undefined,
      })
      return json(200, responses[calls.length - 1] ?? {})
    }) as unknown as typeof fetch,
  })
  return calls
}

function job(patch: Partial<JobResponse> = {}): JobResponse {
  return {
    name: 'auditing.retention',
    title: '审计日志清理',
    description: null,
    jobType: 'auditing.retention',
    source: 'Code',
    paused: false,
    runningCount: 0,
    allowConcurrent: false,
    runOnEveryInstance: false,
    nextRunAt: '2026-10-31T03:00:00Z',
    triggers: [
      {
        name: 'default',
        schedule: 'cron 0 3 * * *',
        kind: 'Cron',
        cron: '0 3 * * *',
        intervalSeconds: null,
        timeZone: null,
        state: 'Waiting',
        nextFireAt: '2026-10-31T03:00:00Z',
        previousFireAt: '2026-10-30T03:00:00Z',
        fireCount: 12,
        error: null,
      },
      {
        name: 'manual-1',
        schedule: 'manual',
        kind: 'Manual',
        cron: null,
        intervalSeconds: null,
        timeZone: null,
        state: 'Complete',
        nextFireAt: null,
        previousFireAt: '2026-10-29T08:00:00Z',
        fireCount: 2,
        error: null,
      },
    ],
    last: {
      runId: 'r1',
      trigger: 'Schedule',
      attempt: 1,
      startedAt: '2026-10-30T03:00:00Z',
      completedAt: '2026-10-30T03:00:01.5Z',
      durationMs: 1500,
      succeeded: true,
      errorCode: null,
      errorMessage: null,
    },
    updatedAt: '2026-10-01T00:00:00Z',
    ...patch,
  }
}

const FAILED = {
  runId: 'r2',
  trigger: 'Manual' as const,
  attempt: 1,
  startedAt: '2026-10-30T04:00:00Z',
  completedAt: '2026-10-30T04:00:00.2Z',
  durationMs: 200,
  succeeded: false,
  errorCode: 'X_1',
  errorMessage: 'boom',
}

const RUN: JobRunRow = {
  id: 'r1',
  job: 'auditing.retention',
  triggerName: 'default',
  trigger: 'Schedule',
  attempt: 1,
  retryOf: null,
  scheduledAt: '2026-10-30T03:00:00Z',
  startedAt: '2026-10-30T03:00:00Z',
  completedAt: '2026-10-30T03:00:01.5Z',
  durationMs: 1500,
  state: 'Succeeded',
  errorCode: null,
  errorMessage: null,
  nodeId: 'node-a',
  cancelRequested: false,
}

describe('任务调度：运行状态', () => {
  it('正在运行优先（暂停的也算运行中）；否则暂停为已暂停；再看上次结果，没运行过为待执行', () => {
    expect(deriveRunStatus(job({ runningCount: 1, paused: true }))).toBe('Running')
    expect(deriveRunStatus(job({ paused: true, last: FAILED }))).toBe('Paused')
    expect(deriveRunStatus(job({ last: FAILED }))).toBe('Failed')
    expect(deriveRunStatus(job())).toBe('Success')
    expect(deriveRunStatus(job({ last: null }))).toBe('Pending')
    expect(isRunning(job({ runningCount: 2 }))).toBe(true)
    expect(isRunning(job())).toBe(false)
  })

  it('文案与语气：成功绿、失败红、运行中黄、暂停中性、待执行蓝；搜索只给后端筛得了的两项', () => {
    expect(runStatusLabel(t, 'Running')).toBe('maintenance.jobs.run_running')
    expect(runStatusLabel(t, 'Pending')).toBe('maintenance.jobs.run_pending')
    expect([
      'Success',
      'Failed',
      'Running',
      'Paused',
      'Pending',
    ].map(s => runStatusTone(s as never))).toEqual([
      'success',
      'danger',
      'warning',
      'neutral',
      'info',
    ])
    expect(runStatusOptions(t).map(option => option.value)).toEqual(['Running', 'Paused'])
  })
})

describe('任务调度：列表行', () => {
  it('分组取作业名第一段，触发类型取第一个触发器，已执行为各触发器触发次数之和，上次执行取上次结果的开始时间', () => {
    const row = toJobRow(job())
    expect(row).toMatchObject({
      group: 'auditing',
      kind: 'Cron',
      runState: 'Success',
      executedCount: 14,
      lastRunAt: '2026-10-30T03:00:00Z',
    })
    expect(toJobRow(job({ triggers: [], last: null }))).toMatchObject({
      kind: null,
      executedCount: 0,
      lastRunAt: null,
      runState: 'Pending',
    })
    expect(jobGroup('cleanup')).toBeNull()
    expect(jobGroup('.hidden')).toBeNull()
  })

  it('触发类型的四个文案：手动即立即执行、一次性即定时执行、间隔即循环执行', () => {
    expect(kindOptions(t)).toEqual([
      { label: 'maintenance.jobs.trigger_immediate', value: 'Manual' },
      { label: 'maintenance.jobs.trigger_schedule', value: 'Once' },
      { label: 'maintenance.jobs.trigger_recurring', value: 'Interval' },
      { label: 'maintenance.jobs.trigger_cron', value: 'Cron' },
    ])
    expect(kindLabel(t, null)).toBe('-')
    expect(enabledLabel(t, true)).toBe('common.statuses.disabled')
    expect(statusOptions(t)).toEqual([
      { label: 'common.statuses.enabled', value: 'false' },
      { label: 'common.statuses.disabled', value: 'true' },
    ])
  })
})

describe('任务调度：列表筛选', () => {
  it('触发类型多选，启停按值精确匹配；运行中换成 running eq true；排序原样下发', () => {
    const request = toJobsRequest({
      page: 2,
      pageSize: 20,
      filters: {
        keyword: ' audit ',
        kind: ['Cron', 'Interval'],
        paused: 'false',
        runState: 'Running',
      },
      conditionFilters: [
        {
          field: 'kind',
          operator: QueryOperator.In,
          values: ['Cron', 'Interval'],
        },
      ],
      sorts: [
        { field: 'nextRunAt', order: 'asc' },
        { field: 'lastRunAt', order: 'desc' },
      ],
    })
    expect(request).toEqual({
      page: { index: 2, size: 20 },
      keyword: 'audit',
      filters: [
        { field: 'kind', operator: 'in', value: 'Cron,Interval' },
        { field: 'paused', operator: 'eq', value: 'false' },
        { field: 'running', operator: 'eq', value: 'true' },
      ],
      sorts: [
        { field: 'nextRunAt', descending: false },
        { field: 'lastRunAt', descending: true },
      ],
    })
  })

  it('已暂停即暂停且不在运行；没选不加条件；认不出的值直接报错而不是静默丢掉', () => {
    expect(runStatusFilters('Paused')).toEqual([
      { field: 'paused', operator: 'eq', value: 'true' },
      { field: 'running', operator: 'eq', value: 'false' },
    ])
    expect(runStatusFilters('')).toEqual([])
    expect(runStatusFilters(undefined)).toEqual([])
    expect(() => runStatusFilters('Success')).toThrow()
    expect(toJobsRequest({
      page: 1,
      pageSize: 10,
      filters: { runState: null },
    }).filters).toEqual([])
  })
})

describe('任务调度：资源', () => {
  it('分页：POST jobs:list，结果换成列表行与 SchemaPage 的分页', async () => {
    const calls = stub({
      items: [
        job(),
      ],
      total: 1,
      page: { index: 1, size: 20 },
    })
    const result = await jobResource().page!({
      page: 1,
      pageSize: 20,
      filters: { paused: 'true' },
      conditionFilters: [],
      sorts: [],
    })
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/jobs:list',
      body: {
        page: { index: 1, size: 20 },
        filters: [
          { field: 'paused', operator: 'eq', value: 'true' },
        ],
        sorts: [],
        keyword: null,
      },
    })
    expect(result.items[0]).toMatchObject({ name: 'auditing.retention', group: 'auditing', executedCount: 14 })
    expect(result.page.totalCount).toBe(1)
  })

  it('启用即恢复、停用即暂停（按作业名批量）；逐项失败带着原因抛出，未知码原样', async () => {
    const calls = stub(
      {
        succeeded: ['auditing.retention'],
        failed: [],
      },
      {
        succeeded: ['auditing.retention'],
        failed: [],
      },
      {
        succeeded: [],
        failed: [
          { id: 'gone.job', code: 'MAINTENANCE_NOTFOUND_001', message: 'MAINTENANCE_NOTFOUND_001 的原因' },
        ],
      },
    )
    const resource = jobResource()
    await resource.updateStatus!('auditing.retention', true)
    await resource.updateStatus!('auditing.retention', false)
    await expect(resource.updateStatus!('gone.job', false)).rejects.toThrow('MAINTENANCE_NOTFOUND_001 的原因')
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/jobs:resume',
      body: {
        ids: ['auditing.retention'],
      },
    })
    expect(calls[1]).toMatchObject({
      method: 'POST',
      url: '/api/jobs:pause',
      body: {
        ids: ['auditing.retention'],
      },
    })
    expect(calls[2]).toMatchObject({
      method: 'POST',
      url: '/api/jobs:pause',
      body: {
        ids: ['gone.job'],
      },
    })
  })

  it('详情按作业名取；立即执行按作业名排进一次性触发器，返回触发器名', async () => {
    const calls = stub(job({ runningCount: 1 }), { trigger: 'manual-2' })
    const detail = await getJob('auditing.retention')
    expect(detail.runState).toBe('Running')
    expect(await triggerJob('auditing.retention')).toBe('manual-2')
    expect(calls[0]).toMatchObject({ method: 'GET', url: '/api/jobs/auditing.retention' })
    expect(calls[1]).toMatchObject({ method: 'POST', url: '/api/jobs/auditing.retention:trigger' })
  })
})

describe('任务调度：登记来源与作业类型筛选', () => {
  it('登记来源三种（已改计划即代码登记后在运行时改过计划），语气中性 / 蓝 / 黄；搜索可以多选', () => {
    expect(sourceOptions(t)).toEqual([
      { label: 'maintenance.jobs.sources.code', value: 'Code' },
      { label: 'maintenance.jobs.sources.runtime', value: 'Runtime' },
      { label: 'maintenance.jobs.sources.overridden', value: 'Overridden' },
    ])
    expect(sourceLabel(t, 'Overridden')).toBe('maintenance.jobs.sources.overridden')
    expect((['Code', 'Runtime', 'Overridden'] as const).map(sourceTone)).toEqual(['neutral', 'info', 'warning'])
    expect(toJobsRequest({
      page: 1,
      pageSize: 20,
      filters: {
        source: ['Runtime', 'Overridden'],
      },
      conditionFilters: [
        {
          field: 'source',
          operator: QueryOperator.In,
          values: ['Runtime', 'Overridden'],
        },
      ],
    }).filters).toEqual([
      { field: 'source', operator: 'in', value: 'Runtime,Overridden' },
    ])
  })

  it('新建作业的类型候选取自 GET jobs:types：第一行名称，第二行登记键，没配名称的只写登记键', async () => {
    const calls = stub({
      items: [
        { key: 'auditing.retention', title: '日志保留清理' },
        { key: 'plugin.sync', title: null },
      ],
    })
    expect(await loadJobTypeOptions()).toEqual([
      { label: '日志保留清理', value: 'auditing.retention', description: 'auditing.retention' },
      { label: 'plugin.sync', value: 'plugin.sync' },
    ])
    expect(calls[0]).toMatchObject({ method: 'GET', url: '/api/jobs:types', body: undefined })
  })

  it('筛选框里的作业类型写名称、按登记键筛，没配名称的写登记键', async () => {
    stub({
      items: [
        { key: 'auditing.retention', title: '日志保留清理' },
        { key: 'plugin.sync', title: null },
      ],
    })
    expect(await loadJobTypeFilterOptions()).toEqual([
      { label: '日志保留清理', value: 'auditing.retention' },
      { label: 'plugin.sync', value: 'plugin.sync' },
    ])
  })

  it('作业类型多选合成 jobType in（逗号分隔），单选一个也走 in；多选的原始值不再按 eq 重复下发', () => {
    const request = toJobsRequest({
      page: 1,
      pageSize: 20,
      filters: {
        jobType: ['auditing.retention', 'files.expire-uploads'],
      },
      conditionFilters: [
        {
          field: 'jobType',
          operator: QueryOperator.In,
          values: ['auditing.retention', 'files.expire-uploads'],
        },
      ],
    })
    expect(request.filters).toEqual([
      { field: 'jobType', operator: 'in', value: 'auditing.retention,files.expire-uploads' },
    ])
    expect(toJobsRequest({
      page: 1,
      pageSize: 20,
      filters: {},
      conditionFilters: [
        {
          field: 'jobType',
          operator: QueryOperator.In,
          values: ['auditing.retention'],
        },
      ],
    }).filters)
      .toEqual([
        { field: 'jobType', operator: 'in', value: 'auditing.retention' },
      ])
  })
})

describe('任务调度：修改计划', () => {
  const INTERVAL = {
    name: 'default',
    schedule: 'every 00:05:00',
    kind: 'Interval' as const,
    cron: null,
    intervalSeconds: 300,
    timeZone: null,
    state: 'Waiting' as const,
    nextFireAt: null,
    previousFireAt: null,
    fireCount: 0,
    error: null,
  }

  it('只能改唯一一个计划触发器的计划；恢复代码计划只对已改计划的作业', () => {
    // 立即执行排进的临时触发器（manual-）不算
    expect(activeTriggerCount(job())).toBe(1)
    expect(canReschedule(job())).toBe(true)
    expect(canReschedule(job({
      triggers: [
        INTERVAL,
        { ...INTERVAL, name: 'nightly' },
      ],
    }))).toBe(false)
    expect(canReschedule(job({
      triggers: [INTERVAL],
    }))).toBe(true)
    expect(canReschedule(job({ triggers: [] }))).toBe(true)
    // 故障恢复与等待重试排进的同样不算
    const transient = job({
      triggers: [
        INTERVAL,
        { ...INTERVAL, name: 'recovery-0199' },
        { ...INTERVAL, name: 'retry-0199' },
      ],
    })
    expect(activeTriggerCount(transient)).toBe(1)
    expect(canReschedule(transient)).toBe(true)
    expect(canRestore(job({ source: 'Overridden' }))).toBe(true)
    expect(canRestore(job({ source: 'Code' }))).toBe(false)
    expect(canRestore(job({ source: 'Runtime' }))).toBe(false)
  })

  it('弹窗初值：Cron 触发器拆成表达式与时区，其余取计划写法，没有触发器为空', () => {
    const cron = {
      ...INTERVAL,
      schedule: 'cron 0 0 3 * * ? tz=Asia/Shanghai',
      kind: 'Cron' as const,
      cron: '0 0 3 * * ?',
      intervalSeconds: null,
      timeZone: 'Asia/Shanghai',
    }
    expect(scheduleFormOf(job({
      triggers: [cron],
    }))).toEqual({ expression: '0 0 3 * * ?', timeZone: 'Asia/Shanghai' })
    expect(scheduleFormOf(job({
      triggers: [
        { ...cron, timeZone: null },
      ],
    }))).toEqual({ expression: '0 0 3 * * ?', timeZone: '' })
    expect(scheduleFormOf(job({
      triggers: [INTERVAL],
    }))).toEqual({ expression: 'every 00:05:00', timeZone: '' })
    expect(scheduleFormOf(job({ triggers: [] }))).toEqual({ expression: '', timeZone: '' })
  })

  it('临时触发器排在前面：触发类型与弹窗初值仍取计划的那一个，只有临时的算没有计划', () => {
    const manual = {
      ...INTERVAL,
      name: 'manual-1',
      kind: 'Once' as const,
      schedule: 'once 2026-10-31T00:00:00Z',
    }
    const mixed = job({
      triggers: [manual, INTERVAL],
    })
    expect(toJobRow(mixed).kind).toBe('Interval')
    expect(scheduleFormOf(mixed)).toEqual({ expression: 'every 00:05:00', timeZone: '' })
    const none = job({
      triggers: [manual],
    })
    expect(toJobRow(none).kind).toBeNull()
    expect(scheduleFormOf(none)).toEqual({ expression: '', timeZone: '' })
  })

  it('请求：作业名进路由值，计划去空白，时区留空即 null（后端按 UTC）', () => {
    expect(toRescheduleRequest('auditing.retention', {
      expression: ' 0 0 3 * * ? ',
      timeZone: ' Asia/Shanghai ',
      ...blankRetry(),
    })).toEqual({
      id: 'auditing.retention',
      expression: '0 0 3 * * ?',
      timeZone: 'Asia/Shanghai',
      timeoutSeconds: null,
      maxRetries: null,
    })
    expect(toRescheduleRequest('auditing.retention', {
      expression: 'every 00:05:00',
      timeZone: '  ',
      ...blankRetry(),
    })).toEqual({
      id: 'auditing.retention',
      expression: 'every 00:05:00',
      timeZone: null,
      timeoutSeconds: null,
      maxRetries: null,
    })
  })

  it('保存：POST jobs/{id}:reschedule，请求体是计划、时区、重试与时限，返回改后的作业（已改计划）', async () => {
    const changed = job({
      source: 'Overridden',
      triggers: [
        {
          ...INTERVAL,
          schedule: 'cron 0 0 3 * * ? tz=Asia/Shanghai',
          kind: 'Cron',
          cron: '0 0 3 * * ?',
          intervalSeconds: null,
          timeZone: 'Asia/Shanghai',
        },
      ],
    })
    const calls = stub(changed)
    const retry = {
      timeoutSeconds: 120,
      maxRetries: 3,
      retryDelaySeconds: 30,
      retryBackoff: 'Exponential' as const,
      retryMaxDelaySeconds: 600,
    }
    const row = await rescheduleJob('auditing.retention', { expression: '0 0 3 * * ?', timeZone: 'Asia/Shanghai', ...retry })
    expect(calls[0]).toEqual({
      method: 'POST',
      url: '/api/jobs/auditing.retention:reschedule',
      body: { expression: '0 0 3 * * ?', timeZone: 'Asia/Shanghai', ...retry },
    })
    expect(row).toMatchObject({
      name: 'auditing.retention',
      source: 'Overridden',
      kind: 'Cron',
      group: 'auditing',
    })
  })

  it('保存失败（计划写错）原样抛出后端的问题详情，由弹窗提示', async () => {
    configureRequest({
      baseUrl: '',
      getToken: () => 't',
      fetch: (async () => new Response(JSON.stringify({ status: 400, code: 'MAINTENANCE_VALIDATION_002', detail: '计划写错了' }), {
        status: 400,
        headers: { 'Content-Type': 'application/problem+json' },
      })) as unknown as typeof fetch,
    })
    await expect(rescheduleJob('auditing.retention', {
      expression: 'nope',
      timeZone: '',
      ...blankRetry(),
    })).rejects.toMatchObject({ code: 'MAINTENANCE_VALIDATION_002', detail: '计划写错了' })
  })

  it('预览：GET jobs:validate-schedule 带计划、时区与个数 5；时区留空不进查询串', async () => {
    const calls = stub(
      {
        schedule: 'cron 0 0 3 * * ? tz=Asia/Shanghai',
        kind: 'Cron',
        nextRuns: ['2026-10-30T19:00:00Z'],
      },
      { schedule: 'every 00:05:00', kind: 'Interval', nextRuns: [] },
    )
    expect(await previewSchedule({ expression: ' 0 0 3 * * ? ', timeZone: 'Asia/Shanghai' })).toEqual({
      schedule: 'cron 0 0 3 * * ? tz=Asia/Shanghai',
      kind: 'Cron',
      nextRuns: ['2026-10-30T19:00:00Z'],
    })
    await previewSchedule({ expression: 'every 00:05:00', timeZone: ' ' })
    const first = new URL(calls[0]!.url, 'http://host')
    expect(calls[0]!.method).toBe('GET')
    expect(first.pathname).toBe('/api/jobs:validate-schedule')
    expect(Object.fromEntries(first.searchParams)).toEqual({ expression: '0 0 3 * * ?', timeZone: 'Asia/Shanghai', count: '5' })
    expect(Object.fromEntries(new URL(calls[1]!.url, 'http://host').searchParams)).toEqual({ expression: 'every 00:05:00', count: '5' })
  })
})

describe('任务调度：新建与删除运行时作业', () => {
  it('间隔秒数与 every 写法互转：满一天带天数，不是 every 的写法为空', () => {
    expect(intervalExpression(90)).toBe('every 00:01:30')
    expect(intervalExpression(90061)).toBe('every 1.01:01:01')
    expect(intervalSecondsOf('every 1.01:01:01')).toBe(90061)
    expect(intervalSecondsOf('every 00:00:30 x3')).toBe(30)
    expect(intervalSecondsOf('0 0 3 * * ?')).toBeNull()
  })

  it('新建的请求：去空白，空的参数、说明与时区不填，不重试时只发时限与空的次数', () => {
    expect(toCreateRequest({
      name: ' reports.daily ',
      jobType: 'demo',
      expression: ' 0 0 3 * * ? ',
      timeZone: '',
      data: ' ',
      http: blankHttpCall(),
      allowConcurrent: true,
      description: '',
      ...blankRetry(),
    })).toEqual({
      name: 'reports.daily',
      jobType: 'demo',
      expression: '0 0 3 * * ?',
      timeZone: null,
      data: null,
      allowConcurrent: true,
      timeoutSeconds: null,
      maxRetries: null,
      description: null,
    })
  })

  it('新建提交前查出全部问题：必填、作业名文法、参数须是 JSON 对象、设了重试次数要填间隔', () => {
    const valid = {
      name: ' reports.daily ',
      jobType: 'demo',
      expression: 'every 00:05:00',
      timeZone: '',
      data: '{ "days": 7 }',
      http: blankHttpCall(),
      allowConcurrent: false,
      description: '',
      ...blankRetry(),
    }
    expect(problemsOf(jobCreateProblems(t, valid))).toEqual({})
    expect(problemsOf(jobCreateProblems(t, { ...valid, data: ' ' }))).toEqual({})
    expect(problemsOf(jobCreateProblems(t, {
      ...valid,
      name: ' ',
      jobType: '',
      expression: '',
      maxRetries: 3,
      retryDelaySeconds: null,
    }))).toEqual({
      name: 'common.messages.field_required:{"field":"maintenance.jobs.task_code"}',
      jobType: 'common.messages.field_required:{"field":"maintenance.jobs.job_type"}',
      expression: 'maintenance.jobs.expression_required',
      retryDelaySeconds: 'common.messages.field_required:{"field":"maintenance.jobs.retry_delay_label"}',
    })
    for (const name of [
      'Reports.daily',
      '.reports',
      'reports daily',
      'a'.repeat(129),
    ])
      expect(problemsOf(jobCreateProblems(t, { ...valid, name }))).toEqual({ name: 'maintenance.jobs.name_invalid' })
    expect(problemsOf(jobCreateProblems(t, { ...valid, name: `a${'.'.repeat(127)}` }))).toEqual({})
    for (const data of [
      '[1, 2]',
      'null',
      '7',
      '"text"',
    ])
      expect(problemsOf(jobCreateProblems(t, { ...valid, data }))).toEqual({ data: 'common.input_problems.json_object' })
    expect(problemsOf(jobCreateProblems(t, { ...valid, data: '{ days: 7 }' }))).toEqual({ data: 'common.input_problems.json' })
  })

  it('hTTP 调用的参数：密钥请求头进 secretHeaders，空行与留空的项不写，GET 与 HEAD 不带请求体', () => {
    const form = {
      ...blankHttpCall(),
      url: ' https://example.com/hook ',
      method: 'POST' as const,
      headers: [
        { name: ' X-Trace ', value: 'abc', secret: false },
        { name: 'Authorization', value: 'Bearer t', secret: true },
        { name: '', value: '', secret: false },
      ],
      body: '{"a":1}',
      timeoutSeconds: 10,
    }
    expect(JSON.parse(httpCallData(form))).toEqual({
      url: 'https://example.com/hook',
      method: 'POST',
      headers: { 'X-Trace': 'abc' },
      secretHeaders: { Authorization: 'Bearer t' },
      body: '{"a":1}',
      timeoutSeconds: 10,
    })
    expect(JSON.parse(httpCallData({
      ...form,
      method: 'GET',
      headers: [],
      body: '{"a":1}',
      timeoutSeconds: null,
    }))).toEqual({
      url: 'https://example.com/hook',
      method: 'GET',
    })
  })

  it('hTTP 请求体按 JSON 发的要是合法 JSON：没写 Content-Type 即 JSON，写了的看类型，不带请求体的方法不查', () => {
    /** 给定内容类型与请求体时报的问题 */
    const bodyProblem = (contentType: null | string, body: string, method: 'GET' | 'POST' = 'POST') => problemsOf(httpCallProblems(t, {
      ...blankHttpCall(),
      url: 'https://example.com/hook',
      method,
      headers: contentType === null
        ? []
        : [
            { name: 'content-type', value: contentType, secret: false },
          ],
      body,
    }))
    const broken = { httpBody: 'common.input_problems.json' }
    expect(bodyProblem(null, '{"a":1}')).toEqual({})
    expect(bodyProblem(null, '')).toEqual({})
    expect(bodyProblem(null, 'a=1')).toEqual(broken)
    expect(bodyProblem('application/json; charset=utf-8', 'a=1')).toEqual(broken)
    expect(bodyProblem('application/cloudevents+json', 'a=1')).toEqual(broken)
    expect(bodyProblem('application/x-www-form-urlencoded', 'a=1')).toEqual({})
    expect(bodyProblem(null, 'a=1', 'GET')).toEqual({})
  })

  it('hTTP 调用提交前校验地址与请求头，新建时代替参数 JSON 的校验并拼成参数', () => {
    const valid = {
      ...blankHttpCall(),
      url: 'https://example.com/hook',
    }
    expect(problemsOf(httpCallProblems(t, valid))).toEqual({})
    expect(problemsOf(httpCallProblems(t, { ...valid, url: ' ' }))).toEqual({
      httpUrl: 'common.messages.field_required:{"field":"maintenance.jobs.http.url"}',
    })
    for (const url of ['ftp://example.com', 'example.com/hook', 'https://u:p@example.com'])
      expect(problemsOf(httpCallProblems(t, { ...valid, url }))).toEqual({ httpUrl: 'maintenance.jobs.http.url_invalid' })
    for (const headers of [
      [
        { name: '', value: 'x', secret: false },
      ],
      [
        { name: 'X Bad', value: 'x', secret: false },
      ],
      [
        { name: 'X-Ok', value: 'a\nb', secret: true },
      ],
    ])
      expect(problemsOf(httpCallProblems(t, { ...valid, headers }))).toEqual({ httpHeaders: 'maintenance.jobs.http.header_invalid' })
    expect(problemsOf(httpCallProblems(t, {
      ...valid,
      headers: [
        { name: 'X-A', value: '1', secret: false },
        { name: 'x-a', value: '2', secret: true },
      ],
    }))).toEqual({
      httpHeaders: 'maintenance.jobs.http.header_duplicate',
    })

    const form = {
      name: 'hooks.daily',
      jobType: HTTP_CALL_JOB_TYPE,
      expression: 'every 01:00:00',
      timeZone: '',
      data: 'not json',
      http: { ...valid, url: '' },
      allowConcurrent: false,
      description: '',
      ...blankRetry(),
    }
    expect(problemsOf(jobCreateProblems(t, form))).toEqual({
      httpUrl: 'common.messages.field_required:{"field":"maintenance.jobs.http.url"}',
    })
    expect(toCreateRequest({ ...form, http: valid }).data).toBe('{"url":"https://example.com/hook","method":"GET"}')
  })

  it('修改计划提交前查出全部问题：计划必填、设了重试次数要填间隔；计划写得对不对交给后端', () => {
    expect(problemsOf(rescheduleProblems(t, {
      expression: 'nope',
      timeZone: '',
      ...blankRetry(),
    }))).toEqual({})
    expect(problemsOf(rescheduleProblems(t, {
      expression: ' ',
      timeZone: 'Asia/Shanghai',
      ...blankRetry(),
      maxRetries: 2,
      retryDelaySeconds: null,
    }))).toEqual({
      expression: 'maintenance.jobs.expression_required',
      retryDelaySeconds: 'common.messages.field_required:{"field":"maintenance.jobs.retry_delay_label"}',
    })
  })

  it('重试与时限：固定间隔不发等待上限；设了次数没填间隔报在间隔下；改的初值取作业现在的设置', () => {
    const fixed = {
      ...blankRetry(),
      timeoutSeconds: 90,
      maxRetries: 2,
      retryDelaySeconds: 15,
      retryMaxDelaySeconds: 600,
    }
    expect(toCreateRequest({
      name: 'a.b',
      jobType: 'demo',
      expression: 'every 00:05:00',
      timeZone: '',
      data: '',
      http: blankHttpCall(),
      allowConcurrent: false,
      description: '',
      ...fixed,
    })).toMatchObject({
      timeoutSeconds: 90,
      maxRetries: 2,
      retryDelaySeconds: 15,
      retryBackoff: 'Fixed',
      retryMaxDelaySeconds: null,
    })
    expect(problemsOf(retryProblems(t, { ...fixed, retryDelaySeconds: null }))).toEqual({
      retryDelaySeconds: 'common.messages.field_required:{"field":"maintenance.jobs.retry_delay_label"}',
    })
    expect(problemsOf(retryProblems(t, { ...fixed, maxRetries: null, retryDelaySeconds: null }))).toEqual({})
    expect(problemsOf(retryProblems(t, fixed))).toEqual({})

    expect(retryFormOf(job())).toEqual(blankRetry())
    expect(retryFormOf(job({
      timeoutSeconds: 300,
      retry: {
        maxRetries: 5,
        delaySeconds: 10,
        backoff: 'Exponential',
        maxDelaySeconds: 3600,
      },
    }))).toEqual({
      timeoutSeconds: 300,
      maxRetries: 5,
      retryDelaySeconds: 10,
      retryBackoff: 'Exponential',
      retryMaxDelaySeconds: 3600,
    })
    expect(backoffOptions(t).map(option => option.value)).toEqual(['Fixed', 'Exponential'])
  })

  it('详情里的重试策略与时限：不重试、不限，或次数加可读的等待', () => {
    expect(retryText(t, job())).toBe('maintenance.jobs.no_retry')
    expect(timeoutText(t, job())).toBe('maintenance.jobs.no_timeout')
    expect(timeoutText(t, job({ timeoutSeconds: 90 }))).toBe('maintenance.caches.units.minute:{"n":1} maintenance.caches.units.second:{"n":30}')
    expect(retryText(t, job({
      retry: {
        maxRetries: 3,
        delaySeconds: 60,
        backoff: 'Fixed',
        maxDelaySeconds: null,
      },
    }))).toMatch(/^maintenance\.jobs\.retry_fixed_value:\{"count":3,"delay":"maintenance\.caches\.units\.minute/)
    expect(retryText(t, job({
      retry: {
        maxRetries: 3,
        delaySeconds: 60,
        backoff: 'Exponential',
        maxDelaySeconds: null,
      },
    }))).toMatch(/^maintenance.jobs.retry_exponential_value:/)
    expect(retryText(t, job({
      retry: {
        maxRetries: 3,
        delaySeconds: 60,
        backoff: 'Exponential',
        maxDelaySeconds: 3600,
      },
    }))).toMatch(/^maintenance.jobs.retry_exponential_capped_value:.*"max":"maintenance.caches.units.hour/)
  })

  it('只有运行时登记的能删；删除走 DELETE jobs?ids=，代码登记的带着原因抛出', async () => {
    expect(canDelete({ source: 'Runtime' })).toBe(true)
    expect(canDelete({ source: 'Overridden' })).toBe(false)
    const calls = stub({
      succeeded: [],
      failed: [
        { id: 'auditing.retention', code: 'MAINTENANCE_CONFLICT_004', message: 'MAINTENANCE_CONFLICT_004 的原因' },
      ],
    })
    await expect(deleteJob('auditing.retention')).rejects.toThrow('MAINTENANCE_CONFLICT_004 的原因')
    expect(calls[0]).toMatchObject({ method: 'DELETE', url: '/api/jobs?ids=auditing.retention' })
  })
})

describe('任务调度：恢复代码计划', () => {
  it('按作业名批量 POST jobs:restore；全部成功不抛错', async () => {
    const calls = stub({
      succeeded: ['auditing.retention'],
      failed: [],
    })
    await restoreJobs(['auditing.retention'])
    expect(calls[0]).toEqual({
      method: 'POST',
      url: '/api/jobs:restore',
      body: {
        ids: ['auditing.retention'],
      },
    })
  })

  it('没有代码定义与作业不存在时带着原因抛出', async () => {
    stub({
      succeeded: [],
      failed: [
        { id: 'runtime.job', code: 'SCHEDULING_NOTFOUND_005', message: 'SCHEDULING_NOTFOUND_005 的原因' },
        { id: 'gone.job', code: 'MAINTENANCE_NOTFOUND_001', message: 'MAINTENANCE_NOTFOUND_001 的原因' },
      ],
    })
    await expect(restoreJobs(['runtime.job', 'gone.job'])).rejects.toThrow('SCHEDULING_NOTFOUND_005 的原因; MAINTENANCE_NOTFOUND_001 的原因')
  })
})

describe('任务调度：执行日志', () => {
  const NO_FILTERS = {
    state: null,
    failed: null,
    triggerName: '',
    node: '',
    keyword: '',
  } as const

  it('按作业过滤，状态单选，关键字去空白，留空不下发', () => {
    expect(toJobRunsRequest({
      ...NO_FILTERS,
      job: 'auditing.retention',
      page: 3,
      pageSize: 10,
      state: 'Failed',
      keyword: ' node-a ',
    })).toEqual({
      page: { index: 3, size: 10 },
      filters: [
        { field: 'job', operator: 'eq', value: 'auditing.retention' },
        { field: 'state', operator: 'eq', value: 'Failed' },
      ],
      sorts: [],
      keyword: 'node-a',
    })
    expect(toJobRunsRequest({
      ...NO_FILTERS,
      job: 'a.b',
      page: 1,
      pageSize: 10,
      keyword: ' ',
    })).toMatchObject({
      filters: [
        { field: 'job', operator: 'eq', value: 'a.b' },
      ],
      keyword: null,
    })
  })

  it('是否出错按 failed eq true / false 下发，触发器名与节点去空白后精确匹配，留空不下发', () => {
    expect(toJobRunsRequest({
      ...NO_FILTERS,
      job: 'a.b',
      page: 1,
      pageSize: 10,
      failed: true,
      triggerName: ' manual-2 ',
      node: ' node-a ',
    }).filters).toEqual([
      { field: 'job', operator: 'eq', value: 'a.b' },
      { field: 'failed', operator: 'eq', value: 'true' },
      { field: 'triggerName', operator: 'eq', value: 'manual-2' },
      { field: 'node', operator: 'eq', value: 'node-a' },
    ])
    expect(toJobRunsRequest({
      ...NO_FILTERS,
      job: 'a.b',
      page: 1,
      pageSize: 10,
      failed: false,
      triggerName: '  ',
      node: '',
    }).filters).toEqual([
      { field: 'job', operator: 'eq', value: 'a.b' },
      { field: 'failed', operator: 'eq', value: 'false' },
    ])
    expect(runFailedOptions(t).map(option => option.value)).toEqual(['true', 'false'])
  })

  it('分页：POST job-runs:list 带上全部筛选，总数取后端给的真实总数并换成数字', async () => {
    const calls = stub({
      items: [RUN],
      total: '41',
      page: { index: 2, size: 10 },
    })
    const result = await listJobRuns({
      job: 'auditing.retention',
      page: 2,
      pageSize: 10,
      state: 'Succeeded',
      failed: false,
      triggerName: 'default',
      node: 'node-a',
      keyword: '',
    })
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/job-runs:list',
      body: {
        page: { index: 2, size: 10 },
        filters: [
          { field: 'job', operator: 'eq', value: 'auditing.retention' },
          { field: 'state', operator: 'eq', value: 'Succeeded' },
          { field: 'failed', operator: 'eq', value: 'false' },
          { field: 'triggerName', operator: 'eq', value: 'default' },
          { field: 'node', operator: 'eq', value: 'node-a' },
        ],
        keyword: null,
      },
    })
    expect(result).toEqual({
      items: [RUN],
      total: 41,
    })
  })

  it('耗时：不足一秒按毫秒、否则按秒两位，还在运行为 -；运行状态、触发方式与触发器状态的文案和语气', () => {
    expect(formatDuration(999)).toBe('999 ms')
    expect(formatDuration(1500)).toBe('1.50 s')
    expect(formatDuration(null)).toBe('-')
    expect(runStateLabel(t, 'Canceled')).toBe('maintenance.jobs.run_canceled')
    expect(runStateLabel(t, 'Lost')).toBe('maintenance.jobs.run_lost')
    expect([
      'Succeeded',
      'Failed',
      'Lost',
      'Running',
      'Canceled',
    ].map(s => runStateTone(s as never))).toEqual([
      'success',
      'danger',
      'danger',
      'warning',
      'neutral',
    ])
    expect(runTriggerLabel(t, 'Recovery')).toBe('maintenance.jobs.trigger_modes.recovery')
    expect(runTriggerLabel(t, 'Retry')).toBe('maintenance.jobs.trigger_modes.retry')
    expect(triggerStateTone('Error')).toBe('danger')
    expect(triggerStateTone('Blocked')).toBe('warning')
  })
})
