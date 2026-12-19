/**
 * SchemaPage 的导入：模板与浏览器里逐行创建
 */
import type { ListFieldSchema } from '~/components/schema/types'
import { describe, expect, it } from 'vitest'
import { buildImportTemplate, useSchemaImport } from '~/components/schema/useSchemaImport'

const fields: ListFieldSchema[] = [
  {
    key: 'userName',
    title: '用户名',
    dataType: 'string',
    required: true,
  },
  {
    key: 'roleCodes',
    title: '角色码',
    dataType: 'string',
    importHint: '多个用逗号分隔',
  },
]

function csv(...lines: string[]): File {
  return new File([`${lines.join('\r\n')}\r\n`], 'users.csv', { type: 'text/csv' })
}

describe('浏览器里导入', () => {
  it('逐行交给 create，失败的行带着原因留下，汇总按行计', async () => {
    const created: Record<string, unknown>[] = []
    const importer = useSchemaImport({
      fields: () => fields,
      fileName: () => 'identity.users',
      concurrency: 1,
      create: async (record) => {
        if (record.userName === 'ben')
          throw new Error('用户名已被占用')
        created.push(record)
      },
    })
    await importer.loadFile(csv('用户名,角色码', '#说明行', 'amy,auditor', 'ben,', ',viewer'))
    expect(importer.validRows.value).toHaveLength(2)

    const summary = await importer.run()
    expect(created).toEqual([
      { userName: 'amy', roleCodes: 'auditor' },
    ])
    expect(summary).toEqual({ total: 3, success: 1, failed: 2 })
    expect(importer.errorRows.value.map(row => row.errors.map(error => error.message))).toEqual([
      ['用户名已被占用'],
      [
        expect.any(String),
      ],
    ])
  })

  it.each([
    ['true / false 文本', 'true', 'false'],
    ['1 / 0 数字', 1, 0],
    ['1 / 0 文本', '1', '0'],
  ])('带选项的布尔字段（选项值是 %s）：按名称填的换成对应的是与否', async (_, yes, no) => {
    const importer = useSchemaImport({
      fields: () => [
        {
          key: 'code',
          title: '编码',
          dataType: 'string',
        },
        {
          key: 'enabled',
          title: '启用',
          dataType: 'boolean',
          options: [
            { label: '启用', value: yes },
            { label: '停用', value: no },
          ],
        },
      ],
      fileName: () => 'settings.dicts',
      create: async () => undefined,
    })

    await importer.loadFile(csv('编码,启用', 'a,启用', 'b,停用'))

    expect(importer.validRows.value.map(row => row.record)).toEqual([
      { code: 'a', enabled: true },
      { code: 'b', enabled: false },
    ])
  })

  it('模板说明行用字段自己的取值提示', () => {
    expect(buildImportTemplate(fields).split('\r\n')[1]).toContain('多个用逗号分隔')
  })
})
