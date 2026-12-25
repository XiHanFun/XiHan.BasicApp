/**
 * 报表数据集交给导出中心：列取数据集的全部字段，带上取值形状与显示时区
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { exportTasks } from '~/contracts'
import { submitReportDatasetExport } from '~/reporting/export'
import { setDisplayTimeZone } from '~/utils'

vi.mock('~/contracts', () => ({
  exportTasks: {
    submit: vi.fn(async () => ({})),
  },
}))

afterEach(() => {
  setDisplayTimeZone('')
})

describe('submitReportDatasetExport', () => {
  it('时间字段声明成时间，时区取显示时区', async () => {
    setDisplayTimeZone('Asia/Tokyo')
    await submitReportDatasetExport({
      dataset: {
        code: 'auditing.login-logs',
        name: '登录日志',
        fields: [
          { name: 'userName', type: 'string', title: '登录名' },
          { name: 'day', type: 'date', title: '日期' },
          { name: 'loginAt', type: 'datetime', title: '登录时间' },
        ],
        parameters: [],
      } as never,
      parameters: { from: '2026-12-01' },
      taskName: '登录明细',
    })

    expect(vi.mocked(exportTasks.submit)).toHaveBeenCalledExactlyOnceWith({
      businessType: 'report-dataset-rows.list',
      taskName: '登录明细',
      scope: 'All',
      format: 'Xlsx',
      querySnapshot: JSON.stringify({
        datasetCode: 'auditing.login-logs',
        parameters: { from: '2026-12-01' },
      }),
      columns: [
        {
          key: 'userName',
          title: '登录名',
          valueMap: null,
          type: 'Text',
        },
        {
          key: 'day',
          title: '日期',
          valueMap: null,
          type: 'Date',
        },
        {
          key: 'loginAt',
          title: '登录时间',
          valueMap: null,
          type: 'DateTime',
        },
      ],
      timeZone: 'Asia/Tokyo',
    })
  })
})
