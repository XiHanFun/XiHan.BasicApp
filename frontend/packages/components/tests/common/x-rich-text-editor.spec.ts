/**
 * 富文本编辑器：v-model 收发 HTML
 *
 * 清空后发空串（不留编辑器的空段落，表单的必填才拦得住）；外部换值只替换内容、不回发；
 * 工具栏的格式钮报出按下态，禁用时编辑区不可编辑
 */
import type { Editor } from '@tiptap/vue-3'
import type { VueWrapper } from '@vue/test-utils'
import { EditorContent } from '@tiptap/vue-3'
import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, describe, expect, it } from 'vitest'
import { nextTick } from 'vue'
import XRichTextEditor from '~/components/common/XRichTextEditor.vue'
import { i18n } from '~/locales'

const wrappers: VueWrapper[] = []

afterEach(() => {
  for (const wrapper of wrappers.splice(0))
    wrapper.unmount()
})

async function mountEditor(props: { modelValue?: string, disabled?: boolean } = {}) {
  const wrapper = mount(XRichTextEditor, {
    props,
    attachTo: document.body,
    global: {
      plugins: [i18n],
    },
  })
  wrappers.push(wrapper)
  await flushPromises()
  const editor = wrapper.findComponent(EditorContent).props('editor') as Editor
  return { wrapper, editor }
}

/** 编辑器的响应式状态隔两帧才跟上事务，工具栏的按下态要等它 */
async function nextFrames() {
  for (let i = 0; i < 2; i++)
    await new Promise(resolve => requestAnimationFrame(resolve))
  await nextTick()
}

function lastModel(wrapper: VueWrapper): unknown {
  return wrapper.emitted('update:modelValue')?.at(-1)?.[0]
}

describe('富文本编辑器', () => {
  it('载入传入的 HTML', async () => {
    const { wrapper } = await mountEditor({ modelValue: '<p>旧正文</p>' })
    expect(wrapper.find('[contenteditable="true"]').text()).toBe('旧正文')
  })

  it('编辑后发出 HTML，清空后发空串', async () => {
    const { wrapper, editor } = await mountEditor({ modelValue: '<p>正文</p>' })
    editor.commands.setContent('<p>新正文</p>', { emitUpdate: true })
    expect(lastModel(wrapper)).toBe('<p>新正文</p>')
    editor.commands.clearContent(true)
    expect(lastModel(wrapper)).toBe('')
  })

  it('外部换值只替换内容，不回发', async () => {
    const { wrapper, editor } = await mountEditor({ modelValue: '<p>甲</p>' })
    await wrapper.setProps({ modelValue: '<p>乙</p>' })
    expect(editor.getHTML()).toBe('<p>乙</p>')
    expect(wrapper.emitted('update:modelValue')).toBeUndefined()
  })

  it('格式钮报出按下态，点了作用在选区上', async () => {
    const { wrapper, editor } = await mountEditor({ modelValue: '<p>加粗我</p>' })
    const bold = wrapper.get(`button[aria-label="${i18n.global.t('component.rich_text_editor.bold')}"]`)
    expect(bold.attributes('aria-pressed')).toBe('false')
    editor.commands.selectAll()
    await bold.trigger('click')
    expect(lastModel(wrapper)).toBe('<p><strong>加粗我</strong></p>')
    await nextFrames()
    expect(bold.attributes('aria-pressed')).toBe('true')
  })

  it('禁用时编辑区不可编辑', async () => {
    const { wrapper } = await mountEditor({ modelValue: '<p>只读</p>', disabled: true })
    expect(wrapper.find('[contenteditable="false"]').exists()).toBe(true)
    expect(wrapper.find('.x-rte').attributes('data-disabled')).toBeDefined()
  })
})
