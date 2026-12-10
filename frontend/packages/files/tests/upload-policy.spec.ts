import { describe, expect, it, vi } from 'vitest'
import { assertUploadAllowed, extensionOf, extensionsOf, loadUploadPolicy, typeRejectionOf, uploadAccept, UploadRejectedError } from '~/files'
import { $t } from '~/locales'

const ops = vi.hoisted(() => ({
  uploadPolicy: vi.fn(),
}))

vi.mock('~/contracts', async importOriginal => ({
  ...await importOriginal<typeof import('~/contracts')>(),
  files: ops,
}))

const POLICY = {
  maxBytes: 1024,
  general: ['.pdf', '.png'],
  plugin: ['.xhplugin', '.zip'],
  import: ['.csv', '.xlsx'],
  attachments: [
    {
      source: 'chat',
      extensions: ['.png'],
    },
  ],
}

function fileOf(name: string, size = 10): File {
  return new File([
    new Uint8Array(size),
  ], name)
}

describe('upload policy', () => {
  // 规则整页只取一次：第一次失败的不留，之后取到的一直用
  it('loads the policy once per page and retries after a failure', async () => {
    ops.uploadPolicy.mockRejectedValueOnce(new TypeError('Failed to fetch')).mockResolvedValue(POLICY)

    await expect(loadUploadPolicy()).rejects.toThrow('Failed to fetch')
    await expect(loadUploadPolicy()).resolves.toEqual(POLICY)
    await expect(uploadAccept('Plugin')).resolves.toBe('.xhplugin,.zip')
    expect(ops.uploadPolicy).toHaveBeenCalledTimes(2)
  })

  it('picks the whitelist by purpose, import or attachment source', () => {
    expect(extensionsOf(POLICY, 'General')).toEqual(['.pdf', '.png'])
    expect(extensionsOf(POLICY, 'Plugin')).toEqual(['.xhplugin', '.zip'])
    expect(extensionsOf(POLICY, 'Import')).toEqual(['.csv', '.xlsx'])
    expect(extensionsOf(POLICY, { attachment: 'chat' })).toEqual(['.png'])
    // 没另设的来源同通用
    expect(extensionsOf(POLICY, { attachment: 'forms' })).toEqual(['.pdf', '.png'])
  })

  // 取法同后端：最后一个点起、小写，只认 1–19 个字母与数字
  it('reads the extension the way the back end does', () => {
    expect(extensionOf('Report.PDF')).toBe('.pdf')
    expect(extensionOf('archive.tar.gz')).toBe('.gz')
    expect(extensionOf('README')).toBe('')
    expect(extensionOf('trailing.')).toBe('')
    expect(extensionOf('odd.p-df')).toBe('')
  })

  it('rejects types outside the whitelist and files over the size limit with a localized reason', async () => {
    await expect(assertUploadAllowed(fileOf('report.pdf'), 'General')).resolves.toBeUndefined()
    await expect(assertUploadAllowed(fileOf('shot.png'), { attachment: 'chat' })).resolves.toBeUndefined()

    const cases: Array<[File, Parameters<typeof assertUploadAllowed>[1], string]> = [
      [
        fileOf('setup.exe'),
        'General',
        $t('file_upload.type_not_allowed', { extension: '.exe' }),
      ],
      [
        fileOf('README'),
        'General',
        $t('file_upload.extension_missing', { name: 'README' }),
      ],
      [
        fileOf('report.pdf'),
        { attachment: 'chat' },
        $t('file_upload.type_not_allowed', { extension: '.pdf' }),
      ],
      [
        fileOf('report.pdf', 2048),
        'General',
        $t('file_upload.too_large', { max: '1 KB' }),
      ],
    ]
    for (const [file, scope, message] of cases) {
      const failure = await assertUploadAllowed(file, scope).catch((error: unknown) => error)
      expect(failure).toBeInstanceOf(UploadRejectedError)
      expect((failure as Error).message).toBe(message)
    }
    expect(typeRejectionOf('page.html')).toBe($t('file_upload.type_not_allowed', { extension: '.html' }))
  })
})
