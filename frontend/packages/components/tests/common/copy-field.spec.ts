import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import { renderCopyField } from '~/components'

describe('renderCopyField', () => {
  it('摆出说明、只读的值与带图标的复制钮', () => {
    const wrapper = mount({
      render: () => renderCopyField('s3cret', 'Password for Bob', 'Copy'),
    })
    expect(wrapper.text()).toContain('Password for Bob')
    const input = wrapper.get('input').element
    expect(input.value).toBe('s3cret')
    expect(input.readOnly).toBe(true)
    const button = wrapper.get('button[aria-label="Copy"]')
    expect(button.findAllComponents({ name: 'Icon' }).length + button.findAll('svg').length).toBeGreaterThan(0)
  })
})
