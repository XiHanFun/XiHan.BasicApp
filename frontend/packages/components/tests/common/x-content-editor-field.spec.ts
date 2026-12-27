/**
 * 长正文字段 XContentEditorField：打开大弹窗后的焦点
 *
 * 编辑器多半异步加载：挂上之前焦点停在编辑器的容器上，不落到关闭钮（敲空格会关掉弹窗）；挂上就送进编辑区，用户移开了的不抢
 */
import type { VueWrapper } from '@vue/test-utils'
import type { Component, Ref } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, describe, expect, it } from 'vitest'
import { h, ref } from 'vue'
import XContentEditorField from '~/components/common/XContentEditorField.vue'
import { i18n } from '~/locales'

const wrappers: VueWrapper[] = []

afterEach(() => {
  for (const wrapper of wrappers.splice(0))
    wrapper.unmount()
  document.body.innerHTML = ''
})

/** 挂上字段并点开大弹窗；ready 为假时编辑器还没加载好 */
async function openEditor(editor: () => ReturnType<typeof h>, ready: Ref<boolean> = ref(true)) {
  const wrapper = mount(XContentEditorField as Component, {
    props: { modelValue: '原来的内容', title: '编辑内容' },
    slots: {
      editor: () => ready.value
        ? editor()
        : null,
    },
    attachTo: document.body,
    global: {
      plugins: [i18n],
    },
  })
  wrappers.push(wrapper)
  await wrapper.find('.xh-content-field__summary').trigger('click')
  await settle()
  return wrapper
}

/** 等弹窗放完初始焦点、编辑器的挂载被看到 */
async function settle() {
  await flushPromises()
  await new Promise(resolve => requestAnimationFrame(resolve))
  await flushPromises()
}

describe('xContentEditorField 打开后的焦点', () => {
  it('文本框直接接到焦点，不全选里面的内容', async () => {
    await openEditor(() => h('textarea', { 'aria-label': '正文', 'value': '原来的内容' }))
    const textarea = document.querySelector('textarea')!
    expect(document.activeElement).toBe(textarea)
    expect(textarea.selectionStart).toBe(textarea.selectionEnd)
  })

  it('编辑器还没加载好时停在容器上，挂上后进编辑区', async () => {
    const ready = ref(false)
    await openEditor(() => h('div', [
      h('button', '工具栏'),
      h('textarea', { 'tabindex': '-1', 'aria-hidden': 'true' }),
      h('div', { class: 'native-edit-context', tabindex: '0' }),
    ]), ready)
    expect(document.activeElement).toBe(document.querySelector('.xh-content-field__editor'))

    ready.value = true
    await settle()
    expect(document.activeElement).toBe(document.querySelector('.native-edit-context'))
  })

  it('加载期间用户把焦点移开了，编辑器挂上后不抢回来', async () => {
    const ready = ref(false)
    await openEditor(() => h('textarea'), ready)
    const close = document.querySelector<HTMLElement>('[data-scope="dialog"][data-part="close-trigger"]')!
    close.focus()

    ready.value = true
    await settle()
    expect(document.activeElement).toBe(close)
  })
})
