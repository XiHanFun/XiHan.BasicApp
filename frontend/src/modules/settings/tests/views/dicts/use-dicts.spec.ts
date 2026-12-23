import type { DictForm, DictItemForm, EditorMode } from '@/modules/settings/views/dicts/use-dicts'
import { describe, expect, it } from 'vitest'
import { buildDictItemTree, dictItemParentOptions, dictItemProblems, dictItemsResource, dictProblems, dictsResource, findDictItem, loadDictItemTree, useDictEditor, useDictItemEditor } from '@/modules/settings/views/dicts/use-dicts'
import { configureRequest } from '~/request'

function t(key: string, values?: Record<string, unknown>) {
  return `${key}${values
    ? JSON.stringify(values)
    : ''}`
}

/** 只留报了问题的字段 */
function problemsOf(problems: Record<string, false | null | string | undefined>) {
  return Object.fromEntries(Object.entries(problems).filter(([, message]) => message))
}

function dictProblemsOf(form: DictForm, mode: EditorMode) {
  return problemsOf(dictProblems(t, form, mode))
}

function itemProblemsOf(form: DictItemForm, mode: EditorMode) {
  return problemsOf(dictItemProblems(t, form, mode))
}

function json(status: number, body: object, contentType = 'application/json'): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': contentType },
  })
}

function dict(id: string, code: string, isPlatform: boolean, extra: Record<string, unknown> = {}) {
  return {
    id,
    ownerTenantId: isPlatform ? 'platform' : 'acme',
    isPlatform,
    code,
    name: code,
    category: null,
    description: null,
    isBuiltIn: false,
    status: 'Active',
    order: 0,
    createdAt: '2026-10-28T00:00:00Z',
    ...extra,
  }
}

function item(id: string, code: string, parentId: null | string, depth: number, extra: Record<string, unknown> = {}) {
  return {
    id,
    dictId: 'd-1',
    parentId,
    code,
    name: code,
    value: null,
    description: null,
    metadata: null,
    isDefault: false,
    status: 'Active',
    order: 0,
    depth,
    createdAt: '2026-10-28T00:00:00Z',
    ...extra,
  }
}

// 深度优先平铺：华东 › 上海 › 浦东，华北
const flatItems = [
  item('i-1', 'east', null, 0),
  item('i-2', 'shanghai', 'i-1', 1),
  item('i-3', 'pudong', 'i-2', 2),
  item('i-4', 'north', null, 0),
]

interface Call { method: string, url: string, body: unknown }

function record(respond: (call: Call) => Response): Call[] {
  const calls: Call[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      const call = {
        method: init?.method ?? 'GET',
        url: String(url),
        body: init?.body
          ? JSON.parse(String(init.body))
          : undefined,
      }
      calls.push(call)
      return respond(call)
    }) as unknown as typeof fetch,
  })
  return calls
}

describe('dictsResource', () => {
  it('把 SchemaPage 的查询换成 dicts.list 的分页请求，结果换回 SchemaPage 的分页结构', async () => {
    const calls = record(() => json(200, {
      items: [
        dict('d-1', 'region', false),
      ],
      total: 21,
      page: { index: 2, size: 20 },
    }))
    const result = await dictsResource().page!({
      page: 2,
      pageSize: 20,
      filters: {
        keyword: ' reg ',
        owner: 'tenant',
        status: 'Active',
        isBuiltIn: 'false',
        category: 'geo',
      },
      sorts: [
        { field: 'code', order: 'desc' },
      ],
    })
    expect(calls[0]).toMatchObject({ method: 'POST', url: '/api/dicts:list' })
    expect(calls[0]!.body).toEqual({
      page: { index: 2, size: 20 },
      keyword: 'reg',
      filters: [
        { field: 'owner', operator: 'eq', value: 'tenant' },
        { field: 'status', operator: 'eq', value: 'Active' },
        { field: 'isBuiltIn', operator: 'eq', value: 'false' },
        { field: 'category', operator: 'eq', value: 'geo' },
      ],
      sorts: [
        { field: 'code', descending: true },
      ],
    })
    expect(result.items.map(d => d.code)).toEqual(['region'])
    expect(result.page).toMatchObject({
      totalCount: 21,
      pageIndex: 2,
      totalPages: 2,
      startRecord: 21,
      endRecord: 21,
      isLastPage: true,
    })
  })

  it('删除被后端逐项拒绝时带着原因抛出；启停整体覆盖更新；导入把记录换成新建请求', async () => {
    const calls = record((call) => {
      if (call.method === 'DELETE') {
        return json(200, {
          succeeded: [],
          failed: [
            { id: 'd-1', code: 'SETTINGS_CONFLICT_004', message: 'SETTINGS_CONFLICT_004 的原因' },
          ],
        })
      }
      if (call.method === 'GET')
        return json(200, dict('d-1', 'region', false, { category: 'geo', description: 'Regions', order: 3 }))
      if (call.method === 'PUT')
        return json(200, dict('d-1', 'region', false, { status: 'Disabled' }))
      return json(201, dict('d-2', 'color', false))
    })
    const resource = dictsResource()
    await expect(resource.remove!('d-1')).rejects.toThrow('SETTINGS_CONFLICT_004 的原因')
    expect(calls[0]!.url).toContain('/api/dicts?ids=d-1')

    await resource.updateStatus!('d-1', false)
    expect(calls.find(c => c.method === 'PUT')).toMatchObject({
      url: '/api/dicts/d-1',
      body: {
        name: 'region',
        category: 'geo',
        description: 'Regions',
        order: 3,
        status: 'Disabled',
      },
    })

    await resource.create!({
      code: ' color ',
      name: 'Color',
      category: '',
      order: 5,
    })
    expect(calls.find(c => c.method === 'POST')!.body).toEqual({
      code: 'color',
      name: 'Color',
      category: null,
      description: null,
      order: 5,
    })
  })
})

describe('dictItemsResource', () => {
  it('分页列出当前字典的项：dictId 固定进筛选，关键字与状态随搜索栏；可维护时带删除、启停与导入', async () => {
    const calls = record((call) => {
      if (call.method === 'POST' && call.url === '/api/dict-items:list') {
        return json(200, {
          items: flatItems.slice(0, 2),
          total: 4,
          page: { index: 1, size: 2 },
        })
      }
      if (call.method === 'DELETE') {
        return json(200, {
          succeeded: [],
          failed: [
            { id: 'i-1', code: 'SETTINGS_CONFLICT_005', message: 'SETTINGS_CONFLICT_005 的原因' },
          ],
        })
      }
      if (call.method === 'GET')
        return json(200, item('i-2', 'shanghai', 'i-1', 1, { metadata: '{"short":"SH"}', isDefault: true }))
      if (call.method === 'PUT')
        return json(200, item('i-2', 'shanghai', 'i-1', 1, { status: 'Disabled' }))
      return json(201, item('i-5', 'west', null, 0))
    })
    const resource = dictItemsResource('d-1', true)
    const result = await resource.page!({
      page: 1,
      pageSize: 2,
      filters: { keyword: ' sh ', status: 'Active' },
      sorts: [
        { field: 'order', order: 'asc' },
      ],
    })
    expect(calls[0]!.body).toEqual({
      page: { index: 1, size: 2 },
      keyword: 'sh',
      filters: [
        { field: 'status', operator: 'eq', value: 'Active' },
        { field: 'dictId', operator: 'eq', value: 'd-1' },
      ],
      sorts: [
        { field: 'order', descending: false },
      ],
    })
    expect(result.items.map(n => n.code)).toEqual(['east', 'shanghai'])
    expect(result.page).toMatchObject({
      totalCount: 4,
      pageIndex: 1,
      totalPages: 2,
      hasNext: true,
    })

    await expect(resource.remove!('i-1')).rejects.toThrow('SETTINGS_CONFLICT_005 的原因')

    await resource.updateStatus!('i-2', false)
    expect(calls.find(c => c.method === 'PUT')).toMatchObject({
      url: '/api/dict-items/i-2',
      body: {
        name: 'shanghai',
        parentId: 'i-1',
        metadata: '{"short":"SH"}',
        isDefault: true,
        status: 'Disabled',
      },
    })

    await resource.create!({
      code: 'west',
      name: 'West',
      value: '',
      isDefault: true,
      order: 2,
    })
    expect(calls.find(c => c.method === 'POST' && c.url === '/api/dict-items')).toMatchObject({
      url: '/api/dict-items',
      body: {
        dictId: 'd-1',
        code: 'west',
        name: 'West',
        value: null,
        description: null,
        isDefault: true,
        order: 2,
      },
    })
  })

  it('另一侧的字典只带取数：没有删除、启停与导入入口', () => {
    const resource = dictItemsResource('d-1', false)
    expect(resource.page).toBeTypeOf('function')
    expect(resource.remove).toBeUndefined()
    expect(resource.updateStatus).toBeUndefined()
    expect(resource.create).toBeUndefined()
  })

  it('上级选择与详情用的整棵树走 dict-items.tree：按 parentId 把深度优先的平铺项挂成树', async () => {
    const calls = record(() => json(200, { items: flatItems }))
    const tree = await loadDictItemTree('d-1')
    expect(calls[0]).toMatchObject({ method: 'GET', url: '/api/dict-items:tree?dictId=d-1' })
    expect(tree.map(n => n.code)).toEqual(['east', 'north'])
    expect(tree[0]!.children!.map(n => n.code)).toEqual(['shanghai'])
    expect(tree[0]!.children![0]!.children!.map(n => n.code)).toEqual(['pudong'])
    expect(tree[1]!.children).toBeUndefined()
  })

  it('上级只能选不是自己、也不是自己下级的项；树里按主键能找回节点', () => {
    const tree = buildDictItemTree(flatItems as never)
    const options = dictItemParentOptions(tree, 'i-2')
    expect(options.map(o => o.value)).toEqual(['i-1', 'i-4'])
    expect(options[0]!.children).toBeUndefined()
    expect(dictItemParentOptions(tree)[0]!.children![0]!.children![0]).toMatchObject({ value: 'i-3', label: 'pudong · pudong' })
    expect(findDictItem(tree, 'i-3')?.code).toBe('pudong')
    expect(findDictItem(tree, null)).toBeUndefined()
  })
})

describe('useDictEditor', () => {
  it('另一侧的字典只读；新建发编码，编辑整体覆盖并带状态，保存成功关掉弹窗', async () => {
    const calls = record(call => json(call.method === 'POST'
      ? 201
      : 200, dict('d-1', 'region', false)))
    const tenant = useDictEditor(() => false)
    expect(tenant.isOwn(dict('d-0', 'gender', true) as never)).toBe(false)
    expect(tenant.isOwn(dict('d-1', 'region', false) as never)).toBe(true)
    expect(tenant.isOwn(null)).toBe(false)

    tenant.startCreate()
    expect(tenant.mode.value).toBe('create')
    Object.assign(tenant.form, {
      code: ' region ',
      name: 'Region',
      category: ' ',
      order: null,
    })
    await tenant.submit()
    expect(tenant.open.value).toBe(false)
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/dicts',
      body: {
        code: 'region',
        name: 'Region',
        category: null,
        description: null,
        order: 0,
      },
    })

    tenant.startEdit(dict('d-1', 'region', false, { category: 'geo', order: 4 }) as never)
    expect(tenant.isEdit.value).toBe(true)
    expect(tenant.form).toMatchObject({
      code: 'region',
      category: 'geo',
      order: 4,
      status: 'Active',
    })
    tenant.form.status = 'Disabled'
    await tenant.submit()
    expect(calls[1]).toMatchObject({ method: 'PUT', url: '/api/dicts/d-1' })
    expect(calls[1]!.body).toEqual({
      name: 'region',
      category: 'geo',
      description: null,
      order: 4,
      status: 'Disabled',
    })
  })

  it('保存被后端拒绝（校验或冲突）时带着后端文案抛出，由页面提示，弹窗保持打开', async () => {
    record(() => json(400, {
      code: 'KERNEL_VALIDATION_000',
      status: 400,
      detail: 'invalid',
      traceId: 'x',
      errors: {
        code: ['code taken'],
      },
    }, 'application/problem+json'))
    const editor = useDictEditor(() => true)
    editor.startCreate()
    Object.assign(editor.form, { code: 'gender', name: 'Gender' })
    await expect(editor.submit()).rejects.toThrow('invalid')
    expect(editor.open.value).toBe(true)
    expect(editor.submitting.value).toBe(false)

    record(() => json(409, {
      code: 'SETTINGS_CONFLICT_002',
      status: 409,
      detail: 'code taken',
      traceId: 'x',
    }, 'application/problem+json'))
    await expect(editor.submit()).rejects.toThrow('code taken')
    expect(editor.open.value).toBe(true)
  })

  it('提交前查出全部必填问题：名称必填，编码只在新建时要填', () => {
    const editor = useDictEditor(() => true)
    editor.startCreate()
    expect(dictProblemsOf(editor.form, 'create')).toEqual({
      code: 'common.messages.field_required{"field":"settings.dicts.fields.code"}',
      name: 'common.messages.field_required{"field":"settings.dicts.fields.name"}',
    })
    expect(dictProblemsOf({ ...editor.form, code: '', name: ' ' }, 'edit')).toEqual({
      name: 'common.messages.field_required{"field":"settings.dicts.fields.name"}',
    })
    expect(dictProblemsOf({ ...editor.form, code: 'gender', name: 'Gender' }, 'create')).toEqual({})
  })
})

describe('useDictItemEditor', () => {
  it('新建挂到选中的上级，编辑时上级下拉去掉自己与下级，元数据被后端拒绝时带着文案抛出', async () => {
    const calls = record((call) => {
      if (call.method === 'PUT') {
        return json(400, {
          code: 'SETTINGS_VALIDATION_003',
          status: 400,
          detail: 'not json',
          traceId: 'x',
          errors: {
            metadata: ['not json'],
          },
        }, 'application/problem+json')
      }
      return json(201, item('i-5', 'hangzhou', 'i-1', 1))
    })
    const tree = buildDictItemTree(flatItems as never)
    const editor = useDictItemEditor()

    editor.startCreate(dict('d-1', 'region', false) as never, tree)
    expect(editor.parentOptions.value.map(o => o.value)).toEqual(['i-1', 'i-4'])
    Object.assign(editor.form, {
      code: 'hangzhou',
      name: 'Hangzhou',
      parentId: 'i-1',
      order: 2,
    })
    await editor.submit()
    expect(calls[0]).toMatchObject({ method: 'POST', url: '/api/dict-items' })
    expect(calls[0]!.body).toEqual({
      dictId: 'd-1',
      code: 'hangzhou',
      name: 'Hangzhou',
      parentId: 'i-1',
      value: null,
      description: null,
      metadata: null,
      isDefault: false,
      order: 2,
    })

    editor.startEdit(findDictItem(tree, 'i-2')!, tree)
    expect(editor.isEdit.value).toBe(true)
    expect(editor.form).toMatchObject({ code: 'shanghai', parentId: 'i-1', metadata: '' })
    expect(editor.parentOptions.value.map(o => o.value)).toEqual(['i-1', 'i-4'])
    expect(editor.parentOptions.value[0]!.children).toBeUndefined()
    Object.assign(editor.form, { parentId: 'i-4', metadata: '{bad' })
    await expect(editor.submit()).rejects.toThrow('not json')
    expect(calls[1]).toMatchObject({
      method: 'PUT',
      url: '/api/dict-items/i-2',
      body: { parentId: 'i-4', metadata: '{bad', status: 'Active' },
    })
    expect(editor.open.value).toBe(true)
  })

  it('提交前查出全部必填问题：项名称必填，项编码只在新建时要填', () => {
    const editor = useDictItemEditor()
    editor.startCreate(dict('d-1', 'region', false) as never, [])
    expect(itemProblemsOf(editor.form, 'create')).toEqual({
      code: 'common.messages.field_required{"field":"settings.dicts.item_fields.code"}',
      name: 'common.messages.field_required{"field":"settings.dicts.item_fields.name"}',
    })
    expect(itemProblemsOf({ ...editor.form, code: '', name: ' ' }, 'edit')).toEqual({
      name: 'common.messages.field_required{"field":"settings.dicts.item_fields.name"}',
    })
    expect(itemProblemsOf({ ...editor.form, code: 'hangzhou', name: 'Hangzhou' }, 'create')).toEqual({})
    // 元数据只要是合法 JSON，不限对象
    expect(itemProblemsOf({ ...editor.form, name: 'Hangzhou', metadata: '["a"]' }, 'edit')).toEqual({})
    expect(itemProblemsOf({ ...editor.form, name: 'Hangzhou', metadata: '{bad' }, 'edit')).toEqual({ metadata: 'common.input_problems.json' })
  })
})
