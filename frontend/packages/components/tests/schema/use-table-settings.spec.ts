/**
 * 表格设置的对齐：数据列一起换，缺省靠起始边；随「保存」落地、随「恢复默认」回到靠左
 * 合计的位置：缺省浮出，随「保存」落地
 * 手机上的排法：缺省卡片，随「保存」落地、随「恢复默认」回到卡片
 * 密度与竖线：直接存组件库的尺寸档与 split，旧值 small / medium / large 与 singleLine 读到时换算
 * 存过设置之后页面新加的列：排到缺省位置，已不存在的列丢掉
 * 跨端同步换成替身：这里只看本地状态与本地存储
 */
import type { ListFieldSchema } from '~/components/schema/types'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { effectScope, ref } from 'vue'
import { useTableSettings } from '~/components/schema/useTableSettings'
import { storage } from '~/utils'

vi.mock('~/components/schema/useUserSettingSync', async () => {
  const { ref: vueRef } = await import('vue')
  return {
    useUserSettingSync: () => ({
      hydrate: async () => undefined,
      save: vi.fn(),
      subscribeRemote: () => () => {},
      // 关着同步的样子：立即就绪，不拉后端
      bindSection: () => ({
        ready: vueRef(true),
        settled: Promise.resolve(),
        dispose: () => {},
      }),
    }),
  }
})

const fields = ref([
  { key: 'name', title: '名称' },
  { key: 'path', title: '路径' },
] as ListFieldSchema[])

function setup(pageCode = 'align-test') {
  const scope = effectScope()
  const settings = scope.run(() => useTableSettings(pageCode, fields))!
  return {
    settings,
    stop: () => scope.stop(),
  }
}

afterEach(() => {
  localStorage.clear()
})

describe('useTableSettings 对齐', () => {
  it('缺省靠起始边', () => {
    const { settings, stop } = setup()
    expect(settings.align.value).toBe('left')
    stop()
  })

  it('改了对齐随「保存」落地，下次打开读回来', () => {
    const first = setup()
    first.settings.setAlign('center')
    first.settings.save()
    expect(storage.get<{ align?: string }>('xh:table-settings:align-test')?.align).toBe('center')
    first.stop()

    const second = setup()
    expect(second.settings.align.value).toBe('center')
    second.stop()
  })

  it('「恢复默认」回到靠左', () => {
    const { settings, stop } = setup()
    settings.setAlign('right')
    settings.resetDefault()
    expect(settings.align.value).toBe('left')
    stop()
  })

  it('存下的旧设置没有对齐这一项时按靠左读', () => {
    storage.set('xh:table-settings:align-test', {
      columns: [
        { key: 'name', visible: true },
      ],
      density: 'medium',
    })
    const { settings, stop } = setup()
    expect(settings.align.value).toBe('left')
    stop()
  })
})

describe('useTableSettings 新加的列', () => {
  it('排到缺省位置，存过的先后、显隐不变，已不存在的列丢掉', () => {
    storage.set('xh:table-settings:new-column', {
      columns: [
        { key: 'status', visible: true },
        { key: 'removed', visible: true },
        { key: 'name', visible: false },
        { key: 'createdAt', visible: true },
      ],
    })
    const scope = effectScope()
    const settings = scope.run(() => useTableSettings('new-column', ref([
      { key: 'name', title: '名称' },
      { key: 'code', title: '编码' },
      { key: 'status', title: '状态' },
      { key: 'createdAt', title: '创建时间' },
    ] as ListFieldSchema[])))!
    expect(settings.columns.value.map(column => [column.key, column.visible])).toStrictEqual([
      ['status', true],
      ['name', false],
      ['code', true],
      ['createdAt', true],
    ])
    scope.stop()
  })
})

describe('useTableSettings 合计的位置', () => {
  it('缺省固定在底部；改成浮出随「保存」落地，「恢复默认」回到底部', () => {
    const first = setup('totals-test')
    expect(first.settings.totalsPlacement.value).toBe('footer')
    first.settings.setTotalsPlacement('popover')
    first.settings.save()
    first.stop()

    const second = setup('totals-test')
    expect(second.settings.totalsPlacement.value).toBe('popover')
    second.settings.resetDefault()
    expect(second.settings.totalsPlacement.value).toBe('footer')
    second.stop()
  })
})

describe('useTableSettings 手机上的排法', () => {
  it('缺省卡片；改成表格随「保存」落地，「恢复默认」回到卡片', () => {
    const first = setup('mobile-test')
    expect(first.settings.mobileLayout.value).toBe('cards')
    first.settings.setMobileLayout('table')
    first.settings.save()
    expect(storage.get<{ mobileLayout?: string }>('xh:table-settings:mobile-test')?.mobileLayout).toBe('table')
    first.stop()

    const second = setup('mobile-test')
    expect(second.settings.mobileLayout.value).toBe('table')
    second.settings.resetDefault()
    expect(second.settings.mobileLayout.value).toBe('cards')
    second.stop()
  })

  it('存下的设置没有这一项时按卡片读', () => {
    storage.set('xh:table-settings:mobile-missing', {
      columns: [
        { key: 'name', visible: true },
      ],
    })
    const { settings, stop } = setup('mobile-missing')
    expect(settings.mobileLayout.value).toBe('cards')
    stop()
  })
})

describe('useTableSettings 密度与竖线', () => {
  it('缺省中间档、显示竖线', () => {
    const { settings, stop } = setup('density-test')
    expect(settings.density.value).toBe('md')
    expect(settings.style.value.split).toBe(true)
    stop()
  })

  it('存下的是组件库尺寸档，保存后读回同一档', () => {
    const first = setup('density-test')
    first.settings.setDensity('sm')
    first.settings.setStyle('split', false)
    first.settings.save()
    expect(storage.get<{ density?: string }>('xh:table-settings:density-test')?.density).toBe('sm')
    first.stop()

    const second = setup('density-test')
    expect(second.settings.density.value).toBe('sm')
    expect(second.settings.style.value.split).toBe(false)
    second.stop()
  })

  it('旧值 small / large 换成 sm / lg', () => {
    storage.set('xh:table-settings:density-small', {
      columns: [
        { key: 'name', visible: true },
      ],
      density: 'small',
    })
    storage.set('xh:table-settings:density-large', {
      columns: [
        { key: 'name', visible: true },
      ],
      density: 'large',
    })
    const small = setup('density-small')
    const large = setup('density-large')
    expect(small.settings.density.value).toBe('sm')
    expect(large.settings.density.value).toBe('lg')
    small.stop()
    large.stop()
  })

  it('旧值 singleLine 反过来读成竖线开关', () => {
    storage.set('xh:table-settings:split-off', {
      columns: [
        { key: 'name', visible: true },
      ],
      style: { striped: true, bordered: true, singleLine: true },
    })
    storage.set('xh:table-settings:split-on', {
      columns: [
        { key: 'name', visible: true },
      ],
      style: { striped: false, bordered: true, singleLine: false },
    })
    const off = setup('split-off')
    const on = setup('split-on')
    expect(off.settings.style.value).toStrictEqual({ striped: true, bordered: true, split: false })
    expect(on.settings.style.value).toStrictEqual({ striped: false, bordered: true, split: true })
    off.stop()
    on.stop()
  })
})
