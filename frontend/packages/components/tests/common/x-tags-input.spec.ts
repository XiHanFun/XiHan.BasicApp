/**
 * 标签输入：按 delimiter 断成多条，粘贴一次拆开，离开时把框里没回车的文字成条，出错标在输入框上
 */
import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import { nextTick } from 'vue'
import XTagsInput from '~/components/common/XTagsInput.vue'
import { i18n } from '~/locales'

/** 受控挂载：上抛的值写回去 */
function mountTags(props: Record<string, unknown>) {
  const wrapper = mount(XTagsInput, {
    props: {
      'value': [],
      'onUpdate:value': (value: string[]) => wrapper.setProps({ value }),
      ...props,
    },
    global: {
      plugins: [i18n],
    },
    attachTo: document.body,
  })
  return wrapper
}

describe('xTagsInput', () => {
  it('粘贴一串按分隔符拆成多条', async () => {
    const wrapper = mountTags({
      delimiter: [',', ' '],
      addOnPaste: true,
    })
    await wrapper.find('input').trigger('paste', {
      clipboardData: {
        getData: () => 'a,b c',
      },
    })
    await nextTick()
    expect(wrapper.props('value')).toEqual(['a', 'b', 'c'])
    wrapper.unmount()
  })

  it('离开时 add 把没回车的文字成条，出错标到输入框', async () => {
    const wrapper = mountTags({ blurBehavior: 'add', invalid: true })
    const input = wrapper.find('input')
    expect(input.attributes('aria-invalid')).toBe('true')
    await input.trigger('focus')
    await input.setValue('10.0.0.1')
    await input.trigger('blur')
    await nextTick()
    expect(wrapper.props('value')).toEqual(['10.0.0.1'])
    wrapper.unmount()
  })
})
