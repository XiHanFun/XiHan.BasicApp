import type { ContractDocument, ContractSchema } from '../../../scripts/contract-types'
import { describe, expect, it } from 'vitest'
import { renderTypes } from '../../../scripts/contract-types'

/** 只含一个具名 schema 的文档写出的类型，去掉外层，只留 Sample 的那一段 */
function typeOf(schema: ContractSchema): string {
  const text = renderTypes({
    components: {
      schemas: { Sample: schema },
    },
  })
  return /^ {8}Sample: ([\s\S]*?);\n {4}\};/m.exec(text)![1]!
}

/** 只含一个操作的文档，操作 ID 固定为 samples.get */
function operation(value: Record<string, unknown>): ContractDocument {
  return {
    paths: {
      '/api/samples': {
        get: { operationId: 'samples.get', ...value },
      },
    },
  }
}

/** 契约里的每种写法对应的类型 */
describe('schema types', () => {
  it.each<[string, ContractSchema, string]>([
    [
      '整数与小数都是 number',
      {
        type: ['integer', 'number'],
      },
      'number',
    ],
    [
      '可空写成与 null 的联合',
      {
        type: ['string', 'null'],
      },
      'string | null',
    ],
    [
      '引用',
      { $ref: '#/components/schemas/Other' },
      'components["schemas"]["Other"]',
    ],
    [
      '引用或 null',
      {
        anyOf: [
          { $ref: '#/components/schemas/Other' },
          { type: 'null' },
        ],
      },
      'components["schemas"]["Other"] | null',
    ],
    [
      '枚举取字面量，不取 type',
      {
        type: 'string',
        enum: ['Read', 'Write'],
      },
      '"Read" | "Write"',
    ],
    [
      '数组',
      {
        type: 'array',
        items: { type: 'string' },
      },
      'string[]',
    ],
    [
      '可空数组的 null 在数组外面',
      {
        type: ['array', 'null'],
        items: { type: 'string' },
      },
      'string[] | null',
    ],
    [
      '元素是联合时加括号',
      {
        type: 'array',
        items: {
          type: ['string', 'null'],
        },
      },
      '(string | null)[]',
    ],
    [
      '元素是枚举时加括号',
      {
        type: 'array',
        items: {
          enum: ['Read', 'Write'],
        },
      },
      '("Read" | "Write")[]',
    ],
    [
      '字典',
      {
        type: 'object',
        additionalProperties: { type: 'integer' },
      },
      '{\n            [key: string]: number;\n        }',
    ],
    [
      '没有字段的对象',
      { type: 'object' },
      'Record<string, never>',
    ],
    ['什么都没限制的是任意值', {}, 'unknown'],
  ])('%s', (_, schema, expected) => {
    expect(typeOf(schema)).toBe(expected)
  })

  it('字段不在 required 里即可选，名字不合标识符的加引号', () => {
    expect(typeOf({
      type: 'object',
      required: ['id'],
      properties: {
        'id': { type: 'string' },
        'name': { type: 'string' },
        'x-tag': { type: 'string' },
      },
    })).toBe([
      '{',
      '            id: string;',
      '            name?: string;',
      '            "x-tag"?: string;',
      '        }',
    ].join('\n'))
  })

  it('格式与说明写成注释，说明里的 */ 不会提前结束注释', () => {
    const text = typeOf({
      type: 'object',
      properties: {
        at: { type: 'string', format: 'date-time', description: '发生时间' },
        path: { type: 'string', description: '形如 /api/*/items' },
      },
    })
    expect(text).toContain('/**\n             * Format: date-time\n             * @description 发生时间\n             */\n            at?: string;')
    expect(text).toContain('/** @description 形如 /api/*\\/items */\n            path?: string;')
  })
})

/** 每个操作的参数、请求体与响应 */
describe('operation types', () => {
  it('参数按位置分组，全是选填的一组整组可选', () => {
    const text = renderTypes(operation({
      parameters: [
        {
          name: 'id',
          in: 'path',
          required: true,
          schema: { type: 'string' },
        },
        {
          name: 'keyword',
          in: 'query',
          required: false,
          schema: { type: 'string' },
        },
      ],
    }))
    expect(text).toContain('            query?: {\n                keyword?: string;\n            };')
    expect(text).toContain('            path: {\n                id: string;\n            };')
  })

  it('没有的参数与请求体写成 never', () => {
    const text = renderTypes(operation({}))
    expect(text).toContain('query?: never;')
    expect(text).toContain('path?: never;')
    expect(text).toContain('requestBody?: never;')
  })

  it('请求体按 required 决定可选，没有内容的响应写成 never', () => {
    const content = {
      'application/json': {
        schema: { type: 'string' },
      },
    }
    expect(renderTypes(operation({
      requestBody: { required: true, content },
    }))).toContain('requestBody: {\n            content: {\n                "application/json": string;')
    expect(renderTypes(operation({
      requestBody: { content },
    }))).toContain('requestBody?: {')
    expect(renderTypes(operation({
      responses: {
        204: { description: '已删除' },
      },
    }))).toContain('/** @description 已删除 */\n            204: {\n                content?: never;\n            };')
  })

  it('没有操作 ID 的端点不生成', () => {
    expect(renderTypes({
      paths: {
        '/healthz': { get: {} },
      },
    })).toBe(renderTypes({}))
  })
})

/** 没见过的写法要报错并指出位置，不能悄悄写成 unknown */
describe('unsupported contracts', () => {
  it.each<[string, ContractSchema, string]>([
    [
      '不认得的键',
      {
        type: 'object',
        properties: {
          x: { oneOf: [] },
        },
      },
      'Sample.x：没见过的写法 oneOf',
    ],
    [
      '不认得的类型',
      {
        type: 'object',
        properties: {
          x: {
            type: 'array',
            items: { type: 'file' },
          },
        },
      },
      'Sample.x[]：没见过的类型 file',
    ],
    [
      '别处的引用',
      { $ref: '#/components/responses/Other' },
      'Sample：只认指向 components/schemas 的引用',
    ],
    [
      '引用旁边再写类型',
      { $ref: '#/components/schemas/Other', type: 'object' },
      'Sample：$ref 与 type 不能一起用',
    ],
    [
      '没写元素类型的数组',
      { type: 'array' },
      'Sample：数组没有写元素类型 items',
    ],
    [
      '固定字段与字典混用',
      {
        type: 'object',
        properties: { a: {} },
        additionalProperties: {},
      },
      'Sample：additionalProperties 只认单独使用',
    ],
    [
      '字典的值是布尔',
      { type: 'object', additionalProperties: true },
      'Sample：additionalProperties 只认单独使用',
    ],
  ])('%s', (_, schema, message) => {
    expect(() => typeOf(schema)).toThrow(message)
  })

  it('路径与查询串以外的参数、写在路径上的公共参数', () => {
    expect(() => renderTypes(operation({
      parameters: [
        { name: 'X-Trace', in: 'header' },
      ],
    }))).toThrow('samples.get：参数 X-Trace 在 header 里')
    expect(() => renderTypes({
      paths: {
        '/api/samples': { parameters: {} },
      },
    })).toThrow('/api/samples：没见过的写法 parameters')
  })
})
