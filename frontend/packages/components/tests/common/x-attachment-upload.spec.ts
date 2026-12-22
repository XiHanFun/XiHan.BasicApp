/**
 * 多个附件的上传（useAttachmentUpload + XAttachmentUpload）
 *
 * 传完只记在这次提交里；换一次提交后晚到的不落进下一次；个数满了不能再选；失败当场提示且不留在清单里
 */
import type { UploadedAttachment } from '~/components/common/attachment-upload'
import { flushPromises, mount } from '@vue/test-utils'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ref } from 'vue'
import { useAttachmentUpload } from '~/components/common/attachment-upload'
import XAttachmentUpload from '~/components/common/XAttachmentUpload.vue'
import { toast } from '~/composables'
import { i18n } from '~/locales'

vi.mock('~/files', async importOriginal => ({
  ...await importOriginal<typeof import('~/files')>(),
  uploadAccept: vi.fn(async () => '.png,.pdf'),
}))

/** 传上去之后的附件，文件 ID 用文件名代替 */
function uploaded(file: File): UploadedAttachment {
  return {
    fileId: file.name,
    fileName: file.name,
    fileSize: file.size,
    contentType: file.type,
  }
}

const png = new File([
  new Uint8Array(2048),
], 'a.png', { type: 'image/png' })
const pdf = new File([
  new Uint8Array(16),
], 'b.pdf', { type: 'application/pdf' })

beforeEach(() => {
  i18n.global.locale.value = 'zh-CN'
  vi.restoreAllMocks()
})

describe('useAttachmentUpload', () => {
  it('记下传完的，上限按传完与在传的一起算，拿掉一个就能再传', async () => {
    const max = ref(2)
    const uploads = useAttachmentUpload({
      source: 'sample',
      max,
      upload: async file => uploaded(file),
    })
    const first = uploads.add(png)
    const second = uploads.add(pdf)
    expect([uploads.uploading.value, uploads.full.value]).toEqual([2, true])
    await Promise.all([first, second])
    expect(uploads.ids.value).toEqual(['a.png', 'b.pdf'])
    expect([uploads.uploading.value, uploads.full.value]).toEqual([0, true])

    uploads.remove('a.png')
    expect(uploads.ids.value).toEqual(['b.pdf'])
    expect(uploads.full.value).toBe(false)
    max.value = 1
    expect(uploads.full.value).toBe(true)
  })

  it('清空后晚到的不落进下一次提交，失败原样抛出', async () => {
    let finish!: () => void
    const uploads = useAttachmentUpload({
      source: 'sample',
      max: 3,
      upload: file => file === png
        ? new Promise((resolve) => {
            finish = () => resolve(uploaded(file))
          })
        : Promise.reject(new Error('太大了')),
    })
    const late = uploads.add(png)
    uploads.clear()
    expect(uploads.uploading.value).toBe(0)
    finish()
    await late
    expect(uploads.items.value).toEqual([])
    expect(uploads.uploading.value).toBe(0)

    await expect(uploads.add(pdf)).rejects.toThrow('太大了')
    expect(uploads.uploading.value).toBe(0)
  })
})

describe('xAttachmentUpload', () => {
  /** 选一个文件，等它传完或失败 */
  async function choose(wrapper: ReturnType<typeof mount>, file: File) {
    const input = wrapper.find('input[type="file"]')
    Object.defineProperty(input.element, 'files', {
      value: [file],
      configurable: true,
    })
    await input.trigger('change')
    await flushPromises()
  }

  it('可选类型取来源的白名单，传完列出文件名与大小，移除钮带文件名', async () => {
    const uploads = useAttachmentUpload({
      source: 'sample',
      max: 1,
      upload: async file => uploaded(file),
    })
    const wrapper = mount(XAttachmentUpload, {
      props: { uploads },
      global: {
        plugins: [i18n],
      },
    })
    await flushPromises()
    expect(wrapper.find('input[type="file"]').attributes('accept')).toBe('.png,.pdf')

    await choose(wrapper, png)
    expect(wrapper.find('li').text()).toContain('a.png')
    expect(wrapper.find('li').text()).toContain('2')
    expect(wrapper.findAll('button').find(button => button.text().includes('上传附件'))!.attributes('disabled')).toBeDefined()

    await wrapper.find('li button[aria-label="移除附件 a.png"]').trigger('click')
    expect(uploads.items.value).toEqual([])
    expect(wrapper.find('li').exists()).toBe(false)
  })

  it('传失败时提示原因，清单里没有它', async () => {
    const danger = vi.spyOn(toast, 'danger').mockImplementation(() => undefined as never)
    const uploads = useAttachmentUpload({
      source: 'sample',
      max: 1,
      upload: async () => {
        throw new Error('存储不可用')
      },
    })
    const wrapper = mount(XAttachmentUpload, {
      props: { uploads },
      global: {
        plugins: [i18n],
      },
    })
    await flushPromises()
    await choose(wrapper, png)
    expect(danger).toHaveBeenCalledWith('存储不可用')
    expect(wrapper.find('li').exists()).toBe(false)
  })
})
