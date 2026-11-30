/**
 * 运行期小组件（插件贡献的）：后端带了标题即运行期的，数值形态并进今日统计、不单独占一块，与内置小组件重键的不认
 * 定义用后端翻译好的标题、说明、图标与缺省宽度；没给图标按形态取
 */
import type { WidgetEntry } from '@/modules/workbench/views/dashboard/components/widget-data'
import { describe, expect, it } from 'vitest'
import { boardRuntimeWidgets } from '@/modules/workbench/views/dashboard/components/runtime-widgets'
import { isRuntimeWidget, runtimeIcon } from '@/modules/workbench/views/dashboard/components/widget-data'

function entry(change: Partial<WidgetEntry> = {}): WidgetEntry {
  return {
    key: 'crm.recent',
    kind: 'List',
    title: '最近的客户',
    description: '当前租户最后加进来的客户',
    icon: 'lucide:contact',
    span: 4,
    ...change,
  }
}

describe('运行期小组件', () => {
  it('后端带了标题才算运行期的，图标没给按形态取', () => {
    expect(isRuntimeWidget(entry())).toBe(true)
    expect(isRuntimeWidget(entry({ title: null }))).toBe(false)
    expect(runtimeIcon(entry())).toBe('lucide:contact')
    expect(runtimeIcon(entry({ icon: null, kind: 'Chart' }))).toBe('lucide:chart-line')
  })

  it('列表与图表各占一块，数值、内置与重键的不进看板', () => {
    const widgets = boardRuntimeWidgets([
      entry(),
      entry({
        key: 'crm.trend',
        kind: 'Chart',
        icon: null,
        span: null,
        description: null,
      }),
      entry({ key: 'crm.total', kind: 'Metric' }),
      entry({ key: 'auditing.logins-today', kind: 'Metric', title: null }),
      entry({ key: 'welcome' }),
    ])

    expect(widgets.map(widget => widget.key)).toEqual(['crm.recent', 'crm.trend'])
    expect(widgets[0]).toMatchObject({
      title: '最近的客户',
      description: '当前租户最后加进来的客户',
      icon: 'lucide:contact',
      defaultSpan: 4,
    })
    expect(widgets[1]).toMatchObject({
      title: '最近的客户',
      description: undefined,
      icon: 'lucide:chart-line',
      defaultSpan: 4,
    })
    expect(widgets[0]?.permission).toBeUndefined()
  })
})
