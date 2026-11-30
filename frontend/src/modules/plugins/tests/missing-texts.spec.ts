import type { PluginView } from '@/modules/plugins/runtime'
import { describe, expect, it, vi } from 'vitest'
import { loadTextsFor } from '@/modules/plugins/runtime'
import { i18n } from '~/locales'

const ops = vi.hoisted(() => ({
  list: vi.fn(),
}))

vi.mock('~/contracts', async importOriginal => ({
  ...await importOriginal<typeof import('~/contracts')>(),
  pluginViews: ops,
}))

// 审批中心列着插件业务的显示名：用户菜单里没有插件页面时，插件描述要等到缺这个键才取
const BUSINESS_NAME = 'crm.discounts.business_name'

function crm(): PluginView {
  return {
    name: 'crm',
    manifestId: 'xihan.samples.crm',
    version: '1.0.0',
    pluginApi: '1',
    pages: [],
    operations: [],
    forms: [],
    texts: { [BUSINESS_NAME]: '折扣申请' },
  }
}

describe('插件文案缺失时补载', () => {
  it('插件命名空间的键缺了取一次描述，文案并进当前区域，之后不再取', async () => {
    ops.list.mockResolvedValue({
      plugins: [
        crm(),
      ],
    })
    expect(i18n.global.te(BUSINESS_NAME)).toBe(false)

    loadTextsFor(BUSINESS_NAME)
    await vi.waitFor(() => expect(i18n.global.te(BUSINESS_NAME)).toBe(true))
    expect(i18n.global.t(BUSINESS_NAME)).toBe('折扣申请')

    loadTextsFor('crm.discounts.other')
    expect(ops.list).toHaveBeenCalledOnce()
  })
})
