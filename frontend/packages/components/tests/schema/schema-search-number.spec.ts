/** 数字字段的筛选控件：用数字框，回车即查；条件预设里存成文本的数字照样显示 */
import type { ListFieldSchema } from '~/components/schema/types'
import { mount } from '@vue/test-utils'
import { afterEach, describe, expect, it } from 'vitest'
import { reactive } from 'vue'
import SchemaSearchField from '~/components/schema/SchemaSearchField.vue'

const field: ListFieldSchema<object> = {
  key: 'statusCode',
  title: '状态码',
  dataType: 'number',
  advancedSearch: true,
}

const mounted: Array<{ unmount: () => void }> = []

/** 挂一个数字筛选，返回筛选值与输入框 */
function mountField(initial: unknown) {
  const model = reactive<Record<string, unknown>>({ statusCode: initial })
  const wrapper = mount(SchemaSearchField, {
    props: { field, model },
    attachTo: document.body,
  })
  mounted.push(wrapper)
  return {
    wrapper,
    model,
    input: wrapper.get<HTMLInputElement>('[role="spinbutton"]'),
  }
}

afterEach(() => {
  mounted.splice(0).forEach(wrapper => wrapper.unmount())
})

describe('schemaSearchField 数字', () => {
  it('收发数字，清空为 null，读不成数的不当条件', async () => {
    const { model, input } = mountField(null)
    await input.setValue('500')
    expect(model.statusCode).toBe(500)
    await input.setValue('')
    expect(model.statusCode).toBeNull()
    await input.setValue('abc')
    expect(model.statusCode).toBeNull()
  })

  it('存成文本的数字照样显示', () => {
    expect(mountField('404').input.element.value).toBe('404')
  })

  it('回车即查', async () => {
    const { wrapper, input } = mountField(500)
    await input.trigger('keydown', { key: 'Enter' })
    expect(wrapper.emitted('search')).toHaveLength(1)
  })
})
