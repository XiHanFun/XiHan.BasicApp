/**
 * OptionSourceField.vue：设计器属性面板里的「选项来源」
 *
 * 锁定：显示来源的名称，成组的第二行写组名与编码；清空交出 undefined；
 * 写着的来源已经没有了照样显示并说明，来源还没取回时不误报
 */
import { mount } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import OptionSourceField from '@/modules/forms/views/templates/components/OptionSourceField.vue'
import { XCombobox } from '~/components'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))

const SOURCES = [
  { source: 'users', name: '用户' },
  { source: 'dict:region', name: '地区', group: '字典' },
]

/** 挂上字段，取出里面的下拉 */
function setup(value: string | undefined, sources: typeof SOURCES | null = SOURCES) {
  const wrapper = mount(OptionSourceField, {
    props: { value, sources, label: '选项来源' },
  })
  return {
    wrapper,
    combobox: wrapper.getComponent(XCombobox),
  }
}

describe('选项来源', () => {
  it('列出能用的来源，字典带上编码', () => {
    const { wrapper, combobox } = setup('dict:region')

    expect(combobox.props('options')).toEqual([
      { value: 'users', label: '用户' },
      { value: 'dict:region', label: '地区', description: '字典 · region' },
    ])
    expect((wrapper.get('input').element as HTMLInputElement).value).toBe('地区')
    expect(wrapper.find('[role="status"]').exists()).toBe(false)
  })

  it('选了交出来源名，清空交出 undefined', () => {
    const { wrapper, combobox } = setup('users')

    combobox.vm.$emit('update:value', 'dict:region')
    combobox.vm.$emit('update:value', null)
    expect(wrapper.emitted('update:value')).toEqual([
      ['dict:region'],
      [undefined],
    ])
  })

  it('来源已经没有了：照样显示并说明', () => {
    const { wrapper } = setup('dict:gone')

    expect((wrapper.get('input').element as HTMLInputElement).value).toBe('dict:gone')
    expect(wrapper.get('[role="status"]').text()).toBe('forms.templates.option_source_missing')
  })

  it('来源还没取回时不说它不存在', () => {
    const { wrapper, combobox } = setup('dict:region', null)

    expect(combobox.props('loading')).toBe(true)
    expect(wrapper.find('[role="status"]').exists()).toBe(false)
  })
})
