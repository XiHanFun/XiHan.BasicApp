/**
 * 数据集目录与报表定义的换算（datasets.ts）的单元测试
 *
 * 锁定：后端登记的数据集换成报表核心的数据集与同名报表参数；加入数据集时只补还没有的数据集与参数；
 * 移出数据集时还有卡片或视图在用的不移，交回调用方提示
 */
import type { ReportDatasetInfo, ReportDocument } from '~/reporting'
import { applyOperations } from '@xihan-report/core'
import { describe, expect, it } from 'vitest'
import { createReportDocument, datasetBindings, planAddDatasets, planRemoveDatasets, toDatasetSchema, toReportParameters, validateReport } from '~/reporting'

const users: ReportDatasetInfo = {
  code: 'identity.users',
  name: '用户',
  scope: 'Both',
  fields: [
    { name: 'userName', type: 'string', title: '用户名' },
    { name: 'status', type: 'string', title: '状态' },
    { name: 'createdAt', type: 'datetime', title: '创建时间' },
  ],
  parameters: [
    {
      name: 'status',
      type: 'string',
      title: '状态',
      required: false,
      multiple: false,
      options: ['Active', 'Disabled'],
    },
  ],
  timeRange: null,
  maxRows: 5000,
} as unknown as ReportDatasetInfo

const logins: ReportDatasetInfo = {
  code: 'auditing.login-logs',
  name: '登录日志',
  scope: 'Both',
  fields: [
    { name: 'userName', type: 'string', title: '用户名' },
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
    {
      name: 'status',
      type: 'string',
      title: '状态',
      required: false,
      multiple: false,
      options: null,
    },
  ],
  timeRange: null,
  maxRows: 5000,
} as unknown as ReportDatasetInfo

describe('数据集换算', () => {
  it('数据集编码作 id，字段照抄', () => {
    const schema = toDatasetSchema(users)
    expect(schema.id).toBe('identity.users')
    expect(schema.title).toBe('用户')
    expect(schema.fields.map(field => field.name)).toEqual(['userName', 'status', 'createdAt'])
  })

  it('数据集参数换成同名报表参数，候选项写成 value', () => {
    const [status] = toReportParameters(users)
    expect(status?.name).toBe('status')
    expect(status?.options).toEqual([
      { value: 'Active' },
      { value: 'Disabled' },
    ])
  })

  it('绑定把数据集参数接到同名报表参数', () => {
    expect(datasetBindings(logins)).toEqual({
      from: { parameter: 'from' },
      status: { parameter: 'status' },
    })
  })
})

describe('加入数据集', () => {
  it('只补还没有的数据集与参数，结果仍是合法的报表', () => {
    const document = createReportDocument({
      id: 'demo',
      title: '示例',
      bodyType: 'Table',
      dataset: users,
    })
    const operations = planAddDatasets(document, [users, logins])

    expect(operations.map(operation => operation.type)).toEqual(['addDataset', 'addParameter'])
    const next = applyOperations(document, operations).document as ReportDocument
    expect(next.datasets.map(dataset => dataset.id)).toEqual(['identity.users', 'auditing.login-logs'])
    expect((next.parameters ?? []).map(parameter => parameter.name)).toEqual(['status', 'from'])
    expect(validateReport(next).filter(issue => issue.severity === 'error')).toEqual([])
  })
})

describe('移出数据集', () => {
  it('主体在用的数据集不移，没在用的移出', () => {
    const document = applyOperations(
      createReportDocument({
        id: 'demo',
        title: '示例',
        bodyType: 'Table',
        dataset: users,
      }),
      planAddDatasets(createReportDocument({
        id: 'demo',
        title: '示例',
        bodyType: 'Table',
        dataset: users,
      }), [logins]),
    ).document as ReportDocument

    const plan = planRemoveDatasets(document, ['identity.users', 'auditing.login-logs', 'missing'])

    expect(plan.inUse).toEqual(['identity.users'])
    const next = applyOperations(document, plan.operations).document as ReportDocument
    expect(next.datasets.map(dataset => dataset.id)).toEqual(['identity.users'])
  })
})
