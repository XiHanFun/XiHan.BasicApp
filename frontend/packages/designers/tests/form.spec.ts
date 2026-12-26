/**
 * 表单渲染器接线（form.ts）的单元测试
 *
 * 锁定：模板文档的解析与报错；字段权限按顶层数据键生效（布局容器不占层级，列表容器整体算一个字段），
 * 没列出的字段取缺省；可写的撤销强制；提交时只留可写的字段；已有的附件补上地址，子表各行里的也补
 */
import type { FormAccess, FormDocument } from '~/designers/form'
import { describe, expect, it, vi } from 'vitest'
import { applyFormAccess, fieldAccess, linkAttachments, parseFormDocument, pickWritable } from '~/designers/form'

const LEAVE = JSON.stringify({
  schemaVersion: 1,
  settings: {},
  children: [
    {
      id: 'n-reason',
      type: 'field',
      kind: 'textarea',
      key: 'reason',
      basic: { label: 'Reason' },
    },
    {
      id: 'n-days',
      type: 'field',
      kind: 'number',
      key: 'days',
      basic: { label: 'Days' },
    },
    {
      id: 'n-grid',
      type: 'container',
      kind: 'grid',
      regions: [
        {
          children: [
            {
              id: 'n-phone',
              type: 'field',
              kind: 'text',
              key: 'phone',
              basic: { label: 'Phone' },
            },
          ],
        },
      ],
    },
    {
      id: 'n-items',
      type: 'container',
      kind: 'subtable',
      key: 'items',
      basic: { title: 'Items' },
      regions: [
        {
          children: [
            {
              id: 'n-item',
              type: 'field',
              kind: 'text',
              key: 'item',
              basic: { label: 'Item' },
            },
          ],
        },
      ],
    },
    { id: 'n-line', type: 'static', kind: 'divider' },
  ],
})

function leave(): FormDocument {
  return parseFormDocument(LEAVE)
}

describe('解析模板文档', () => {
  it('收下格式版本对、带节点数组的文档', () => {
    expect(leave().children).toHaveLength(5)
  })

  it('不是对象、格式版本不对或没有节点数组时抛错', () => {
    expect(() => parseFormDocument('[]')).toThrow(TypeError)
    expect(() => parseFormDocument('{"schemaVersion":2,"settings":{},"children":[]}')).toThrow(TypeError)
    expect(() => parseFormDocument('{"schemaVersion":1,"settings":{}}')).toThrow(TypeError)
    expect(() => parseFormDocument('{')).toThrow(SyntaxError)
  })
})

describe('给附件补地址', () => {
  const expense = parseFormDocument(JSON.stringify({
    schemaVersion: 1,
    settings: {},
    children: [
      {
        id: 'n-note',
        type: 'field',
        kind: 'text',
        key: 'note',
        basic: {},
      },
      {
        id: 'n-grid',
        type: 'container',
        kind: 'grid',
        regions: [
          {
            children: [
              {
                id: 'n-invoices',
                type: 'field',
                kind: 'file',
                key: 'invoices',
                basic: {},
              },
            ],
          },
        ],
      },
      {
        id: 'n-items',
        type: 'container',
        kind: 'subtable',
        key: 'items',
        regions: [
          {
            children: [
              {
                id: 'n-proof',
                type: 'field',
                kind: 'file',
                key: 'proof',
                basic: {},
              },
            ],
          },
        ],
      },
    ],
  }))
  const hrefOf = (id: string) => `#${id}`

  it('顶层与子表各行里的附件都补，别的字段、没填的与认不出的项不动', () => {
    const values = {
      note: [
        { id: 'x' },
      ],
      invoices: [
        { id: 'a', name: 'a.pdf' },
        'broken',
        { name: 'no-id.pdf' },
      ],
      items: [
        {
          proof: [
            { id: 'b', name: 'b.pdf' },
          ],
        },
        { other: 1 },
        null,
      ],
    }
    const before = structuredClone(values)

    expect(linkAttachments(values, expense, hrefOf)).toEqual({
      note: [
        { id: 'x' },
      ],
      invoices: [
        { id: 'a', name: 'a.pdf', url: '#a' },
        'broken',
        { name: 'no-id.pdf' },
      ],
      items: [
        {
          proof: [
            { id: 'b', name: 'b.pdf', url: '#b' },
          ],
        },
        { other: 1 },
        null,
      ],
    })
    // 传进来的数据不改
    expect(values).toEqual(before)
    expect(linkAttachments({}, expense, hrefOf)).toEqual({})
  })
})

describe('字段权限', () => {
  const access: FormAccess = {
    default: 'Read',
    fields: { days: 'Write', phone: 'Hidden' },
  }

  it('没列出的字段取缺省', () => {
    expect([
      fieldAccess(access, 'reason'),
      fieldAccess(access, 'days'),
      fieldAccess(access, 'phone'),
    ]).toEqual(['Read', 'Write', 'Hidden'])
  })

  it('按顶层数据键强制只读与隐藏，可写的撤销强制；布局容器里的字段算顶层，列表里的字段跟着列表', () => {
    const controller = {
      setHidden: vi.fn(),
      setReadOnly: vi.fn(),
    }

    applyFormAccess(controller, leave(), access)

    expect(controller.setHidden.mock.calls).toEqual([
      [
        ['reason'],
        null,
      ],
      [
        ['days'],
        null,
      ],
      [
        ['phone'],
        true,
      ],
      [
        ['items'],
        null,
      ],
    ])
    expect(controller.setReadOnly.mock.calls).toEqual([
      [
        ['reason'],
        true,
      ],
      [
        ['days'],
        null,
      ],
      [
        ['phone'],
        null,
      ],
      [
        ['items'],
        true,
      ],
    ])
  })

  it('提交时只留可写的字段，模板里没有的键也去掉', () => {
    const values = {
      reason: 'Trip',
      days: 3,
      phone: '13800000000',
      items: [],
      extra: 1,
    }

    expect(pickWritable(values, leave(), access)).toEqual({ days: 3 })
    expect(pickWritable(values, leave(), {
      default: 'Write',
      fields: { phone: 'Hidden' },
    })).toEqual({ reason: 'Trip', days: 3, items: [] })
  })
})
