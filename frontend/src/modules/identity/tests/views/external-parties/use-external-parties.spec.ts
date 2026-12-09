import type { PartyForm } from '@/modules/identity/views/external-parties/use-external-parties'
import { describe, expect, it } from 'vitest'
import { categoryLabel, categoryOptions, emptyPartyForm, partyFormProblems, toPartyPayload } from '@/modules/identity/views/external-parties/use-external-parties'

function t(key: string, values?: Record<string, unknown>) {
  return `${key}${values
    ? JSON.stringify(values)
    : ''}`
}

/** 只留报了问题的字段 */
function problemsOf(form: PartyForm) {
  return Object.fromEntries(Object.entries(partyFormProblems(t, form)).filter(([, message]) => message))
}

describe('外部主体的表单', () => {
  it('新建带编码，修改不带编码；备注留空即不填', () => {
    expect(toPartyPayload({
      id: null,
      code: ' acme ',
      name: ' Acme ',
      category: 'partner',
      remark: ' ',
    })).toEqual({
      code: 'acme',
      name: 'Acme',
      category: 'partner',
      remark: null,
    })
    expect(toPartyPayload({
      id: 'p-1',
      code: 'acme',
      name: 'Acme',
      category: 'partner',
      remark: '大客户',
    })).toEqual({
      id: 'p-1',
      name: 'Acme',
      category: 'partner',
      remark: '大客户',
    })
  })

  it('新建要有编码，名称与类别都要填，提交时一次报出全部问题；修改不查编码', () => {
    expect(problemsOf(emptyPartyForm())).toEqual({
      code: 'common.messages.field_required{"field":"identity.external_parties.col_code"}',
      name: 'common.messages.field_required{"field":"identity.external_parties.col_name"}',
      category: 'common.messages.field_required{"field":"identity.external_parties.col_category"}',
    })
    expect(problemsOf({
      ...emptyPartyForm(),
      code: 'acme',
      name: ' ',
      category: 'partner',
    })).toEqual({
      name: 'common.messages.field_required{"field":"identity.external_parties.col_name"}',
    })
    expect(problemsOf({
      ...emptyPartyForm(),
      code: 'acme',
      name: 'Acme',
      category: 'partner',
    })).toEqual({})
    expect(problemsOf({
      id: 'p-1',
      code: '',
      name: 'Acme',
      category: 'partner',
      remark: '',
    })).toEqual({})
  })

  it('类别编码换成名称，字典里没有的原样显示', () => {
    const categories = [
      {
        code: 'partner',
        label: '合作方',
        homePath: null,
        disabled: false,
      },
    ]
    expect(categoryLabel(categories, 'partner')).toBe('合作方')
    expect(categoryLabel(categories, 'vendor')).toBe('vendor')
  })

  it('停用的类别在筛选里照常列出，表单里置灰', () => {
    const categories = [
      {
        code: 'partner',
        label: '合作方',
        homePath: '/partner/home',
        disabled: false,
      },
      {
        code: 'supplier',
        label: '供应商',
        homePath: null,
        disabled: true,
      },
    ]
    expect(categoryOptions(categories, false).map(option => option.disabled)).toEqual([false, false])
    expect(categoryOptions(categories, true)).toEqual([
      { label: '合作方', value: 'partner', disabled: false },
      { label: '供应商', value: 'supplier', disabled: true },
    ])
  })
})
