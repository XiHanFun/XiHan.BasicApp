/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 流程定义的表单设置：绑定的表单模板、可发起范围与各节点的字段权限，读写的都是后端定义文档（WorkflowJson）
 *
 * 文档里的写法与后端一致：properties.form = { template, version }，properties.starters = { roles, departments, users }（都空即所有人），
 * 节点 properties.FormFields = { 字段键: Write | Read | Hidden }。开始节点缺省可写、人工任务缺省只读，与缺省相同的不写进文档；
 * 不绑定表单时节点上不留字段权限，换模板时去掉新模板里没有的字段
 */
import type { FormFieldAccess } from '~/contracts'
import type { WorkflowJsonDefinition, WorkflowJsonNode } from '~/designers/flow'

export type { FormFieldAccess } from '~/contracts'

/** 文档里的键：与后端 WorkflowFormDocument 同名 */
export const FORM_PROPERTY = 'form'
export const STARTERS_PROPERTY = 'starters'
export const FORM_FIELDS_PROPERTY = 'FormFields'

/** 有字段权限的节点：开始节点决定发起时的表单，人工任务决定办理时的表单 */
const FORM_NODE_TYPES = new Set(['Start', 'UserTask'])

const ACCESS_VALUES: readonly FormFieldAccess[] = ['Write', 'Read', 'Hidden']

/** 绑定的表单模板：编码与版本 */
export interface FormBinding {
  template: string
  version: number
}

/** 可发起范围：都空即所有人 */
export interface FormStarters {
  roles: string[]
  departments: string[]
  users: string[]
}

/** 一个节点的字段权限：只记与缺省不同的字段 */
export interface FormNodeAccess {
  id: string
  name: string
  activityType: string
  fields: Record<string, FormFieldAccess>
}

/** 弹窗编辑的整份表单设置 */
export interface FormSettings {
  binding: FormBinding | null
  starters: FormStarters
  nodes: FormNodeAccess[]
}

type JsonRecord = Record<string, unknown>

/** 是不是 JSON 对象（数组与 null 不算） */
function isRecord(value: unknown): value is JsonRecord {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

/** 取文字数组，空的与不是文字的项去掉 */
function texts(value: unknown): string[] {
  return Array.isArray(value)
    ? value.filter((item): item is string => typeof item === 'string' && item.trim() !== '')
    : []
}

/** 节点缺省的字段权限：开始节点可写，其余只读 */
export function defaultAccess(activityType: string): FormFieldAccess {
  return activityType === 'Start'
    ? 'Write'
    : 'Read'
}

/** 节点上一个字段生效的权限 */
export function accessOf(node: FormNodeAccess, key: string): FormFieldAccess {
  return node.fields[key] ?? defaultAccess(node.activityType)
}

/**
 * 改一个字段的权限：与缺省相同时去掉，文档里只留不同的
 * @returns 新的节点，原节点不变
 */
export function withAccess(node: FormNodeAccess, key: string, access: FormFieldAccess): FormNodeAccess {
  const fields = { ...node.fields }
  if (access === defaultAccess(node.activityType))
    delete fields[key]
  else
    fields[key] = access
  return { ...node, fields }
}

/** 只留模板里有的字段：换模板或模板删了字段时用 */
export function keepFields(nodes: readonly FormNodeAccess[], keys: ReadonlySet<string>): FormNodeAccess[] {
  return nodes.map(node => ({
    ...node,
    fields: Object.fromEntries(Object.entries(node.fields).filter(([key]) => keys.has(key))),
  }))
}

/** 读出绑定的表单模板，没写模板编码即没绑 */
function bindingOf(properties: JsonRecord): FormBinding | null {
  const form = properties[FORM_PROPERTY]
  if (!isRecord(form) || typeof form.template !== 'string' || form.template.trim() === '')
    return null
  // 版本写得不对按 0 算，不猜是哪一版
  return {
    template: form.template,
    version: typeof form.version === 'number' && Number.isInteger(form.version) && form.version > 0
      ? form.version
      : 0,
  }
}

/** 读出可发起范围，没写即三项都空（所有人） */
function startersOf(properties: JsonRecord): FormStarters {
  const starters = properties[STARTERS_PROPERTY]
  return isRecord(starters)
    ? {
        roles: texts(starters.roles),
        departments: texts(starters.departments),
        users: texts(starters.users),
      }
    : { roles: [], departments: [], users: [] }
}

/** 读出一个节点的字段权限；只有开始与人工任务有，别的节点为 null */
function nodeAccessOf(node: WorkflowJsonNode): FormNodeAccess | null {
  if (typeof node.id !== 'string' || typeof node.activityType !== 'string' || !FORM_NODE_TYPES.has(node.activityType))
    return null
  const raw = node.properties?.[FORM_FIELDS_PROPERTY]
  const fields: Record<string, FormFieldAccess> = {}
  if (isRecord(raw)) {
    for (const [key, value] of Object.entries(raw)) {
      // 不认识的权限值按没写处理
      if (ACCESS_VALUES.includes(value as FormFieldAccess))
        fields[key] = value as FormFieldAccess
    }
  }
  return {
    id: node.id,
    name: node.displayName || node.id,
    activityType: node.activityType,
    fields,
  }
}

/** 从定义文档读出表单设置；写法不对的条目按没写处理，保存时由后端报出 */
export function readFormSettings(definition: WorkflowJsonDefinition): FormSettings {
  const properties = isRecord(definition.properties)
    ? definition.properties
    : {}
  return {
    binding: bindingOf(properties),
    starters: startersOf(properties),
    nodes: (definition.nodes ?? []).map(nodeAccessOf).filter((node): node is FormNodeAccess => node !== null),
  }
}

/** 写进文档的可发起范围：去空去重，空的项不写，三项都空为 null */
function startersValue(starters: FormStarters): JsonRecord | null {
  const value: JsonRecord = {}
  for (const key of ['roles', 'departments', 'users'] as const) {
    const items = [
      ...new Set(starters[key].map(item => item.trim()).filter(Boolean)),
    ]
    if (items.length > 0)
      value[key] = items
  }
  return Object.keys(value).length > 0
    ? value
    : null
}

/**
 * 把表单设置写回定义文档
 * @returns 新的文档，原文档不变；文档里别的内容原样保留
 */
export function writeFormSettings(definition: WorkflowJsonDefinition, settings: FormSettings): WorkflowJsonDefinition {
  const properties: JsonRecord = isRecord(definition.properties)
    ? { ...definition.properties }
    : {}
  // 先去掉原来的绑定与可发起范围，再按设置写入，清空的就不会留下
  delete properties[FORM_PROPERTY]
  delete properties[STARTERS_PROPERTY]
  if (settings.binding)
    properties[FORM_PROPERTY] = { template: settings.binding.template, version: settings.binding.version }
  const starters = startersValue(settings.starters)
  if (starters)
    properties[STARTERS_PROPERTY] = starters

  // 再逐个节点写字段权限；没绑表单时都去掉
  const accessById = new Map(settings.nodes.map(node => [node.id, node]))
  const nodes = (definition.nodes ?? []).map((node) => {
    const access = typeof node.id === 'string'
      ? accessById.get(node.id)
      : undefined
    const hasFields = isRecord(node.properties) && FORM_FIELDS_PROPERTY in node.properties
    const fields = settings.binding && access && Object.keys(access.fields).length > 0
      ? access.fields
      : null
    // 原来没有、现在也不用写的节点原样留着
    if (!fields && !hasFields)
      return node
    const nodeProperties: JsonRecord = { ...node.properties }
    if (fields)
      nodeProperties[FORM_FIELDS_PROPERTY] = { ...fields }
    else
      delete nodeProperties[FORM_FIELDS_PROPERTY]
    return { ...node, properties: nodeProperties }
  })

  const next: JsonRecord = { ...definition, nodes, properties }
  // 不留空的 properties
  if (Object.keys(properties).length === 0)
    delete next.properties
  return next as WorkflowJsonDefinition
}
