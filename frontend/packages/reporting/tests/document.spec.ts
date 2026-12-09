/**
 * 报表定义的读入、新建与校验（document.ts）以及主体取数（export.ts 的 bodyDatasetRequest）的单元测试
 *
 * 锁定：不是当前格式的定义明确报错、不换成空白；四种主体的起点定义都通过报表核心的校验；
 * 后端种子里的示例报表按同一套规则校验通过、计算字段把原值显示成中文；主体的参数按绑定从报表参数解析
 */
import type { ReportDatasetInfo } from '~/reporting'
import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { applyCalculatedFields } from '@xihan-report/core'
import { describe, expect, it } from 'vitest'
import { bodyDatasetRequest, createReportDocument, parseReportJson, reportExpressionEngine, ReportFormatError, validateReport } from '~/reporting'

const logins: ReportDatasetInfo = {
  code: 'auditing.login-logs',
  name: '登录日志',
  scope: 'Both',
  fields: [
    { name: 'userName', type: 'string', title: '用户名' },
    { name: 'eventType', type: 'string', title: '事件' },
    { name: 'loginAt', type: 'datetime', title: '登录时间' },
  ],
  parameters: [
    {
      name: 'from',
      type: 'date',
      title: '起始日期',
      required: false,
      multiple: false,
      options: null,
    },
  ],
  timeRange: null,
  maxRows: 5000,
} as unknown as ReportDatasetInfo

const errors = (document: unknown) => validateReport(document).filter(issue => issue.severity === 'error')

describe('parseReportJson', () => {
  it('jSON 无效时报 ReportFormatError，带报表编码', () => {
    expect(() => parseReportJson('{', 'demo')).toThrow(ReportFormatError)
    try {
      parseReportJson('{', 'demo')
    }
    catch (error) {
      expect((error as ReportFormatError).reportCode).toBe('demo')
    }
  })

  it('不是当前格式时报错，不换成空白', () => {
    expect(() => parseReportJson(JSON.stringify({ schemaVersion: 99, datasets: [], body: {} }))).toThrow(ReportFormatError)
    expect(() => parseReportJson(JSON.stringify({ schemaVersion: 1, body: {} }))).toThrow(ReportFormatError)
  })
})

describe('createReportDocument', () => {
  it.each([
    'Table',
    'Group',
    'Crosstab',
    'Dashboard',
  ] as const)('%s 的起点定义通过校验', (bodyType) => {
    const document = createReportDocument({
      id: 'demo',
      title: '示例',
      bodyType,
      dataset: logins,
    })
    expect(errors(document)).toEqual([])
    expect(document.datasets.map(dataset => dataset.id)).toEqual(['auditing.login-logs'])
    expect((document.parameters ?? []).map(parameter => parameter.name)).toEqual(['from'])
  })

  it('看板不选数据集时是空看板', () => {
    const document = createReportDocument({ id: 'demo', title: '示例', bodyType: 'Dashboard' })
    expect(document.body.type).toBe('dashboard')
    expect(document.datasets).toEqual([])
    expect(errors(document)).toEqual([])
  })
})

describe('后端种子里的示例报表', () => {
  const folder = join(__dirname, '..', '..', '..', '..', 'backend', 'src', 'XiHan.BasicApp.Reporting', 'Seeds', 'Demo')
  const files = readdirSync(folder).filter(name => name.endsWith('.json'))

  it('至少有一份', () => {
    expect(files.length).toBeGreaterThan(0)
  })

  it.each(files)('%s 是当前格式且没有错误级问题', (name) => {
    const document = parseReportJson(readFileSync(join(folder, name), 'utf8'), name)
    expect(document.id).toBe(name.replace(/\.json$/, ''))
    expect(errors(document)).toEqual([])
  })

  /** 数据集交回枚举名与布尔值，示例报表用计算字段显示成中文；没列出的取值原样显示 */
  it.each([
    [
      'demo.users.json',
      { status: 'Active', isLocked: false },
      { statusText: '正常', lockedText: '否' },
    ],
    [
      'demo.users.json',
      { status: 'Locked', isLocked: true },
      { statusText: '锁定', lockedText: '是' },
    ],
    [
      'demo.login-overview.json',
      { event: 'Login' },
      { eventText: '登录' },
    ],
    [
      'demo.login-overview.json',
      { event: 'StepUp' },
      { eventText: '二次验证' },
    ],
    [
      'demo.login-overview.json',
      { event: 'Unlisted' },
      { eventText: 'Unlisted' },
    ],
    [
      'demo.workflow-instances.json',
      { status: 'Completed' },
      { statusText: '已完成' },
    ],
  ])('%s 把 %o 显示成 %o', (name, row, expected) => {
    const document = parseReportJson(readFileSync(join(folder, name), 'utf8'), name)
    const [computed] = applyCalculatedFields([row], document.datasets[0]!, reportExpressionEngine())
    expect(computed).toMatchObject(expected)
  })
})

describe('bodyDatasetRequest', () => {
  it('明细主体的参数按绑定从报表参数解析', () => {
    const document = createReportDocument({
      id: 'demo',
      title: '示例',
      bodyType: 'Table',
      dataset: logins,
    })
    expect(bodyDatasetRequest(document, { from: '2026-12-01' })).toEqual({
      dataset: 'auditing.login-logs',
      parameters: { from: '2026-12-01' },
    })
  })

  it('看板没有单一的主体数据集', () => {
    const document = createReportDocument({
      id: 'demo',
      title: '示例',
      bodyType: 'Dashboard',
      dataset: logins,
    })
    expect(bodyDatasetRequest(document, {})).toBeUndefined()
  })
})
