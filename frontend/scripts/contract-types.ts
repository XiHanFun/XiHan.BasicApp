/*
 * 把后端导出的 contracts/openapi.json 写成 packages/contracts/types.ts 的正文，由 gen-contracts.mjs 调用
 *
 * 只认后端导出会用到的写法，遇到别的就报错并指出在哪个操作的哪个字段，不猜，也不悄悄写成 unknown；
 * 后端真用上了新写法，在这里补上对应的分支和用例
 */

/** 契约里的一个 schema；只列决定类型的键和要写进注释的键，长度、范围这类约束不影响类型 */
export interface ContractSchema {
  $ref?: string
  type?: string | string[]
  enum?: unknown[]
  anyOf?: ContractSchema[]
  items?: ContractSchema
  properties?: Record<string, ContractSchema>
  required?: string[]
  additionalProperties?: ContractSchema | boolean
  format?: string
  description?: string
  [keyword: string]: unknown
}

/** 请求体或响应的内容：媒体类型 → schema */
type Content = Record<string, { schema?: ContractSchema }>

interface ContractParameter {
  name: string
  in: string
  required?: boolean
  description?: string
  schema?: ContractSchema
}

interface ContractOperation {
  operationId?: string
  parameters?: ContractParameter[]
  requestBody?: { content?: Content, required?: boolean, description?: string }
  responses?: Record<string, { content?: Content, description?: string }>
}

export interface ContractDocument {
  paths?: Record<string, Record<string, ContractOperation>>
  components?: { schemas?: Record<string, ContractSchema> }
}

/** 每一级缩进 */
const INDENT = '    '

/** 决定类型的写法，一个 schema 只能用其中一种 */
const SHAPES = ['$ref', 'anyOf', 'enum', 'type']

/** 认得的 schema 键；不在这里的一律报错 */
const SCHEMA_KEYS = [
  ...SHAPES,
  // 对象与数组的内容
  'additionalProperties',
  'items',
  'properties',
  'required',
  // 只写进注释或只是约束，不影响类型
  'description',
  'format',
  'maxItems',
  'maxLength',
  'maximum',
  'minItems',
  'minLength',
  'minimum',
  'pattern',
  'title',
]

/** 路径下认得的请求方法 */
const METHODS = [
  'delete',
  'get',
  'patch',
  'post',
  'put',
]

const PRIMITIVES: Record<string, string> = {
  boolean: 'boolean',
  integer: 'number',
  null: 'null',
  number: 'number',
  string: 'string',
}

/** 有不认得的键就报错；at 是它在契约里的位置 */
function expectKeys(node: object, known: string[], at: string) {
  const unknown = Object.keys(node).filter(key => !known.includes(key))
  if (unknown.length > 0)
    throw new Error(`[gen:contracts] ${at}：没见过的写法 ${unknown.join('、')}，在 scripts/contract-types.ts 里补上再生成`)
}

/** 成员名：能直接写的不加引号 */
function memberName(name: string): string {
  return /^[A-Z_$][\w$]*$/i.test(name)
    ? name
    : JSON.stringify(name)
}

/** 说明写成 JSDoc，编辑器里悬停能看到；没有说明即空串 */
function comment(node: { description?: string, format?: string }, pad: string): string {
  const lines = [
    ...(node.format
      ? [`Format: ${node.format}`]
      : []),
    ...(node.description
      ? `@description ${node.description}`.split(/\r?\n/)
      : []),
  ].map(line => line.replaceAll('*/', '*\\/'))
  if (lines.length === 0)
    return ''
  if (lines.length === 1)
    return `${pad}/** ${lines[0]} */\n`
  return `${pad}/**\n${lines.map(line => `${pad} * ${line}`.trimEnd()).join('\n')}\n${pad} */\n`
}

/** 对象类型：固定字段逐个列出，字典写成索引签名，两样都没有的是空对象 */
function objectType(schema: ContractSchema, pad: string, at: string): string {
  const inner = pad + INDENT
  const properties = Object.entries(schema.properties ?? {})
  const dictionary = schema.additionalProperties
  if (dictionary !== undefined) {
    // 索引签名管得到全部字段，和固定字段写在一起会互相冲突；布尔值也没有对应的类型
    if (typeof dictionary === 'boolean' || properties.length > 0)
      throw new Error(`[gen:contracts] ${at}：additionalProperties 只认单独使用、值是 schema 的字典`)
    return `{\n${inner}[key: string]: ${schemaType(dictionary, inner, `${at}.*`)};\n${pad}}`
  }
  if (properties.length === 0)
    return 'Record<string, never>'
  const required = new Set(schema.required)
  const members = properties.map(([name, property]) => {
    const optional = required.has(name)
      ? ''
      : '?'
    return `${comment(property, inner)}${inner}${memberName(name)}${optional}: ${schemaType(property, inner, `${at}.${name}`)};`
  })
  return `{\n${members.join('\n')}\n${pad}}`
}

/** 数组类型：元素是联合时要加括号，否则 [] 只管到最后一个成员 */
function arrayType(schema: ContractSchema, pad: string, at: string): string {
  if (!schema.items)
    throw new Error(`[gen:contracts] ${at}：数组没有写元素类型 items`)
  const members = unionMembers(schema.items, pad, `${at}[]`)
  return members.length > 1
    ? `(${members.join(' | ')})[]`
    : `${members[0]}[]`
}

/** 一个 schema 对应的联合成员，去掉重复的（整数与小数都是 number）；只有一个即不是联合 */
function unionMembers(schema: ContractSchema, pad: string, at: string): string[] {
  expectKeys(schema, SCHEMA_KEYS, at)
  // 枚举总带着 type，其余几种各自单独出现；混着用的意思是取交集，这里不处理
  const shapes = SHAPES.filter(key => key in schema && !(key === 'type' && 'enum' in schema))
  if (shapes.length > 1)
    throw new Error(`[gen:contracts] ${at}：${shapes.join(' 与 ')} 不能一起用`)

  if (schema.$ref !== undefined) {
    const name = /^#\/components\/schemas\/([^/]+)$/.exec(schema.$ref)?.[1]
    if (!name)
      throw new Error(`[gen:contracts] ${at}：只认指向 components/schemas 的引用，这里是 ${schema.$ref}`)
    return [`components["schemas"][${JSON.stringify(name)}]`]
  }
  if (schema.enum) {
    return [
      ...new Set(schema.enum.map(value => JSON.stringify(value))),
    ]
  }
  if (schema.anyOf) {
    return [
      ...new Set(schema.anyOf.flatMap(option => unionMembers(option, pad, at))),
    ]
  }
  // 什么限制都没写的是任意值，后端的 object / JsonElement 就这样导出
  if (schema.type === undefined)
    return ['unknown']

  return [
    ...new Set([schema.type].flat().map((type) => {
      if (type === 'object')
        return objectType(schema, pad, at)
      if (type === 'array')
        return arrayType(schema, pad, at)
      const primitive = PRIMITIVES[type]
      if (!primitive)
        throw new Error(`[gen:contracts] ${at}：没见过的类型 ${type}`)
      return primitive
    })),
  ]
}

/** 一个 schema 的类型写法 */
function schemaType(schema: ContractSchema, pad: string, at: string): string {
  return unionMembers(schema, pad, at).join(' | ')
}

/** 请求体或响应：按媒体类型列出内容；没有内容的（如 204）写成 never */
function contentType(content: Content | undefined, pad: string, at: string): string {
  const inner = pad + INDENT
  const media = Object.entries(content ?? {})
  if (media.length === 0)
    return `{\n${inner}content?: never;\n${pad}}`
  const lines = media.map(([name, value]) => {
    expectKeys(value, ['schema'], `${at} ${name}`)
    return `${inner}${INDENT}${JSON.stringify(name)}: ${schemaType(value.schema ?? {}, inner + INDENT, at)};`
  })
  return `{\n${inner}content: {\n${lines.join('\n')}\n${inner}};\n${pad}}`
}

/** 某一处（路径或查询串）的参数；一个必填的都没有时整组可选，没有参数的写成 never */
function parameterGroup(parameters: ContractParameter[], place: string, pad: string, at: string): string {
  const inner = pad + INDENT
  const group = parameters.filter(parameter => parameter.in === place)
  if (group.length === 0)
    return `${pad}${place}?: never;`
  const members = group.map((parameter) => {
    const optional = parameter.required ? '' : '?'
    return `${comment({ description: parameter.description }, inner)}${inner}${memberName(parameter.name)}${optional}: ${schemaType(parameter.schema ?? {}, inner, `${at}.${parameter.name}`)};`
  })
  const optional = group.some(parameter => parameter.required)
    ? ''
    : '?'
  return `${pad}${place}${optional}: {\n${members.join('\n')}\n${pad}};`
}

/** 一个操作：参数、请求体与各状态码的响应 */
function operationType(id: string, operation: ContractOperation): string {
  const pad = INDENT.repeat(2)
  const inner = pad + INDENT
  const parameters = operation.parameters ?? []
  for (const parameter of parameters) {
    expectKeys(parameter, [
      'description',
      'in',
      'name',
      'required',
      'schema',
    ], `${id} 的参数`)
    // 令牌、区域这些请求头由请求层统一带，不是操作的参数
    if (parameter.in !== 'path' && parameter.in !== 'query')
      throw new Error(`[gen:contracts] ${id}：参数 ${parameter.name} 在 ${parameter.in} 里，只认 path 与 query`)
  }

  const lines = [
    `${pad}parameters: {`,
    parameterGroup(parameters, 'query', inner, id),
    parameterGroup(parameters, 'path', inner, id),
    `${pad}};`,
  ]
  const body = operation.requestBody
  if (body) {
    expectKeys(body, ['content', 'description', 'required'], `${id} 的请求体`)
    lines.push(`${comment({ description: body.description }, pad)}${pad}requestBody${body.required ? '' : '?'}: ${contentType(body.content, pad, `${id} 的请求体`)};`)
  }
  else {
    lines.push(`${pad}requestBody?: never;`)
  }
  lines.push(`${pad}responses: {`)
  for (const [status, response] of Object.entries(operation.responses ?? {})) {
    const at = `${id} 的响应 ${status}`
    expectKeys(response, ['content', 'description'], at)
    lines.push(`${comment({ description: response.description }, inner)}${inner}${status}: ${contentType(response.content, inner, at)};`)
  }
  lines.push(`${pad}};`)
  return `${INDENT}${JSON.stringify(id)}: {\n${lines.join('\n')}\n${INDENT}};`
}

/** 生成 types.ts 的正文：components 是具名类型，operations 是每个操作的参数、请求体与响应 */
export function renderTypes(document: ContractDocument): string {
  const pad = INDENT.repeat(2)
  const schemas = Object.entries(document.components?.schemas ?? {}).map(([name, schema]) =>
    `${comment(schema, pad)}${pad}${memberName(name)}: ${schemaType(schema, pad, name)};`)

  const operations: string[] = []
  for (const [path, methods] of Object.entries(document.paths ?? {})) {
    // 路径这一级只认请求方法：公共参数之类写在这里的，会漏进每个操作
    expectKeys(methods, METHODS, path)
    for (const operation of Object.values(methods)) {
      // 没有操作 ID 的端点前端没有名字可调，不生成
      if (operation.operationId)
        operations.push(operationType(operation.operationId, operation))
    }
  }

  return [
    'export interface components {',
    `${INDENT}schemas: {`,
    ...schemas,
    `${INDENT}};`,
    '}',
    'export interface operations {',
    ...operations,
    '}',
    '',
  ].join('\n')
}
