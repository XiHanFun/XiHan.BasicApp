/**
 * 运行期小组件的图表形态：给序列画折线，只给构成画占比；两样都没有才是空
 */
import type { WidgetEntry } from '@/modules/workbench/views/dashboard/components/widget-data'
import { mount } from '@vue/test-utils'
import { XhCartesianChartRoot, XhPieChartRoot } from '@xihan-ui/vue'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ref } from 'vue'
import RuntimeWidget from '@/modules/workbench/views/dashboard/components/RuntimeWidget.vue'
import { i18n, setLocale } from '~/locales'
import { useAppStore } from '~/stores'

const stubs = vi.hoisted(() => ({ data: null as unknown }))

vi.mock('@/modules/workbench/views/dashboard/components/widget-data', async importOriginal => ({
  ...await importOriginal<typeof import('@/modules/workbench/views/dashboard/components/widget-data')>(),
  useWidgetData: () => ({
    data: ref(stubs.data),
    loading: ref(false),
    error: ref(null),
  }),
}))
vi.mock('vue-router', () => ({
  useRouter: () => ({
    push: vi.fn(),
  }),
}))

const WIDGET: WidgetEntry = {
  key: 'crm.levels',
  kind: 'Chart',
  title: '客户等级',
  description: '各等级的客户数',
  icon: null,
  span: 4,
}

/** 后端给了 data 时画出来的样子 */
function draw(data: object) {
  stubs.data = data
  return mount(RuntimeWidget, {
    props: { widget: WIDGET },
    global: {
      plugins: [i18n],
      stubs: {
        XhCartesianChartRoot: true,
        XhPieChartRoot: true,
      },
    },
  })
}

beforeEach(async () => {
  setActivePinia(createPinia())
  // 图表立刻挂上，不等滚进视口
  useAppStore().chartAnimateInView = false
  await setLocale('zh-CN')
})

describe('运行期图表小组件', () => {
  it('给了序列：画折线，每条线一个系列', () => {
    const wrapper = draw({
      series: {
        categories: ['12-01', '12-02'],
        lines: [
          {
            key: '金额',
            values: [120, 80],
          },
        ],
      },
    })
    expect(wrapper.findComponent(XhCartesianChartRoot).props('data')).toEqual([
      { category: '12-01', 金额: 120 },
      { category: '12-02', 金额: 80 },
    ])
    expect(wrapper.findComponent(XhPieChartRoot).exists()).toBe(false)
  })

  it('只给了构成：画占比，有展示名用展示名，没有就用键', () => {
    const wrapper = draw({
      slices: [
        { key: 'vip', value: 3, label: '重要客户' },
        { key: 'normal', value: 7 },
      ],
    })
    expect(wrapper.findComponent(XhPieChartRoot).props('data')).toEqual([
      { name: '重要客户', value: 3 },
      { name: 'normal', value: 7 },
    ])
    expect(wrapper.findComponent(XhCartesianChartRoot).exists()).toBe(false)
  })

  it('两样都没有：显示没有数据', () => {
    const wrapper = draw({ series: null, slices: [] })
    expect(wrapper.findComponent(XhPieChartRoot).exists()).toBe(false)
    expect(wrapper.findComponent(XhCartesianChartRoot).exists()).toBe(false)
    expect(wrapper.text()).toContain('暂无数据')
  })
})
