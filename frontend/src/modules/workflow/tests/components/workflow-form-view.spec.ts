/**
 * WorkflowFormView.vue：流程表单里的附件与从来源取的选项
 *
 * 锁定：选了文件就上传，传完才能提交，提交的值里带着文件 ID；没传上的提示原因并拦住提交；
 * 字段不收的与放不下的当场说明，不上传；
 * 已有的附件显示成链接，点了现取地址打开，不跳到占位地址；
 * 写了选项来源的字段从后端取选项，带上现有的值，取不到时提示；子表新加的行也取
 */
import type { XhFormRenderer } from '~/designers/form'
import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { openFormAttachment, uploadFormAttachment } from '@/modules/workflow/components/form-attachments'
import WorkflowFormView from '@/modules/workflow/components/WorkflowFormView.vue'
import { toast } from '~/composables'
import { formOptions } from '~/contracts'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))
vi.mock('@/modules/workflow/components/form-attachments', async importOriginal => ({
  ...await importOriginal<typeof import('@/modules/workflow/components/form-attachments')>(),
  openFormAttachment: vi.fn(async () => {}),
  uploadFormAttachment: vi.fn(),
}))

const SCHEMA = JSON.stringify({
  schemaVersion: 1,
  settings: {},
  children: [
    {
      id: 'n-invoices',
      type: 'field',
      kind: 'file',
      key: 'invoices',
      basic: { label: 'Invoices' },
      data: { maxFiles: 1, accept: '.pdf' },
      appearance: {},
      validation: [
        { id: 'v-1', kind: 'required' },
      ],
      linkage: [],
    },
  ],
})
/** 从来源取选项的部门字段 */
const OPTIONS_SCHEMA = JSON.stringify({
  schemaVersion: 1,
  settings: {},
  children: [
    {
      id: 'n-dept',
      type: 'field',
      kind: 'select',
      key: 'dept',
      basic: { label: 'Department' },
      data: { optionSource: 'departments' },
      appearance: {},
      validation: [],
      linkage: [],
    },
  ],
})
/** 子表里从来源取选项的接收人 */
const ROWS_SCHEMA = JSON.stringify({
  schemaVersion: 1,
  settings: {},
  children: [
    {
      id: 'n-items',
      type: 'container',
      kind: 'subtable',
      key: 'items',
      basic: { title: 'Items' },
      data: {},
      appearance: {},
      validation: [],
      linkage: [],
      regions: [
        {
          id: 'r-items',
          props: {},
          children: [
            {
              id: 'n-keeper',
              type: 'field',
              kind: 'select',
              key: 'keeper',
              basic: { label: 'Keeper' },
              data: { optionSource: 'users' },
              appearance: {},
              validation: [],
              linkage: [],
            },
          ],
        },
      ],
    },
  ],
})
const SCOPE = { kind: 'approval', instanceId: 'i-1', taskId: 't-1' } as const

/** 挂上表单，等渲染器把字段建出来 */
async function open(values: Record<string, unknown> | null = null, schema = SCHEMA) {
  const wrapper = mount(WorkflowFormView, {
    attachTo: document.body,
    props: {
      schema,
      access: { default: 'Write', fields: {} },
      values,
      scope: SCOPE,
    },
  })
  await settle()
  const renderer = wrapper.element.querySelector('xh-form-renderer') as XhFormRenderer
  return {
    wrapper,
    renderer,
    field: renderer.querySelector('xh-file-upload') as HTMLElement & { files: File[] },
  }
}

/** 渲染器与上传控件都按微任务更新，多等几轮 */
async function settle(): Promise<void> {
  for (let round = 0; round < 5; round++)
    await flushPromises()
}

/** 用户选了几个文件：上传控件把收得下的放进待传列表 */
async function choose(field: HTMLElement & { files: File[] }, ...names: string[]): Promise<void> {
  const input = field.querySelector('input[type="file"]') as HTMLInputElement
  Object.defineProperty(input, 'files', {
    configurable: true,
    value: names.map(name => new File(['x'], name)),
  })
  input.dispatchEvent(new Event('change', { bubbles: true }))
  await settle()
}

beforeEach(() => {
  vi.mocked(uploadFormAttachment).mockReset()
  vi.mocked(openFormAttachment).mockClear()
})

afterEach(() => {
  vi.restoreAllMocks()
  document.body.innerHTML = ''
})

describe('上传与提交', () => {
  it('传完之前拦住提交，传完后交出文件 ID', async () => {
    let finish!: (value: { id: string }) => void
    vi.mocked(uploadFormAttachment).mockReturnValue(new Promise((resolve) => {
      finish = resolve
    }))
    const warning = vi.spyOn(toast, 'warning')
    const { wrapper, field } = await open()

    await choose(field, 'invoice.pdf')
    expect(vi.mocked(uploadFormAttachment).mock.lastCall![0]).toEqual(SCOPE)
    expect(vi.mocked(uploadFormAttachment).mock.lastCall![1].path).toEqual(['invoices'])
    expect(wrapper.vm.collect()).toBeNull()
    expect(warning).toHaveBeenCalledWith('workflow.form_view.uploads_pending')

    finish({ id: 'f-1' })
    await settle()
    expect(wrapper.vm.collect()).toMatchObject({
      invoices: [
        { id: 'f-1', name: 'invoice.pdf' },
      ],
    })
    wrapper.unmount()
  })

  it('没传上的提示原因，留着就不能提交', async () => {
    vi.mocked(uploadFormAttachment).mockRejectedValue(new Error('不收这种文件'))
    const danger = vi.spyOn(toast, 'danger')
    const { wrapper, field } = await open()

    await choose(field, 'invoice.pdf')
    expect(danger).toHaveBeenCalledWith('不收这种文件')
    expect(wrapper.vm.collect()).toBeNull()
    wrapper.unmount()
  })
})

describe('没收下的文件', () => {
  it('类型不对与放满了都说明原因，不上传', async () => {
    const warning = vi.spyOn(toast, 'warning')
    vi.mocked(uploadFormAttachment).mockResolvedValue({ id: 'f-1' })
    const { wrapper, field } = await open()

    await choose(field, 'run.exe')
    expect(warning).toHaveBeenLastCalledWith('workflow.form_view.file_rejected')
    expect(uploadFormAttachment).not.toHaveBeenCalled()

    await choose(field, 'one.pdf', 'two.pdf')
    expect(warning).toHaveBeenLastCalledWith('workflow.form_view.files_full')
    expect(uploadFormAttachment).toHaveBeenCalledTimes(1)
    wrapper.unmount()
  })
})

describe('已有的附件', () => {
  it('文件名是链接，点了按文件 ID 打开，不跳到占位地址', async () => {
    const { wrapper, field } = await open({
      invoices: [
        { id: 'f-0', name: 'old.pdf', size: 8 },
      ],
    })
    const link = field.querySelector('a[href]') as HTMLAnchorElement
    expect(link.textContent).toContain('old.pdf')

    const click = new MouseEvent('click', { bubbles: true, cancelable: true })
    link.dispatchEvent(click)
    await settle()

    expect(click.defaultPrevented).toBe(true)
    expect(openFormAttachment).toHaveBeenCalledWith(SCOPE, 'f-0')
    wrapper.unmount()
  })
})

describe('从来源取的选项', () => {
  it('带上字段现有的值去取，停用了的也显示名称', async () => {
    const list = vi.spyOn(formOptions, 'list').mockResolvedValue({
      items: [
        { value: 'rd', label: '研发部' },
        { value: 'legacy', label: '旧部门', disabled: true },
      ],
    })
    const { wrapper, renderer } = await open({ dept: 'legacy' }, OPTIONS_SCHEMA)

    expect(list).toHaveBeenCalledWith({
      source: 'departments',
      keyword: undefined,
      values: ['legacy'],
    })
    expect(renderer.textContent).toContain('旧部门')
    expect(wrapper.vm.collect()).toEqual({ dept: 'legacy' })
    wrapper.unmount()
  })

  it('子表新加的行也取选项，已有的行不重复取', async () => {
    const list = vi.spyOn(formOptions, 'list').mockResolvedValue({
      items: [
        { value: 'u-1', label: '李娜' },
      ],
    })
    const { wrapper, renderer } = await open({
      items: [
        { keeper: 'u-1' },
      ],
    }, ROWS_SCHEMA)
    expect(list.mock.calls.map(([request]) => request.values)).toEqual([
      ['u-1'],
    ])

    renderer.controller?.addRow(['items'])
    await settle()
    expect(list.mock.calls.map(([request]) => request.values)).toEqual([
      ['u-1'],
      [],
    ])
    expect(renderer.controller?.getOptions(['items', 1, 'keeper'])).toEqual({
      status: 'ready',
      items: [
        { value: 'u-1', label: '李娜' },
      ],
    })
    wrapper.unmount()
  })

  it('取不到时提示原因', async () => {
    vi.spyOn(formOptions, 'list').mockRejectedValue(new Error('连不上服务器'))
    const danger = vi.spyOn(toast, 'danger')
    const { wrapper } = await open(null, OPTIONS_SCHEMA)

    expect(danger).toHaveBeenCalledWith('连不上服务器')
    wrapper.unmount()
  })
})
