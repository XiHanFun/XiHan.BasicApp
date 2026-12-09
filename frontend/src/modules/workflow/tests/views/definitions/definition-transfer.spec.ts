/**
 * 定义复制、导出与导入规则（definition-transfer.ts）的单元测试
 *
 * 锁定：复制的初值（原编码接 -copy、超长截原编码）、编码的文法校验、请求里去掉首尾空白与空名称不传；
 * 导入结果按全成、全败、部分成功给出提示，带第一个失败的定义名（没名字用序号）
 */
import type { ImportResult } from '@/modules/workflow/views/definitions/definition-transfer'
import { describe, expect, it } from 'vitest'
import { copyForm, copyProblems, importSummary, toCopyRequest } from '@/modules/workflow/views/definitions/definition-transfer'

/** 文案键带上参数原样返回，断言文案选择与参数而不依赖语言包 */
function t(key: string, named?: Record<string, unknown>) {
  return named
    ? `${key} ${JSON.stringify(named)}`
    : key
}

function result(succeeded: number, failed: ImportResult['failed']): ImportResult {
  return {
    succeeded: Array.from({ length: succeeded }, (_, index) => ({
      index,
      id: `id-${index}`,
      name: `flow-${index}`,
      version: 1,
    })),
    failed,
  }
}

describe('复制', () => {
  it('初值是原编码接 -copy，超长时截掉原编码的尾巴', () => {
    expect(copyForm('leave')).toEqual({ code: 'leave-copy', name: '' })
    const long = copyForm('a'.repeat(128)).code
    expect(long).toHaveLength(128)
    expect(long.endsWith('-copy')).toBe(true)
  })

  it('编码要合流程编码的文法', () => {
    expect(copyProblems(t, { code: ' leave-copy ', name: '' }).code).toBe(false)
    expect(copyProblems(t, { code: 'Leave Copy', name: '' }).code).toBe('workflow.definitions.code_invalid')
    expect(copyProblems(t, { code: '', name: '' }).code).toBe('workflow.definitions.code_invalid')
  })

  it('请求去掉首尾空白，名称空着不传', () => {
    expect(toCopyRequest('d1', { code: ' leave-copy ', name: '  ' })).toEqual({ id: 'd1', name: 'leave-copy', displayName: null })
    expect(toCopyRequest('d1', { code: 'leave-copy', name: ' 请假（副本） ' })).toEqual({ id: 'd1', name: 'leave-copy', displayName: '请假（副本）' })
  })
})

describe('导入结果的提示', () => {
  it('都建成了是成功', () => {
    expect(importSummary(t, result(2, []))).toEqual({ tone: 'success', text: 'workflow.definitions.msg_imported {"count":2}' })
  })

  it('部分成功是警告，带第一个失败的名字与原因', () => {
    const summary = importSummary(t, result(1, [
      {
        index: 1,
        name: 'bad',
        code: 'WORKFLOW_VALIDATION_001',
        message: '不合法',
      },
      {
        index: 2,
        name: 'worse',
        code: 'WORKFLOW_VALIDATION_001',
        message: '也不合法',
      },
    ]))
    expect(summary.tone).toBe('warning')
    expect(summary.text).toBe('workflow.definitions.msg_import_partial {"name":"bad","message":"不合法","ok":1,"failed":2}')
  })

  it('一个都没建成是失败，没名字的用序号', () => {
    expect(importSummary(t, result(0, [
      {
        index: 0,
        name: null,
        code: 'WORKFLOW_VALIDATION_001',
        message: '不合法',
      },
    ]))).toEqual({ tone: 'danger', text: 'workflow.definitions.msg_import_failed {"name":"#1","message":"不合法"}' })
  })
})
