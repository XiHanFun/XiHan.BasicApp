import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createApp, defineComponent, h, provide } from 'vue'
import { i18n } from '~/locales'
import { usePlugin } from '~/plugin-runtime'
import { createPluginContext, PLUGIN_API, PLUGIN_CONTEXT, supportsPluginApi } from '~/plugin-runtime/context'
import { useAuthStore } from '~/stores'

// 示例插件的文案键与权限码：插件加载后才有，不在宿主的文案与契约里
const TITLE = 'board.title'
const COUNT = 'board.count'
const READ = 'crm.crm-customers.read'
const DELETE = 'crm.crm-customers.delete'

beforeEach(() => {
  setActivePinia(createPinia())
})

describe('插件接口大版本', () => {
  it('只比大版本', () => {
    expect(supportsPluginApi(PLUGIN_API)).toBe(true)
    expect(supportsPluginApi(`${PLUGIN_API}.3`)).toBe(true)
    expect(supportsPluginApi('2')).toBe(false)
    expect(supportsPluginApi('')).toBe(false)
  })
})

describe('插件上下文', () => {
  it('文案按短名取，权限问宿主的登录态，操作交给宿主给的调用', async () => {
    i18n.global.mergeLocaleMessage(i18n.global.locale.value, {
      crm: {
        board: { title: 'Board', count: '{n} customers' },
      },
    })
    const can = vi.spyOn(useAuthStore(), 'can').mockImplementation(code => code === READ)
    const invoke = vi.fn().mockResolvedValue({ items: [] })
    const context = createPluginContext('crm', '1.0.0', invoke)

    expect(context.t(TITLE)).toBe('Board')
    expect(context.t(COUNT, { n: 3 })).toBe('3 customers')
    expect(context.can(READ)).toBe(true)
    expect(context.can(DELETE)).toBe(false)
    expect(can).toHaveBeenCalledTimes(2)
    await expect(context.invoke('crm-customers.list')).resolves.toEqual({ items: [] })
    expect(invoke).toHaveBeenCalledWith('crm-customers.list')
  })

  it('页面外面那一层放好上下文才取得到，取不到直接报错', () => {
    const context = createPluginContext('crm', '1.0.0', vi.fn())
    let seen: unknown
    const Page = defineComponent({
      setup() {
        seen = usePlugin()
        return () => null
      },
    })
    const host = document.createElement('div')
    const app = createApp(defineComponent({
      setup() {
        provide(PLUGIN_CONTEXT, context)
        return () => h(Page)
      },
    }))
    app.mount(host)
    expect(seen).toBe(context)
    app.unmount()

    expect(() => usePlugin()).toThrow(/only available inside a plugin script page/)
  })
})
