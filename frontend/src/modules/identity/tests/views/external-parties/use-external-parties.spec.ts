import { describe, expect, it } from 'vitest'
import { categoryLabel, emptyPartyForm, isPartyFormComplete, toPartyPayload } from '@/modules/identity/views/external-parties/use-external-parties'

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

  it('新建要有编码，名称与类别都要填', () => {
    expect(isPartyFormComplete(emptyPartyForm())).toBe(false)
    expect(isPartyFormComplete({
      ...emptyPartyForm(),
      code: 'acme',
      name: 'Acme',
    })).toBe(false)
    expect(isPartyFormComplete({
      ...emptyPartyForm(),
      code: 'acme',
      name: 'Acme',
      category: 'partner',
    })).toBe(true)
    expect(isPartyFormComplete({
      id: 'p-1',
      code: '',
      name: 'Acme',
      category: 'partner',
      remark: '',
    })).toBe(true)
  })

  it('类别编码换成名称，没登记的原样显示', () => {
    const categories = [
      { code: 'partner', label: '合作方', homePath: null },
    ]
    expect(categoryLabel(categories, 'partner')).toBe('合作方')
    expect(categoryLabel(categories, 'vendor')).toBe('vendor')
  })
})
