/**
 * 打印包里会提示给用户的报错跟着界面语言走，不写死中文；带上编码、字段这些定位用的信息
 */
import { createDocument, createElementRegistry, createPage } from '@xihan-print/core'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { setLocale } from '~/locales'
import { registerPrintDataSource, requirePrintDataSource } from '~/printing/data-source-registry'
import { parsePrintTemplateJson } from '~/printing/document'
import { savePreferredPrinter } from '~/printing/printer-preference'
import { clonePrintSampleRecord, createPrintSamplePayload, extractPrintSampleFormSchema, normalizePrintSampleData, setPrintSampleValue } from '~/printing/sample-data'

/** 只有一个文本元素、引用 field 的模板 */
function documentUsing(field: string) {
  const page = createPage({ id: 'page-1' })
  page.elements = [
    createElementRegistry().createElement('text', {
      id: 't',
      x: 0,
      y: 0,
      overrides: {
        content: { kind: 'field', field },
      },
    }),
  ]
  return createDocument({
    pages: [page],
  })
}

/** 会提示给用户的报错：怎么触发，消息里该带什么 */
const FAILURES: [string, () => unknown, string][] = [
  [
    '模板不是 JSON',
    () => parsePrintTemplateJson('{', 'ORDER'),
    'ORDER',
  ],
  [
    '模板根节点不是对象',
    () => parsePrintTemplateJson('[]', 'ORDER'),
    'ORDER',
  ],
  [
    '模板不是当前格式',
    () => parsePrintTemplateJson('{"schemaVersion":0}', 'ORDER'),
    'ORDER',
  ],
  [
    '数据源没注册',
    () => requirePrintDataSource('sales.order'),
    'sales.order',
  ],
  [
    '样例数组里有不是对象的',
    () => normalizePrintSampleData([1]),
    '',
  ],
  [
    '样例不是对象',
    () => normalizePrintSampleData(1),
    '',
  ],
  [
    '样例里有复制不了的值',
    () => clonePrintSampleRecord({
      run: () => {},
    }),
    '',
  ],
  [
    '一条记录都没有',
    () => createPrintSamplePayload([], true),
    '',
  ],
  [
    '字段路径为空',
    () => setPrintSampleValue({}, ' ', 1),
    '',
  ],
  [
    '字段路径无效',
    () => setPrintSampleValue({}, 'a..b', 1),
    'a..b',
  ],
  [
    '字段路径不安全',
    () => setPrintSampleValue({}, 'a.__proto__', 1),
    '__proto__',
  ],
  [
    '打印机偏好没有模板编码',
    () => savePreferredPrinter(' ', 'HP-1'),
    '',
  ],
]

/** 执行一次，取抛出的错误消息 */
function messageOf(run: () => unknown): string {
  try {
    run()
  }
  catch (error) {
    return (error as Error).message
  }
  throw new Error('没有抛错')
}

const CHINESE = /[\u4E00-\u9FFF]/u

beforeEach(async () => {
  setActivePinia(createPinia())
  await setLocale('en-US')
})

afterEach(async () => {
  vi.unstubAllGlobals()
  await setLocale('zh-CN')
})

describe('打印包提示给用户的报错', () => {
  it.each(FAILURES)('%s：英文界面给英文', (_name, run, detail) => {
    const message = messageOf(run)
    expect(message).not.toMatch(CHINESE)
    expect(message).not.toMatch(/^print_service\./u)
    expect(message).toContain(detail)
  })

  it('浏览器存不了打印机偏好：英文界面给英文', () => {
    vi.stubGlobal('localStorage', undefined)
    expect(messageOf(() => savePreferredPrinter('ORDER', 'HP-1'))).not.toMatch(CHINESE)
  })

  it('模板用了数据源没登记的字段：提示跟着界面语言，带字段与数据源编码', () => {
    registerPrintDataSource({
      code: 'messages.order',
      name: 'Order',
      fields: [
        { key: 'code', label: 'Code' },
      ],
      createSampleData: () => ({ code: '1' }),
    })
    const [warning] = extractPrintSampleFormSchema(documentUsing('remark'), 'messages.order').warnings
    expect(warning).not.toMatch(CHINESE)
    expect(warning).toContain('remark')
    expect(warning).toContain('messages.order')
  })
})
