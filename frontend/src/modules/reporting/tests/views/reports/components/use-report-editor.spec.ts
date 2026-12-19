/**
 * 报表编辑会话（use-report-editor.ts）的单元测试
 *
 * 锁定：存进去的就是眼前这份才让设计器记为已保存；请求途中又改过的照旧算未保存，发布前会先存那一版
 */
import type { ReportDetail } from '@/modules/reporting/views/reports/components/models'
import { flushPromises, mount } from '@vue/test-utils'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, reactive } from 'vue'
import { useReportEditor } from '@/modules/reporting/views/reports/components/use-report-editor'
import { reports } from '~/contracts'

const detail = vi.hoisted(() => ({
  id: 'rpt-1',
  reportCode: 'sales',
  reportName: '销售',
  draftJson: '{}',
  status: 'Active',
  allowTenantUse: false,
  order: 0,
  remark: null,
  publishedVersion: 0,
  concurrencyStamp: '1',
}))

vi.mock('vue-i18n', () => ({
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))
vi.mock('~/composables', () => ({
  dialog: {
    confirm: vi.fn(),
  },
  toast: {
    success: vi.fn(),
    warning: vi.fn(),
    danger: vi.fn(),
  },
}))
vi.mock('~/reporting', () => ({
  createReportDocument: () => ({ datasets: [] }),
  loadReportDatasets: vi.fn(),
  parseReportJson: () => ({ datasets: [] }),
  planAddDatasets: vi.fn(),
  planRemoveDatasets: vi.fn(),
}))
vi.mock('~/contracts', () => ({
  reports: {
    update: vi.fn(),
    publish: vi.fn(),
  },
}))

/** 打开一份报表，设计器由替身顶着：content 是眼前的内容 */
async function setup() {
  let editor!: ReturnType<typeof useReportEditor>
  const props = reactive({
    detail: detail as unknown as ReportDetail,
    globalMode: false,
    readonly: false,
    show: false,
  })
  mount(defineComponent({
    setup() {
      editor = useReportEditor(props, (() => {}) as never)
      return () => null
    },
  }))
  props.show = true
  await flushPromises()
  const canvas = { content: '第一版' }
  const markSaved = vi.fn(() => editor.onDesignerDirtyChange(false))
  editor.setCanvasRef({
    validate: () => [],
    getJson: () => ({ content: canvas.content }),
    markSaved,
  })
  return { editor, canvas, markSaved }
}

beforeEach(() => {
  vi.mocked(reports.update).mockImplementation(async input => ({ ...detail, concurrencyStamp: `${Number(input.concurrencyStamp) + 1}` }) as never)
  vi.mocked(reports.publish).mockImplementation(async () => ({ ...detail, publishedVersion: 1 }) as never)
})

describe('保存', () => {
  it('存进去的就是眼前这份：设计器记为已保存', async () => {
    const { editor, markSaved } = await setup()
    editor.onDesignerDirtyChange(true)

    await editor.save()

    expect(markSaved).toHaveBeenCalledTimes(1)
    expect(editor.dirty.value).toBe(false)
  })

  it('请求途中又改过：照旧算未保存，发布时先把新的一版存上', async () => {
    const { editor, canvas, markSaved } = await setup()
    editor.onDesignerDirtyChange(true)
    vi.mocked(reports.update).mockImplementationOnce(async () => {
      canvas.content = '第二版'
      return { ...detail, concurrencyStamp: '2' } as never
    })

    await editor.save()
    expect(markSaved).not.toHaveBeenCalled()
    expect(editor.dirty.value).toBe(true)

    await editor.publish('')
    expect(vi.mocked(reports.update).mock.lastCall?.[0]).toMatchObject({ concurrencyStamp: '2', draftJson: '{"content":"第二版"}' })
    expect(vi.mocked(reports.publish).mock.lastCall?.[0]).toMatchObject({ concurrencyStamp: '3' })
  })
})
