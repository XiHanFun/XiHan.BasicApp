/**
 * 常用意见规则（approval-opinions.ts）的单元测试
 *
 * 锁定：点选的意见空着就填上、已有内容另起一行接上、已有这一行不重复；当前意见能否存成常用（空白、超长、已存过、到上限）；
 * 表单的必填与请求里去掉首尾空白、排序缺省 0
 */
import type { OpinionRow } from '@/modules/workflow/views/approvals/approval-opinions'
import { describe, expect, it } from 'vitest'
import { applyOpinion, canSaveOpinion, emptyOpinionForm, MAX_OPINIONS, opinionForm, opinionProblems, toOpinionRequest } from '@/modules/workflow/views/approvals/approval-opinions'

/** 原样返回文案键，断言文案选择而不依赖语言包 */
const t = (key: string) => key

function row(content: string, index = 0): OpinionRow {
  return {
    id: `id-${index}`,
    content,
    sort: index,
    createdAt: '2026-12-10T09:00:00+08:00',
  }
}

describe('把常用意见填进意见框', () => {
  it('空着就填上，空白也算空着', () => {
    expect(applyOpinion('', '同意')).toBe('同意')
    expect(applyOpinion('  \n', '同意')).toBe('同意')
  })

  it('已有内容另起一行接上，已有这一行的不重复', () => {
    expect(applyOpinion('金额已核对  ', '同意')).toBe('金额已核对\n同意')
    expect(applyOpinion('金额已核对\n同意', '同意')).toBe('金额已核对\n同意')
  })
})

describe('当前意见能否存成常用', () => {
  it('空白、超长、已存过的不能存', () => {
    expect(canSaveOpinion('   ', [])).toBe(false)
    expect(canSaveOpinion('x'.repeat(501), [])).toBe(false)
    expect(canSaveOpinion(' 同意 ', [
      row('同意'),
    ])).toBe(false)
    expect(canSaveOpinion('同意', [
      row('驳回'),
    ])).toBe(true)
  })

  it('到上限不能再存', () => {
    const full = Array.from({ length: MAX_OPINIONS }, (_, index) => row(`意见 ${index}`, index))
    expect(canSaveOpinion('新的一条', full)).toBe(false)
    expect(canSaveOpinion('新的一条', full.slice(1))).toBe(true)
  })
})

describe('编辑表单', () => {
  it('内容必填，请求去掉首尾空白、排序缺省 0', () => {
    expect(opinionProblems(t, emptyOpinionForm('  ')).content).toBe('workflow.opinions.content_required')
    expect(opinionProblems(t, emptyOpinionForm('同意')).content).toBe(false)
    expect(toOpinionRequest({ id: null, content: ' 同意 ', sort: null })).toEqual({ content: '同意', sort: 0 })
  })

  it('编辑时带出原有的内容与排序', () => {
    expect(opinionForm(row('同意', 3))).toEqual({ id: 'id-3', content: '同意', sort: 3 })
  })
})
