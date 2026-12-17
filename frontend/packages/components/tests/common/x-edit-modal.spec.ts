/**
 * 编辑弹窗 XEditModal 的拖动开关
 *
 * 缺省不能拖；打开 draggable 后标题栏可拖，并铺上拖动把手给键盘用，初始焦点越过把手落到第一个字段
 */
import type { VueWrapper } from '@vue/test-utils'
import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, describe, expect, it } from 'vitest'
import { h } from 'vue'
import XEditModal from '~/components/common/XEditModal.vue'
import { i18n } from '~/locales'

const wrappers: VueWrapper[] = []

afterEach(() => {
  for (const wrapper of wrappers.splice(0))
    wrapper.unmount()
  document.body.innerHTML = ''
})

async function mountModal(props: { draggable?: boolean } = {}) {
  const wrapper = mount(XEditModal, {
    props: { show: true, title: '编辑用户', ...props },
    slots: {
      default: () => h('input', { 'aria-label': '用户名' }),
    },
    attachTo: document.body,
    global: {
      plugins: [i18n],
    },
  })
  wrappers.push(wrapper)
  await flushPromises()
  return wrapper
}

function part(name: string): HTMLElement | null {
  return document.querySelector<HTMLElement>(`[data-scope="dialog"][data-part="${name}"]`)
}

describe('xEditModal 拖动', () => {
  it('缺省不能拖，没有拖动把手', async () => {
    await mountModal()

    expect(part('content')?.hasAttribute('data-draggable')).toBe(false)
    expect(part('header')?.hasAttribute('data-draggable')).toBe(false)
    expect(part('drag-trigger')).toBeNull()
  })

  it('打开后标题栏可拖，拖动把手有读屏名', async () => {
    await mountModal({ draggable: true })

    expect(part('content')?.hasAttribute('data-draggable')).toBe(true)
    expect(part('header')?.hasAttribute('data-draggable')).toBe(true)
    expect(part('drag-trigger')?.getAttribute('aria-label')).toBeTruthy()
  })

  it('初始焦点越过拖动把手落到第一个字段', async () => {
    await mountModal({ draggable: true })
    await new Promise(resolve => requestAnimationFrame(resolve))
    await flushPromises()

    expect(document.activeElement?.getAttribute('aria-label')).toBe('用户名')
  })
})
