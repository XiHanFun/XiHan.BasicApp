/**
 * 条件值输入控件（ConditionValueInput）：
 * 控件随值种类与运算符换，收发文本；显示不了的写法退回文本框；字段的 id 与 aria-* 落到控件上；焦点真正离开才报
 */
import type { ConditionOperator, ConditionValueKind } from '@/modules/access/views/roles/permission-condition'
import { flushPromises, mount } from '@vue/test-utils'
import { XhFieldControl, XhFieldLabel, XhFieldRoot } from '@xihan-ui/vue'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { defineComponent, h, ref } from 'vue'
import ConditionValueInput from '@/modules/access/views/roles/components/ConditionValueInput.vue'
import { i18n } from '~/locales'

const mounted: Array<{ unmount: () => void }> = []

/** 放在字段里挂载，值写回父级，与页面上的用法一致 */
async function mountInput(initial: { kind?: ConditionValueKind, operator: ConditionOperator, value?: string, invalid?: boolean }) {
  const kind = ref(initial.kind)
  const operator = ref(initial.operator)
  const value = ref(initial.value ?? '')
  const left = ref(0)
  const wrapper = mount(defineComponent({
    setup: () => () => h(XhFieldRoot, { invalid: initial.invalid }, () => [
      h(XhFieldLabel, null, () => '条件值'),
      h(XhFieldControl, null, () => h(ConditionValueInput, {
        'name': 'value',
        'kind': kind.value,
        'operator': operator.value,
        'value': value.value,
        'onUpdate:value': (next: string) => {
          value.value = next
        },
        'onLeave': () => {
          left.value++
        },
      })),
    ]),
  }), {
    attachTo: document.body,
    global: {
      plugins: [i18n],
    },
  })
  mounted.push(wrapper)
  await flushPromises()
  return { wrapper, kind, operator, value, left }
}

beforeEach(() => {
  i18n.global.locale.value = 'zh-CN'
})

afterEach(() => {
  mounted.splice(0).forEach(wrapper => wrapper.unmount())
})

describe('conditionValueInput', () => {
  it('没选属性、字符串、单个 IP 与一串值都是文本框', async () => {
    for (const [kind, operator] of [
      [undefined, 'Equals'],
      ['String', 'Contains'],
      ['IpAddress', 'Equals'],
      ['Number', 'In'],
      ['Boolean', 'NotIn'],
    ] as Array<[ConditionValueKind | undefined, ConditionOperator]>) {
      const { wrapper, value } = await mountInput({ kind, operator })
      await wrapper.get('input[name="value"]').setValue('x')
      expect(value.value, `${kind} ${operator}`).toBe('x')
    }
  })

  it('数字用数字框，不改写原文', async () => {
    const { wrapper, value } = await mountInput({ kind: 'Number', operator: 'GreaterThan', value: '9.0' })
    const input = wrapper.get<HTMLInputElement>('[role="spinbutton"]')
    await input.trigger('blur')
    expect(value.value).toBe('9.0')
    await input.trigger('keydown', { key: 'ArrowUp' })
    expect(value.value).toBe('10')
  })

  it('布尔二选一，已存的 1 / 0 对到同一项上', async () => {
    const { wrapper, value } = await mountInput({ kind: 'Boolean', operator: 'Equals', value: '1' })
    const radios = wrapper.findAll('[role="radio"]')
    expect(radios.map(item => [
      item.text(),
      item.attributes('aria-checked'),
    ])).toEqual([
      ['true', 'true'],
      ['false', 'false'],
    ])
    await radios[1]!.trigger('click')
    expect(value.value).toBe('false')
  })

  it('时刻与日期用自己的控件；带秒、带时区的写法退回文本框显示原文', async () => {
    const time = await mountInput({ kind: 'TimeOfDay', operator: 'Equals', value: '09:30' })
    expect(time.wrapper.findAll('[role="spinbutton"]')).toHaveLength(2)
    const seconds = await mountInput({ kind: 'TimeOfDay', operator: 'Equals', value: '09:30:15' })
    expect(seconds.wrapper.get<HTMLInputElement>('input[name="value"]').element.value).toBe('09:30:15')

    const date = await mountInput({ kind: 'Date', operator: 'Equals', value: '2026-10-01' })
    expect(date.wrapper.findAll('[role="spinbutton"]')).toHaveLength(3)
    const zoned = await mountInput({ kind: 'DateTime', operator: 'Equals', value: '2026-10-01T08:00:00+08:00' })
    expect(zoned.wrapper.get<HTMLInputElement>('input[name="value"]').element.value).toBe('2026-10-01T08:00:00+08:00')
  })

  it('区间排两个控件，各改各的一端；拆不成两端的退回文本框', async () => {
    const { wrapper, value } = await mountInput({ kind: 'Number', operator: 'Between', value: '[9,18]' })
    const inputs = wrapper.findAll('[role="spinbutton"]')
    expect(inputs.map(input => input.attributes('aria-label'))).toEqual(['起始', '结束'])
    expect(inputs.map(input => (input.element as HTMLInputElement).value)).toEqual(['9', '18'])
    await inputs[1]!.setValue('20')
    expect(value.value).toBe('9,20')
    await inputs[0]!.setValue('')
    expect(value.value).toBe(',20')
    await inputs[1]!.setValue('')
    expect(value.value).toBe('')

    const three = await mountInput({ kind: 'Number', operator: 'Between', value: '1,2,3' })
    expect(three.wrapper.get<HTMLInputElement>('input[name="value"]').element.value).toBe('1,2,3')
  })

  it('字段名与出错状态接到控件上：单个值落在控件，区间的名字落在组、出错落在两端', async () => {
    const single = await mountInput({ kind: 'Number', operator: 'Equals', invalid: true })
    const label = single.wrapper.get('label')
    const input = single.wrapper.get('[role="spinbutton"]')
    expect(input.attributes('id')).toBe(label.attributes('for'))
    expect(input.attributes('aria-invalid')).toBe('true')

    const range = await mountInput({ kind: 'Number', operator: 'Between', invalid: true })
    const group = range.wrapper.get('[role="group"][aria-labelledby]')
    expect(group.attributes('aria-labelledby')).toContain(range.wrapper.get('label').attributes('id'))
    expect(group.attributes('aria-invalid')).toBeUndefined()
    expect(range.wrapper.findAll('[role="spinbutton"]').map(end => end.attributes('aria-invalid'))).toEqual(['true', 'true'])
  })

  it('在区间两端之间切换不算离开，焦点移出才报', async () => {
    const { wrapper, left } = await mountInput({ kind: 'Number', operator: 'Between' })
    const [from, to] = wrapper.findAll<HTMLInputElement>('[role="spinbutton"]')
    from!.element.focus()
    to!.element.focus()
    expect(left.value).toBe(0)
    to!.element.blur()
    expect(left.value).toBe(1)
  })
})
