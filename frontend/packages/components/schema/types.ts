/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Tone } from '@xihan-ui/core'
import type { VNodeChild } from 'vue'
import type { SchemaGuide } from './guide'
import type { ImportValueType } from '~/types'
import type { ApiId, PageResult, QueryFilter } from '~/types/contracts'

/**
 * 下拉/标签选项（与 business 常量、组件库 collection 结构兼容）
 */
export interface SchemaSelectOption<TValue extends string | number = string | number> {
  label: string
  value: TValue
}

/**
 * 字段数据类型（决定渲染器与默认搜索控件）
 */
export type SchemaFieldDataType
  = | 'string'
    | 'text'
    | 'number'
    | 'boolean'
    | 'enum'
    | 'date'
    | 'datetime'
    | 'money'
    | 'percent'
    | 'tag'
    | 'json'
    | 'image'
    | 'file'
    | 'avatar'
    | 'email'
    | 'phone'
    | 'url'

/**
 * 列表字段 Schema —— 页面字段的单一事实源
 * 搜索表单、表格列、导出字段、导入模板、详情展示等均由此派生，禁止重复定义
 */
export interface ListFieldSchema<TRow = Record<string, unknown>> {
  /** 字段键（对应数据行与查询参数的属性名） */
  key: string
  /** 列标题（建议为 i18n key） */
  title: string
  /** 数据类型 */
  dataType: SchemaFieldDataType
  /** 是否在表格中可见 */
  visible?: boolean
  /** 是否参与常用搜索 */
  searchable?: boolean
  /** 是否参与高级搜索 */
  advancedSearch?: boolean
  /** 搜索时按区间筛选（date/datetime 字段：渲染区间选择器 + 便捷预设；下发 conditions.filters Between） */
  searchRange?: boolean
  /** 搜索时支持多选（enum/tag 字段：渲染多选下拉；下发 conditions.filters In） */
  searchMultiple?: boolean
  /** 搜索下拉可输入筛选（单选的 enum/tag 字段，选项多时用，如关联表：渲染可搜索下拉，在已取回的选项里筛） */
  searchFilterable?: boolean
  /** 是否可排序（服务端排序） */
  sortable?: boolean
  /** 是否可导出 */
  exportable?: boolean
  /** 是否可导入 */
  importable?: boolean
  /** 导入模板说明行里的取值提示（缺省按数据类型或选项生成） */
  importHint?: string
  /** 是否必填 */
  required?: boolean
  /** 字段级权限码；当前用户无此权限时该字段隐藏 */
  permission?: string
  /** 系统字典编码（字典管理里维护的字典，选项值为字典项编码） */
  dictCode?: string
  /**
   * 异步选项加载器（如外键的关联记录选项）：SchemaPage 挂载时调用，结果注入 options
   * 同一加载器与页面表单下拉并发调用时只发一次请求（按函数引用去重）
   */
  optionsLoader?: () => Promise<ReadonlyArray<SchemaSelectOption>>
  /** 静态下拉 / 标签选项；optionsLoader、dictCode 取到选项时以取到的为准 */
  options?: ReadonlyArray<SchemaSelectOption>
  /** 自定义格式化器标识（由 useFieldFormat 解析，如 maskPhone/maskEmail） */
  formatter?: string
  /** 列宽 */
  width?: number
  /** 最小列宽 */
  minWidth?: number
  /** 固定列 */
  fixed?: 'left' | 'right'
  /** 排序值（越小越靠前） */
  order?: number
  /** 搜索控件占位提示 */
  searchPlaceholder?: string
  /** 自定义单元格渲染（最高优先级，覆盖内置渲染器） */
  render?: (row: TRow) => VNodeChild
  /** 单元格超宽时省略号截断。缺省对走内置渲染的列开启，写了 render 的列须显式声明 */
  ellipsis?: boolean
  /** 树形列：该列承载展开/缩进箭头（仅树形模式生效，应有且仅有一个字段标记） */
  treeColumn?: boolean
  /** 合计里也显示这一列（数字列，连同区分各组合计的列，如币种）；合计由 resource.page 随分页结果给 */
  inTotals?: boolean
}

/**
 * 操作作用域：页面级（工具栏）/ 行级（更多菜单）/ 批量级（批量浮条）
 */
export type SchemaActionScope = 'page' | 'row' | 'batch'

/**
 * 操作 Schema
 */
export interface ActionSchema<TRow = Record<string, unknown>> {
  /** 操作唯一码 */
  key: string
  /** 操作文案（i18n key） */
  title: string
  /** 作用域 */
  scope: SchemaActionScope
  /** 语气：缺省 neutral 出描边钮，其余出实底钮；收进下拉菜单时只有 danger / warning 着色 */
  tone?: Tone
  /** 图标（iconify） */
  icon?: string
  /** 所需权限码；无权限时不渲染 */
  permission?: string
  /** 是否需要二次确认；tone 为 danger 的确认钮转危险色 */
  confirm?: boolean
  /** 确认提示文案；行级操作可传函数按行生成，写明操作对象（如「确定删除「某角色」？」） */
  confirmText?: string | ((row: TRow) => string)
  /** 行级操作可见性判定（如内置数据不可删） */
  visible?: (row: TRow) => boolean
  /** 行级操作禁用判定 */
  disabled?: (row: TRow) => boolean
  /** 批量操作适用的行：声明后按钮写明勾选里适用的条数（如「停用（3）」），一条都不适用或超过一次能提交的条数时置灰 */
  applicable?: (row: TRow) => boolean
}

/**
 * 操作事件载荷（页面级/行级/批量级统一上抛）
 */
export interface SchemaActionPayload<TRow = Record<string, unknown>> {
  /** 操作码 */
  key: string
  /** 作用域 */
  scope: SchemaActionScope
  /** 行级操作携带的行数据 */
  row?: TRow
  /** 批量操作携带的选中行 */
  rows?: TRow[]
}

/** 单条排序规则（字段 + 方向；数组顺序即优先级，越靠前优先级越高） */
export interface SchemaSortRule {
  /** 排序字段（列 key，须可大小写不敏感对应后端实体属性名） */
  field: string
  /** 排序方向 */
  order: 'asc' | 'desc'
}

/**
 * 归一化查询参数 —— 框架向资源层传递的统一查询契约
 * 页面侧资源适配器负责将其映射为具体后端 API 的入参
 */
export interface SchemaQueryParams {
  /** 页码（从 1 开始） */
  page: number
  /** 每页数量 */
  pageSize: number
  /** 多字段排序（数组顺序即优先级；空表示无排序，后端回退默认） */
  sorts?: SchemaSortRule[]
  /** 过滤条件（key → value，来源于 searchable/advancedSearch 字段） */
  filters: Record<string, unknown>
  /** 由区间(searchRange)/多选(searchMultiple)字段派生的后端通用过滤（conditions.filters：Between/In），由框架统一应用 */
  conditionFilters?: QueryFilter[]
}

/**
 * 服务端导入（导入中心）的声明：上传 CSV 或 XLSX，后台以发起人的身份逐格换算、按批调批量导入操作
 * 失败行连同原因写成结果文件，导入历史由后端记
 */
export interface SchemaImportCenter {
  /** 批量导入操作 ID（如 `users.import`）：请求 `{ rows, …其余字段 }`，响应的 `failed` 列出不能导入的行 */
  businessType: string
  /** 与行一起交给批量导入操作的其余字段（如初始密码），提交时取值 */
  parameters?: () => Record<string, unknown>
  /** 字段的取值形状，缺省按 dataType 推断（数字、布尔、日期、日期时间、JSON，其余是文本）；一格多个编码的写 `List` */
  valueTypes?: Readonly<Record<string, ImportValueType>>
}

/** 分页结果，可以连同合计一起给 */
export interface SchemaPageResult<TRow> extends PageResult<TRow> {
  /** 整个查询结果（不只本页）的合计，每行一组（如一个币种一行）；显示哪几列由字段的 inTotals 定 */
  totals?: ReadonlyArray<Partial<TRow>>
}

/**
 * 资源契约 —— 框架仅依赖归一化的 page / remove
 * 与 defineResource 产出兼容（页面侧用适配器包装），亦可手工提供
 */
export interface SchemaResource<TRow> {
  /** 分页查询（列表模式必填；接收归一化参数，返回标准分页结果，可带合计） */
  page?: (params: SchemaQueryParams) => Promise<SchemaPageResult<TRow>>
  /**
   * 树形查询（树形模式必填）—— 返回嵌套数组（含 children），不分页
   * 入参复用 SchemaQueryParams（page/pageSize 可忽略），filters 用于服务端过滤
   */
  tree?: (params: SchemaQueryParams) => Promise<TRow[]>
  /** 删除单条（行级/批量删除依赖） */
  remove?: (id: ApiId) => Promise<void>
  /**
   * 启停单条（批量启用/停用依赖）—— 框架按行调用，enabled=true 启用 / false 停用；
   * 页面适配器负责映射为后端状态更新 API（status 枚举/remark 等由页面填充）
   */
  updateStatus?: (id: ApiId, enabled: boolean) => Promise<unknown>
  /**
   * 新增单条（导入闭环依赖）—— 接收按 importable 字段组装的记录（field.key → 归一化值），
   * 页面适配器负责映射为后端 CreateDto（补默认值/裁剪字段）
   */
  create?: (record: Record<string, unknown>) => Promise<unknown>
  /**
   * 服务端导入（导入闭环依赖，与 create 二选一）—— 后端有批量导入操作时用它：解析、校验与写入都在后端，支持 CSV 与 XLSX
   */
  importCenter?: SchemaImportCenter
  /**
   * 导出中心提交（可选）—— 存在时 SchemaPage 导出按钮提供「提交到导出中心」异步入口（CSV 与 Excel）
   * 后台以发起人的身份逐页调列表操作，导出的列按字段键从响应的一行里取值；用 `~/contracts` 的 `exportCenter()` 生成
   */
  export?: SchemaExportCenter
}

/** 提交到导出中心的配置 */
export interface SchemaExportCenter {
  /** 业务类型：列表操作 ID（如 `users.list`） */
  businessType: string
  /** 查询快照：列表操作的请求（与列表页的分页请求同形） */
  buildQuery?: (params: SchemaQueryParams) => unknown
  /** 列表操作一次返回整份、不分页也不收筛选（筛选在浏览器里做）：只给「全部」 */
  wholeList?: boolean
  /** 列表总带着页面自己的条件（如当前模式、日期区间），去掉筛选就不是这张列表了：不给「全部」 */
  searchOnly?: boolean
  /**
   * 在浏览器里算出来的字段：响应的一行里没有这个键
   * 值是响应里的取值路径（点号接下一层、数组用下标，如 `last.startedAt`、`triggers.0.kind`），`null` 即导出中心不导这一列
   */
  columnPaths?: Readonly<Record<string, null | string>>
}

/**
 * SchemaPage 组件实例上页面常用的方法（经模板 ref 取得）
 */
export interface SchemaPageInstance {
  /** 按当前查询条件重新取数 */
  reload: () => Promise<void>
  /** 按字段把一行格式化成显示文本（选项列取名称、日期按格式、布尔为是/否，空值为空串） */
  formatRow: (row: object) => Record<string, string>
  /** 清空勾选 */
  clearSelection: () => void
  /** 把勾选换成这些行（按 rowKey）：批量操作有失败时只留失败的行 */
  select: (keys: ReadonlyArray<number | string>) => void
}

/**
 * 页面 Schema —— 整页单一事实源
 */
export interface PageSchema<TRow = Record<string, unknown>> {
  /** 页面唯一码（表格设置、搜索设置与条件预设按此维度存储） */
  pageCode: string
  /** 页面名称（i18n key） */
  pageName: string
  /** 后端资源码：只随导入历史记下（import-histories.create 的 resourceCode），缺省记空 */
  resourceCode?: string
  /** 导出按钮所需权限码（精准门控：声明后导出按钮仅在用户拥有该权限时显示；未声明则该页不显示导出） */
  exportPermission?: string
  /** 导入按钮所需权限码（声明后导入按钮仅在用户拥有该权限时显示；缺省则不限制） */
  importPermission?: string
  /**
   * 导入列（缺省取 importable 字段）—— 导入模板与列表列对不上时显式给出：列表一列合并显示了几个字段，或导入要的字段列表里没有；
   * 同样按字段权限过滤、按 order 排序；选项要直接给 options（不经 dictCode / optionsLoader 解析）
   */
  importFields?: ListFieldSchema<TRow>[]
  /** 导入前页面自己的条件是否满足（如导入弹窗 import-options 插槽里的必填项）；缺省即满足 */
  importReady?: () => boolean
  /** 数据资源 */
  resource: SchemaResource<TRow>
  /** 字段单一事实源 */
  fields: ListFieldSchema<TRow>[]
  /** 操作集合（页面级/行级/批量级） */
  actions?: ActionSchema<TRow>[]
  /** 行主键字段，默认 'basicId' */
  rowKey?: string
  /** 启用内置批量删除（依赖 resource.remove；选中后批量浮条出现「批量删除」，框架统一确认/并发删除/刷新） */
  batchRemovable?: boolean
  /** 批量删除所需权限码（声明后多选批量删除仅在用户拥有该权限时可用；缺省则不限制） */
  removePermission?: string
  /** 批量启停所需权限码（声明后多选「批量启用/停用」仅在用户拥有该权限时可用；依赖 resource.updateStatus） */
  statusPermission?: string
  /** 默认每页数量 */
  pageSize?: number
  /**
   * 树形模式配置（存在即启用树形）
   * 启用后：走 resource.tree 取数（嵌套数组、不分页）、隐藏分页器、子行按 childrenKey 展开；
   * 需在 fields 里用 treeColumn:true 标记承载展开箭头的列
   */
  tree?: {
    /** 子节点字段名（默认 children） */
    childrenKey?: string
    /** 默认展开全部（默认 true） */
    defaultExpandAll?: boolean
  }
  /**
   * 本页的业务引导：排在列表页通用的一章之后，介绍本页自己的列与操作
   * 目标用 schemaGuideTarget 取列头、首行单元格、页面操作与行操作；不给即本页只有通用的一章
   */
  guide?: SchemaGuide
}

/**
 * 表格列 —— 由 toColumns 从字段 Schema 派生，SchemaTablePanel 据此铺开表头与单元格
 *
 * 只描述「这一列长什么样」：列号、列宽与排序链归组件库的 columns 契约，
 * 多选列/序号列/展开列由表格面板按开关自行插入，不出现在这里
 */
export interface SchemaColumn<TRow = Record<string, unknown>> {
  /** 列键（同时是字段键与列身份） */
  key: string
  /** 列标题（已是可显示文案，非 i18n key） */
  title: string
  /** 列宽（px） */
  width?: number
  /** 最小列宽（px），拖拽调宽的下限 */
  minWidth?: number
  /** 这一列能不能拖着改宽，默认能。写 false 关掉（如操作列） */
  resizable?: boolean
  /** 横向吸附方向 */
  fixed?: 'left' | 'right'
  /** 可排序（服务端排序，点击列头累加进排序链） */
  sortable?: boolean
  /** 承载树形展开箭头与层级缩进的列（树形模式下应有且仅有一列标记） */
  tree?: boolean
  /** 单元格超宽时省略号截断（内容包进一层行内块，并挂上全文的原生提示） */
  ellipsis?: boolean
  /** 合计里也显示这一列 */
  inTotals?: boolean
  /** 单元格渲染 */
  render: (row: TRow, rowIndex: number) => VNodeChild
}
