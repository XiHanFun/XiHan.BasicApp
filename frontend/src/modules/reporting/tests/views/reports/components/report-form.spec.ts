/**
 * 报表元数据表单（report-form.ts）的单元测试
 *
 * 锁定：新建要填编码与名称，明细表、分组报表与交叉表还要选数据集；入参去掉首尾空白、空分类与空备注写 null；
 * 只有全局作用域才写开放给租户；更新沿用详情的 id 与并发戳
 */
import type { ReportDetail } from '@/modules/reporting/views/reports/components/models'
import { describe, expect, it } from 'vitest'
import {
  createDefaultReportForm,
  isReportFormComplete,
  toReportCreateInput,
  toReportForm,
  toReportUpdateInput,
} from '@/modules/reporting/views/reports/components/report-form'

const detail = {
  id: '0193a0f4-0000-7000-8000-000000000001',
  isGlobal: true,
  reportCode: 'login-overview',
  reportName: '登录概况',
  categoryCode: 'security',
  bodyType: 'Dashboard',
  draftDirty: false,
  publishedVersion: 2,
  refreshSeconds: 60,
  allowTenantUse: true,
  status: 'Active',
  order: 10,
  remark: null,
  concurrencyStamp: 'stamp-1',
  createdAt: '2026-12-01T00:00:00Z',
  modifiedAt: null,
  draftJson: '{}',
} as unknown as ReportDetail

describe('isReportFormComplete', () => {
  it('编码与名称都要填', () => {
    const form = {
      ...createDefaultReportForm(),
      reportCode: '  ',
      reportName: '登录概况',
    }
    expect(isReportFormComplete(form, true)).toBe(false)
    expect(isReportFormComplete({ ...form, reportCode: 'login-overview' }, true)).toBe(true)
  })

  it('新建明细类报表要选数据集，看板不必', () => {
    const form = {
      ...createDefaultReportForm(),
      reportCode: 'users',
      reportName: '用户清单',
      bodyType: 'Table' as const,
    }
    expect(isReportFormComplete(form, true)).toBe(false)
    expect(isReportFormComplete({ ...form, datasetCode: 'identity.users' }, true)).toBe(true)
    expect(isReportFormComplete({ ...form, bodyType: 'Dashboard' }, true)).toBe(true)
    expect(isReportFormComplete(form, false)).toBe(true)
  })
})

describe('toReportCreateInput', () => {
  it('去掉首尾空白，空分类与空备注写 null', () => {
    const form = {
      ...createDefaultReportForm(),
      reportCode: ' users ',
      reportName: ' 用户清单 ',
      remark: '  ',
      allowTenantUse: true,
    }
    expect(toReportCreateInput(form, '{"x":1}', { globalMode: false })).toEqual({
      reportCode: 'users',
      reportName: '用户清单',
      draftJson: '{"x":1}',
      categoryCode: null,
      refreshSeconds: null,
      allowTenantUse: false,
      status: 'Active',
      order: 100,
      remark: null,
    })
  })

  it('全局作用域才写开放给租户', () => {
    const form = {
      ...createDefaultReportForm(),
      reportCode: 'users',
      reportName: '用户清单',
      allowTenantUse: true,
    }
    expect(toReportCreateInput(form, '{}', { globalMode: true }).allowTenantUse).toBe(true)
  })
})

describe('toReportUpdateInput', () => {
  it('沿用详情的 id 与并发戳，回填的表单原样写回', () => {
    expect(toReportUpdateInput(detail, toReportForm(detail), '{"y":2}', { globalMode: true })).toEqual({
      id: detail.id,
      concurrencyStamp: 'stamp-1',
      reportName: '登录概况',
      draftJson: '{"y":2}',
      categoryCode: 'security',
      refreshSeconds: 60,
      allowTenantUse: true,
      order: 10,
      remark: null,
    })
  })
})
