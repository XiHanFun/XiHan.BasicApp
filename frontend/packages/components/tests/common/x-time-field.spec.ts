/**
 * 一天里的时刻：两段（时、分）24 小时制，字段接线落在 role=group 的 Control 上，出错时标到它
 */
import { mount } from '@vue/test-utils'
import { XhFieldControl, XhFieldLabel, XhFieldRoot, XhTimeFieldRoot } from '@xihan-ui/vue'
import { describe, expect, it } from 'vitest'
import { h } from 'vue'
import XTimeField from '~/components/common/XTimeField.vue'
import { i18n } from '~/locales'

const withI18n = {
  plugins: [i18n],
}

describe('xTimeField', () => {
  it('值是 HH:mm，按 24 小时制只铺时与分两段', async () => {
    const wrapper = mount(XTimeField, {
      props: { value: '21:30' },
      global: withI18n,
    })
    const segments = wrapper.findAll('[data-part="segment"]')
    expect(segments.map(segment => segment.text())).toEqual(['21', '30'])

    wrapper.findComponent(XhTimeFieldRoot).vm.$emit('update:value', '08:05')
    expect(wrapper.emitted('update:value')).toEqual([
      ['08:05'],
    ])
  })

  it('放在字段里时标签与说明指到 role=group 的那一层，出错也标在它上', () => {
    const wrapper = mount({
      render: () => h(XhFieldRoot, { invalid: true }, () => [
        h(XhFieldLabel, () => '开始时间'),
        h(XhFieldControl, () => h(XTimeField, { value: '', name: 'start', invalid: true })),
      ]),
    }, { global: withI18n })
    const label = wrapper.find('label')
    const group = wrapper.find('[role="group"]')
    expect(group.attributes('id')).toBe(label.attributes('for'))
    expect(group.attributes('aria-labelledby')).toBe(label.attributes('id'))
    expect(group.attributes('name')).toBe('start')
    expect(group.attributes('aria-invalid')).toBe('true')
  })
})
