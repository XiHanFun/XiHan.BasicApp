/**
 * 语言 / 时区切换的行内下拉形态（偏好设置、个人中心）
 *
 * 语言下拉自绘了选中态却没放值文本与 label 部件，触发器的 aria-labelledby 指向两个不存在的节点，读屏念不出名字；
 * 时区下拉的输入框受控却从空串起步，选中的时区在收起时显示成一个空输入框，要点进去再点出来才出字
 * 顶栏的时区浮层：给完整目录、可搜索，选了才切换
 */
import type { AppContextApis } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it } from 'vitest'
import LocaleSwitcher from '~/components/common/LocaleSwitcher.vue'
import TimezoneSwitcher from '~/components/common/TimezoneSwitcher.vue'
import { i18n } from '~/locales'
import { useAppStore } from '~/stores'
import { registerAppContext } from '~/stores/app-context'

/** 时区目录；组合函数在模块级缓存它，这份文件里的用例都用同一份 */
const CATALOG = [
  { id: 'UTC', baseUtcOffsetMinutes: 0 },
  { id: 'America/New_York', baseUtcOffsetMinutes: -300 },
  { id: 'Asia/Shanghai', baseUtcOffsetMinutes: 480 },
  { id: 'Pacific/Marquesas', baseUtcOffsetMinutes: -570 },
]

beforeEach(() => {
  setActivePinia(createPinia())
  document.body.innerHTML = ''
})

/** aria-labelledby 里每个 id 都要在文档里找得到，再拼出念给读屏的名字 */
function nameFromLabelledBy(el: Element): string {
  const ids = el.getAttribute('aria-labelledby')?.split(' ').filter(Boolean) ?? []
  return ids.map((id) => {
    const target = document.getElementById(id)
    expect(target, `aria-labelledby 指向的 #${id} 不存在`).not.toBeNull()
    return target!.textContent!.trim()
  }).join(' ')
}

describe('localeSwitcher 行内下拉的读屏名', () => {
  it('触发器的名字由隐藏 label 与值文本拼成，两个 id 都落得到节点', async () => {
    const wrapper = mount(LocaleSwitcher, {
      props: { variant: 'select', value: 'en-US' },
      global: {
        plugins: [i18n],
      },
      attachTo: document.body,
    })
    await flushPromises()

    const trigger = wrapper.find('[data-scope="select"][data-part="trigger"]').element
    expect(nameFromLabelledBy(trigger)).toBe(`${i18n.global.t('preference.general.language')} English`)
    wrapper.unmount()
  })

  it('各语言用自己的名字，不随界面语言翻译', async () => {
    const before = i18n.global.locale.value
    i18n.global.locale.value = 'zh-TW'
    try {
      const wrapper = mount(LocaleSwitcher, {
        props: { variant: 'select', value: 'ja-JP' },
        global: {
          plugins: [i18n],
        },
        attachTo: document.body,
      })
      await flushPromises()

      expect(wrapper.find('[data-scope="select"][data-part="value-text"]').text()).toBe('日本語')
      wrapper.unmount()
    }
    finally {
      i18n.global.locale.value = before
    }
  })
})

describe('timezoneSwitcher 行内下拉', () => {
  it('收起时输入框直接显示选中的时区，目录到了换成带偏移的全称', async () => {
    let resolve!: (list: { id: string, baseUtcOffsetMinutes: number }[]) => void
    registerAppContext({
      apis: {
        timeZoneApi: {
          options: () => new Promise((r) => { resolve = r }),
        },
      } as unknown as AppContextApis,
    })

    const wrapper = mount(TimezoneSwitcher, {
      props: { variant: 'select', value: 'Asia/Shanghai' },
      global: {
        plugins: [i18n],
      },
      attachTo: document.body,
    })
    await flushPromises()

    const input = wrapper.find('input').element as HTMLInputElement
    // 目录未到时 withCurrent 先补上当前值，输入框不空着
    expect(input.value).toBe('Asia/Shanghai')

    resolve(CATALOG)
    await flushPromises()

    expect(input.value).toBe('Asia/Shanghai (UTC+08:00)')
    expect(nameFromLabelledBy(input)).toBe(i18n.global.t('header.timezone.label'))
    expect(input.placeholder).toBe(i18n.global.t('header.timezone.search'))
    wrapper.unmount()
  })

  it('直接切换应用时区的那一处叫「界面时区」，与普通的时区字段区分开', async () => {
    const wrapper = mount(TimezoneSwitcher, {
      props: { variant: 'select', apply: true },
      global: {
        plugins: [i18n],
      },
      attachTo: document.body,
    })
    await flushPromises()

    expect(nameFromLabelledBy(wrapper.find('input').element)).toBe('界面时区')
    wrapper.unmount()
  })
})

describe('timezoneSwitcher 顶栏浮层', () => {
  /** 挂上顶栏形态并点开 */
  async function openPanel() {
    registerAppContext({
      apis: {
        timeZoneApi: {
          options: async () => CATALOG,
        },
      } as unknown as AppContextApis,
    })
    const wrapper = mount(TimezoneSwitcher, {
      props: { variant: 'dropdown', apply: true },
      slots: { default: '<button type="button" class="opener">切换</button>' },
      global: {
        plugins: [i18n],
      },
      attachTo: document.body,
    })
    await flushPromises()
    await wrapper.find('.opener').trigger('click')
    await flushPromises()
    return wrapper
  }

  /** 浮层里现在列着的时区 */
  function listed(): string[] {
    return [
      ...document.querySelectorAll('[role="option"]'),
    ].map(item => item.textContent!.trim())
  }

  /** 在搜索框里打字 */
  async function search(text: string) {
    const input = document.querySelector<HTMLInputElement>('.timezone-picker input')!
    input.value = text
    input.dispatchEvent(new Event('input', { bubbles: true }))
    await flushPromises()
    return input
  }

  it('列出目录里的全部时区，当前的那条是选中态', async () => {
    const wrapper = await openPanel()

    expect(listed()).toEqual([
      'UTC (UTC+00:00)',
      'America/New_York (UTC-05:00)',
      'Asia/Shanghai (UTC+08:00)',
      'Pacific/Marquesas (UTC-09:30)',
    ])
    expect(document.querySelector('[role="option"][aria-selected="true"]')!.textContent).toContain('Asia/Shanghai')
    wrapper.unmount()
  })

  it('按时区名与偏移搜索，空格能对上下划线', async () => {
    const wrapper = await openPanel()

    await search('new york')
    expect(listed()).toEqual(['America/New_York (UTC-05:00)'])
    await search('+08')
    expect(listed()).toEqual(['Asia/Shanghai (UTC+08:00)'])
    wrapper.unmount()
  })

  it('点一条就切换应用时区并收起浮层', async () => {
    const wrapper = await openPanel()

    const target = [
      ...document.querySelectorAll<HTMLElement>('[role="option"]'),
    ].find(item => item.textContent!.includes('Marquesas'))!
    target.click()
    await flushPromises()

    expect(useAppStore().appTimezone).toBe('Pacific/Marquesas')
    expect(wrapper.find('.opener').attributes('aria-expanded')).toBe('false')
    wrapper.unmount()
  })

  it('搜索框里回车选第一条匹配的，没打字时不选', async () => {
    const wrapper = await openPanel()

    const input = await search('')
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }))
    await flushPromises()
    expect(useAppStore().appTimezone).toBe('Asia/Shanghai')

    await search('york')
    const enter = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true })
    input.dispatchEvent(enter)
    await flushPromises()
    expect(useAppStore().appTimezone).toBe('America/New_York')
    // 缺省动作要拦下，否则焦点回到触发器后同一次回车又把浮层点开
    expect(enter.defaultPrevented).toBe(true)
    expect(wrapper.find('.opener').attributes('aria-expanded')).toBe('false')
    wrapper.unmount()
  })
})
