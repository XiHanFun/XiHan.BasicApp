/**
 * 参数值输入控件（ConfigValueInput）：
 * 控件随数据类型换；收发的一律是文本，换类型与失焦都不改写内容；字段的 id 与 aria-* 落到真正的控件上
 */
import type { ConfigDataType } from '@/modules/settings/views/configs/use-configs'
import { flushPromises, mount } from '@vue/test-utils'
import { XhFieldControl, XhFieldLabel, XhFieldRoot } from '@xihan-ui/vue'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import ConfigValueInput from '@/modules/settings/views/configs/components/ConfigValueInput.vue'
import { i18n } from '~/locales'

// jsdom 跑不了 monaco：换成收发同样属性的文本框；异步组件靠 __esModule 认出要取 default
vi.mock('~/components/common/XCodeEditor.vue', () => ({
  __esModule: true,
  default: defineComponent({
    name: 'XCodeEditor',
    props: [
      'value',
      'language',
      'inline',
      'placeholder',
      'height',
    ],
    emits: ['update:value'],
    setup: (props, { emit }) => () => h('textarea', {
      'data-language': props.language,
      'placeholder': props.placeholder,
      'value': props.value,
      'onInput': (event: Event) => emit('update:value', (event.target as HTMLTextAreaElement).value),
    }),
  }),
}))

const mounted: Array<{ unmount: () => void }> = []

/** 放在字段里挂载，值与类型写回父级，与页面上的用法一致 */
async function mountInput(type: ConfigDataType, initial = '', options: { keepsValue?: boolean, invalid?: boolean } = {}) {
  const dataType = ref(type)
  const value = ref(initial)
  const wrapper = mount(defineComponent({
    setup: () => () => h(XhFieldRoot, { invalid: options.invalid }, () => [
      h(XhFieldLabel, null, () => '值'),
      h(XhFieldControl, { asChild: false }, () => [
        h(ConfigValueInput, {
          'name': 'value',
          'dataType': dataType.value,
          'keepsValue': options.keepsValue,
          'value': value.value,
          'onUpdate:value': (next: string) => {
            value.value = next
          },
        }),
      ]),
    ]),
  }), {
    attachTo: document.body,
    global: {
      plugins: [i18n],
    },
  })
  mounted.push(wrapper)
  await flushPromises()
  return { wrapper, dataType, value }
}

beforeEach(() => {
  i18n.global.locale.value = 'zh-CN'
})

afterEach(() => {
  mounted.splice(0).forEach(wrapper => wrapper.unmount())
})

describe('configValueInput', () => {
  it('控件随数据类型换：文本多行、数字框、布尔三选一、JSON 代码编辑器', async () => {
    const { wrapper, dataType } = await mountInput('Text')
    expect(wrapper.find('textarea[name="value"]').exists()).toBe(true)
    expect(wrapper.find('[data-language]').exists()).toBe(false)

    dataType.value = 'Number'
    await flushPromises()
    expect(wrapper.get('[role="spinbutton"]').attributes('name')).toBe('value')

    dataType.value = 'Boolean'
    await flushPromises()
    expect(wrapper.findAll('[role="radio"]').map(item => item.text())).toEqual(['未设置', 'true', 'false'])

    for (const [type, sample] of [
      ['Json', '{ "enabled": true }'],
      ['Array', '["a", "b"]'],
    ] as const) {
      dataType.value = type
      await flushPromises()
      expect(wrapper.get('[data-language="json"]').attributes('placeholder')).toBe(sample)
    }
  })

  it('换类型不改内容：与新类型不符的原样留着，换回来还在', async () => {
    const { wrapper, dataType, value } = await mountInput('Text', 'hello')
    for (const type of ['Number', 'Boolean', 'Json', 'Array'] as const) {
      dataType.value = type
      await flushPromises()
      expect(value.value).toBe('hello')
    }
    dataType.value = 'Text'
    await flushPromises()
    expect(wrapper.get('textarea').element.value).toBe('hello')
  })

  it('数字框失焦不改写内容：小数位、指数与超出双精度的长数字都照旧，读不出的也留着', async () => {
    const { wrapper, value } = await mountInput('Number')
    const input = wrapper.get<HTMLInputElement>('[role="spinbutton"]')
    for (const text of [
      '12.50',
      '1e3',
      '12345678901234567890',
      '0x1F',
      'abc',
    ]) {
      await input.setValue(text)
      await input.trigger('blur')
      await nextTick()
      expect(value.value).toBe(text)
    }
  })

  it('数字框用方向键步进，空着时从 0 起', async () => {
    const { wrapper, value } = await mountInput('Number', '1.5')
    const input = wrapper.get('[role="spinbutton"]')
    await input.trigger('keydown', { key: 'ArrowUp' })
    expect(value.value).toBe('2.5')
    await input.setValue('')
    await input.trigger('keydown', { key: 'ArrowUp' })
    expect(value.value).toBe('0')
  })

  it('布尔存成 true / false 文本，选「未设置」即清空；认不出的内容一项都不选中', async () => {
    const { wrapper, value } = await mountInput('Boolean', 'yes')
    const radios = wrapper.findAll('[role="radio"]')
    const checked = () => radios.filter(item => item.attributes('aria-checked') === 'true').map(item => item.text())
    expect(checked()).toEqual([])

    await radios[1]!.trigger('click')
    expect(value.value).toBe('true')
    expect(checked()).toEqual(['true'])

    await radios[0]!.trigger('click')
    expect(value.value).toBe('')
    expect(checked()).toEqual(['未设置'])
  })

  it('编辑加密参数时，空着的控件写明留空即保留原值', async () => {
    const hint = '加密值不回显；留空即保留原值。'
    const { wrapper, dataType } = await mountInput('Text', '', { keepsValue: true })
    expect(wrapper.get('textarea').attributes('placeholder')).toBe(hint)
    dataType.value = 'Json'
    await flushPromises()
    expect(wrapper.get('textarea').attributes('placeholder')).toBe(hint)
    dataType.value = 'Number'
    await flushPromises()
    expect(wrapper.get('input').attributes('placeholder')).toBe(hint)
    dataType.value = 'Boolean'
    await flushPromises()
    expect(wrapper.findAll('[role="radio"]')[0]!.text()).toBe('保留原值')
  })

  it.each<[ConfigDataType, string]>([
    ['Text', 'textarea'],
    ['Number', '[role="spinbutton"]'],
    ['Boolean', '[role="radiogroup"]'],
    ['Json', '[data-language]'],
  ])('%s：字段名、出错状态与错误文案都接到控件上', async (type, selector) => {
    const { wrapper } = await mountInput(type, '', { invalid: true })
    const control = wrapper.get(selector)
    const label = wrapper.get('label')
    expect(control.attributes('id')).toBe(label.attributes('for'))
    expect(control.attributes('aria-labelledby')).toContain(label.attributes('id'))
    expect(control.attributes('aria-invalid')).toBe('true')
  })
})
