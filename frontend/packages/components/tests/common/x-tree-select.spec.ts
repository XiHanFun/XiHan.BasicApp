/**
 * 树形下拉与层级选择：选项可以直接喂 useAsyncOptions 给的只读数组；选中值按末级的名字显示
 */
import type { TreeSelectOption } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import { defineComponent, h } from 'vue'
import { XCascader, XTreeSelect } from '~/components'
import { useAsyncOptions } from '~/composables'
import { i18n } from '~/locales'

const DEPARTMENTS: TreeSelectOption[] = [
  {
    label: '总部',
    value: 1,
    children: [
      { label: '研发', value: 2 },
    ],
  },
]

describe('只读的选项', () => {
  it.each([
    ['XTreeSelect', XTreeSelect],
    ['XCascader', XCascader],
  ] as const)('%s 直接接 useAsyncOptions 的结果，选中值显示它的名字', async (_name, component) => {
    const wrapper = mount(defineComponent({
      setup() {
        const options = useAsyncOptions(async () => DEPARTMENTS)
        return () => component === XTreeSelect
          ? h(XTreeSelect, { options: options.value, value: 2 })
          : h(XCascader, { options: options.value, value: 2 })
      },
    }), {
      global: {
        plugins: [i18n],
      },
    })
    await flushPromises()

    expect(wrapper.text()).toContain('研发')
    wrapper.unmount()
  })
})
