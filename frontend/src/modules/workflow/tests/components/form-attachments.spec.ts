/**
 * form-attachments.ts：流程表单附件的上传与打开
 *
 * 锁定：先在浏览器里核对类型，不合的不发请求；发起带流程与版本，办理带待办，子表字段只给数据键不给行号；
 * 打开时现取地址；没传完、没传上的文件算未完成，隐藏字段里的不算
 */
import type { FormAttachmentScope } from '@/modules/workflow/components/form-attachments'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { attachmentHref, attachmentIdOf, hasPendingAttachments, openFormAttachment, uploadFormAttachment } from '@/modules/workflow/components/form-attachments'
import { approvals } from '~/contracts'
import { assertUploadAllowed } from '~/files'
import { uploadForm } from '~/request'

vi.mock('~/files', () => ({
  assertUploadAllowed: vi.fn(async () => {}),
}))
vi.mock('~/request', async importOriginal => ({
  ...await importOriginal<typeof import('~/request')>(),
  uploadForm: vi.fn(async () => ({ fileId: 'f-1' })),
}))

const LAUNCH: FormAttachmentScope = { kind: 'launch', name: 'leave', version: 3 }
const TASK: FormAttachmentScope = { kind: 'approval', instanceId: 'i-1', taskId: 't-1' }

/** 渲染器给的上传请求 */
function request(path: (number | string)[]) {
  return {
    file: new File(['x'], 'invoice.pdf', { type: 'application/pdf' }),
    path,
    onProgress: vi.fn(),
    signal: new AbortController().signal,
  }
}

/** 上传用的地址，拆成路径与查询参数 */
function uploadedTo() {
  const [path, query] = vi.mocked(uploadForm).mock.lastCall![0].split('?')
  return {
    path,
    query: Object.fromEntries(new URLSearchParams(query)),
  }
}

beforeEach(() => {
  vi.mocked(uploadForm).mockClear()
  vi.mocked(assertUploadAllowed).mockClear()
})

afterEach(() => {
  vi.restoreAllMocks()
})

describe('上传', () => {
  it('发起时带流程与版本，办理时带待办；子表里的字段去掉行号', async () => {
    const sent = request(['items', 2, 'proof'])
    await expect(uploadFormAttachment(LAUNCH, sent)).resolves.toEqual({ id: 'f-1' })
    expect(uploadedTo()).toEqual({
      path: '/api/workflow-forms/attachments',
      query: { field: 'items.proof', name: 'leave', version: '3' },
    })
    const [, form, options] = vi.mocked(uploadForm).mock.lastCall!
    expect((form.get('file') as File).name).toBe('invoice.pdf')
    expect(options).toEqual({ onProgress: sent.onProgress, signal: sent.signal })

    await uploadFormAttachment(TASK, request(['contract']))
    expect(uploadedTo().query).toEqual({ field: 'contract', taskId: 't-1' })
  })

  it('类型不收的不发请求', async () => {
    vi.mocked(assertUploadAllowed).mockRejectedValueOnce(new Error('不收'))
    await expect(uploadFormAttachment(LAUNCH, request(['invoices']))).rejects.toThrow('不收')
    expect(assertUploadAllowed).toHaveBeenCalledWith(expect.any(File), { attachment: 'workflow-form' })
    expect(uploadForm).not.toHaveBeenCalled()
  })
})

describe('打开', () => {
  it('每次现取地址，在新标签页打开', async () => {
    const presign = vi.spyOn(approvals, 'presignAttachment').mockResolvedValue({ fileId: 'f-1', url: 'https://files.example.com/f-1', expiresAt: null })
    const opened = vi.spyOn(window, 'open').mockReturnValue(null)

    await openFormAttachment(TASK, 'f-1')

    expect(presign).toHaveBeenCalledWith({ id: 'i-1', fileId: 'f-1', taskId: 't-1' })
    expect(opened).toHaveBeenCalledWith('https://files.example.com/f-1', '_blank', 'noopener')
  })

  it('点附件链接里的任何一处都认得出文件，别的链接与空白处认不出', () => {
    const box = document.createElement('div')
    box.innerHTML = `<a href="${attachmentHref('f-1')}"><span>invoice.pdf</span></a><a href="/other">x</a><p></p>`
    const ids: (null | string)[] = []
    box.addEventListener('click', (event) => {
      ids.push(attachmentIdOf(event))
      event.preventDefault()
    })
    for (const selector of ['span', 'a[href="/other"]', 'p'])
      box.querySelector(selector)!.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true }))
    expect(ids).toEqual(['f-1', null, null])
  })
})

describe('没传完的文件', () => {
  /** 摆一个带待传文件的上传控件 */
  function field(files: File[], hidden = false): HTMLElement {
    const box = document.createElement('div')
    box.hidden = hidden
    box.append(Object.assign(document.createElement('xh-file-upload'), { files }))
    return box
  }

  it('有一个字段里还有待传文件就算没传完，隐藏的字段不算', () => {
    const file = new File(['x'], 'invoice.pdf')
    const form = document.createElement('div')
    form.append(field([]), field([file], true))
    expect(hasPendingAttachments(form)).toBe(false)
    form.append(field([file]))
    expect(hasPendingAttachments(form)).toBe(true)
  })
})
