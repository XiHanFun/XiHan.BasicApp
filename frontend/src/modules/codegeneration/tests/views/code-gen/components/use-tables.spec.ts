import type { TableEditForm } from '@/modules/codegeneration/views/code-gen/components/use-tables'
import { describe, expect, it } from 'vitest'
import { actionsConflict, constValuesProblem, enumKey, parseEnabledActions, serializeEnabledActions, tableEditProblems, tablesResource } from '@/modules/codegeneration/views/code-gen/components/use-tables'
import { configureRequest } from '~/request'

describe('包含操作', () => {
  it('空即缺省集合，恰为缺省集合时提交空', () => {
    expect(parseEnabledActions(null)).toEqual([
      'create',
      'update',
      'delete',
      'export',
      'import',
    ])
    expect(parseEnabledActions('print, CREATE ,unknown')).toEqual(['create', 'print'])
    expect(serializeEnabledActions([
      'import',
      'create',
      'update',
      'delete',
      'export',
    ])).toBeNull()
    expect(serializeEnabledActions([])).toBeNull()
    expect(serializeEnabledActions(['print', 'create'])).toBe('create,print')
  })

  it('只勾导入不勾新建是冲突', () => {
    expect(actionsConflict(['import'])).toBe(true)
    expect(actionsConflict(['import', 'create'])).toBe(false)
  })
})

describe('表配置的表单', () => {
  function form(patch: Partial<TableEditForm> = {}): TableEditForm {
    return {
      tableName: 'sys_order',
      tableComment: '',
      className: 'SysOrder',
      namespace: '',
      moduleName: '',
      businessName: '',
      functionName: '',
      author: '',
      templateType: 'Single',
      deliveryType: 'Zip',
      scope: 'All',
      target: 'NewPackage',
      enabledActions: ['create', 'import'],
      databaseType: 'PostgreSql',
      primaryKeyColumn: null,
      treeParentColumn: null,
      treeNameColumn: null,
      masterTableId: null,
      masterForeignKey: null,
      status: 'Active',
      ...patch,
    }
  }

  /** 只留报了问题的字段 */
  function problemsOf(patch: Partial<TableEditForm>) {
    return Object.fromEntries(Object.entries(tableEditProblems(key => key, form(patch))).filter(([, message]) => message))
  }

  it('提交前查出全部问题：表名与类名必填，只勾导入不勾新建报在包含操作上', () => {
    expect(problemsOf({})).toEqual({})
    expect(problemsOf({
      tableName: ' ',
      className: '',
      enabledActions: ['import'],
    })).toEqual({
      tableName: 'codegeneration.code_gen.table_edit.validate_table_name',
      className: 'codegeneration.code_gen.table_edit.validate_class_name',
      enabledActions: 'codegeneration.code_gen.table_edit.validate_import_requires_create',
    })
  })

  it('树表要父列与显示列，主从要主表与外键列；别的模式不看这些列', () => {
    expect(problemsOf({ templateType: 'Tree' })).toEqual({
      treeParentColumn: 'codegeneration.code_gen.table_edit.validate_tree_parent_column',
      treeNameColumn: 'codegeneration.code_gen.table_edit.validate_tree_name_column',
    })
    expect(problemsOf({ templateType: 'Tree', treeParentColumn: 'parent_id', treeNameColumn: 'name' })).toEqual({})
    expect(problemsOf({ templateType: 'MasterDetail', masterTableId: 't-1' })).toEqual({
      masterForeignKey: 'codegeneration.code_gen.table_edit.validate_master_foreign_key',
    })
    expect(problemsOf({ templateType: 'MasterDetail' })).toEqual({
      masterTableId: 'codegeneration.code_gen.table_edit.validate_master_table',
      masterForeignKey: 'codegeneration.code_gen.table_edit.validate_master_foreign_key',
    })
  })
})

describe('enumKey', () => {
  it('契约里的枚举值换成 snake_case 的文案键', () => {
    expect(enumKey('template_type', 'MasterDetail')).toBe('codegeneration.code_gen.enums.template_type.master_detail')
    expect(enumKey('query_type', 'GreaterThanOrEqual')).toBe('codegeneration.code_gen.enums.query_type.greater_than_or_equal')
    expect(enumKey('action', 'create')).toBe('codegeneration.code_gen.enums.action.create')
  })
})

describe('tablesResource', () => {
  it('生成模式与状态多选合成 in', async () => {
    const calls: { url: string, body: unknown }[] = []
    configureRequest({
      baseUrl: '',
      getToken: () => 't',
      fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
        calls.push({
          url: String(url),
          body: init?.body
            ? JSON.parse(String(init.body))
            : undefined,
        })
        return new Response(JSON.stringify({
          items: [],
          total: 0,
          page: { index: 1, size: 20 },
        }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        })
      }) as unknown as typeof fetch,
    })
    await tablesResource().page!({
      page: 1,
      pageSize: 20,
      filters: {},
      conditionFilters: [
        {
          field: 'templateType',
          operator: 3000,
          values: ['Tree', 'MasterDetail'],
        },
      ],
      sorts: [
        { field: 'tableName', order: 'asc' },
      ],
    } as never)
    expect(calls[0]).toMatchObject({
      url: '/api/codegen-tables:list',
      body: {
        filters: [
          { field: 'templateType', operator: 'in', value: 'Tree,MasterDetail' },
        ],
        sorts: [
          { field: 'tableName', descending: false },
        ],
      },
    })
  })
})

describe('常量选项', () => {
  it('选项来源是常量的列要填且是合法 JSON；别的来源与基类的列不查', () => {
    /** 一列常量选项报的问题 */
    const problem = (constValues: null | string, patch: { dictSelectorType?: 'DictSelector', isBase?: boolean } = {}) =>
      constValuesProblem(key => key, {
        constValues,
        dictSelectorType: 'ConstSelector',
        isBase: false,
        ...patch,
      })
    expect(problem('[{"value":1,"label":"启用"}]')).toBe(false)
    expect(problem('[{value:1}]')).toBe('common.input_problems.json')
    expect(problem(null)).toBe('common.messages.field_required')
    expect(problem(' ')).toBe('common.messages.field_required')
    expect(problem('{', { dictSelectorType: 'DictSelector' })).toBe(false)
    expect(problem('{', { isBase: true })).toBe(false)
  })
})
