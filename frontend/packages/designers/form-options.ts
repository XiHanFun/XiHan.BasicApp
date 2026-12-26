/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { FormDocument } from '@xihan-form/core'
import type { OptionItem, OptionLoader, XhFormRenderer } from '@xihan-form/runtime'
import type { ResponseOf } from '~/contracts'
import { findNode, listBindings } from '@xihan-form/core'
import { formOptions } from '~/contracts'

/**
 * 表单字段从来源取选项：填表、看单据与设计器的预览共用
 *
 * 模板里字段写了「选项来源」，渲染器就按来源名向这里要选项，这里转给后端的 form-options.list
 * 每次都带上字段现有的值：来源里停用了的、被关键字挡住的也带回名称，界面才不会显示成一串编码
 */

type FormOption = ResponseOf<'form-options.list'>['items'][number]

/** 一次最多回显的值，与后端的上限一致，更多的分几次取 */
const MAX_VALUES = 50
/** 关键字的长度上限，与后端一致 */
const MAX_KEYWORD = 64
/** 打字停多久才去查，毫秒 */
const SEARCH_DELAY = 250
/** 同样的请求多久之内不再发，毫秒：子表每行都要一遍同样的选项 */
const REUSE_TIME = 10_000

/** 字段在数据里的路径，子表里的带行号 */
type DataPath = readonly (string | number)[]

/** 选项成树的字段种类，其余的都平铺 */
const TREE_KINDS: ReadonlySet<string> = new Set(['tree-select', 'cascader'])

/** 沿路径取字段现在的值，路径走不通时为 undefined */
function valueAt(values: unknown, path: DataPath): unknown {
  return path.reduce<unknown>((current, key) => typeof current === 'object' && current !== null
    ? (current as Record<string | number, unknown>)[key]
    : undefined, values)
}

/** 值里选了哪些：单选是字符串，多选是列表，级联选择的一个值又是一条路径 */
function pickedValues(value: unknown): string[] {
  if (Array.isArray(value)) {
    return [
      ...new Set(value.flatMap(pickedValues)),
    ]
  }
  return typeof value === 'string' && value !== ''
    ? [value]
    : []
}

/** 平铺的选项：有上级的写完整名称，同名的才分得清 */
function flatName(option: FormOption): string {
  return option.path ?? option.label
}

/** 渲染器要的一个选项，children 只给成树的字段 */
function itemOf(option: FormOption, label: string, children: readonly OptionItem[] = []): OptionItem {
  return {
    value: option.value,
    label,
    ...(option.disabled
      ? { disabled: true }
      : {}),
    ...(children.length > 0
      ? { children }
      : {}),
  }
}

/** 按上级排成树，上级不在结果里的（停用了）当作顶层 */
function treeOf(options: readonly FormOption[]): OptionItem[] {
  const present = new Set(options.map(option => option.value))
  const groups = new Map<string | null, FormOption[]>()
  for (const option of options) {
    const parent = option.parent && present.has(option.parent)
      ? option.parent
      : null
    groups.set(parent, [
      ...(groups.get(parent) ?? []),
      option,
    ])
  }
  /** 一级级往下建 */
  const build = (parent: string | null): OptionItem[] => (groups.get(parent) ?? []).map(option => itemOf(option, option.label, build(option.value)))
  return build(null)
}

/** 向后端取一个来源的选项，现有的值太多时分几次带，结果按值去重 */
async function fetchOptions(source: string, keyword: string, values: readonly string[]): Promise<readonly FormOption[]> {
  const chunks = [
    values.slice(0, MAX_VALUES),
  ]
  for (let start = MAX_VALUES; start < values.length; start += MAX_VALUES)
    chunks.push(values.slice(start, start + MAX_VALUES))
  const pages = await Promise.all(chunks.map(chunk => formOptions.list({
    source,
    keyword: keyword || undefined,
    values: chunk,
  })))
  return [
    ...new Map(pages.flatMap(page => page.items).map(option => [option.value, option])).values(),
  ]
}

/**
 * 造出一张表单的选项加载函数，交给渲染器或设计器的 loadOptions；一张表单用同一个，不要每次新建
 * @param documentOf 现在的模板，按它分清字段的选项要平铺还是成树
 * @param onError 取不到时调用，同一个请求只报一次；字段自己显示失败，可以重试
 */
export function createFormOptionLoader(documentOf: () => FormDocument | null | undefined, onError: (error: unknown) => void): OptionLoader {
  /** 刚发过的请求，还在途或刚回来的直接用 */
  const recent = new Map<string, { at: number, options: Promise<readonly FormOption[]> }>()
  /** 见过的选项名称，键是来源加值 */
  const names = new Map<string, string>()
  /** 每个字段正等着打字停下来的那次查询，调用即作废 */
  const waiting = new Map<string, () => void>()

  /** 名称表的键 */
  const nameKey = (source: string, value: string) => `${source}\n${value}`

  /** 等打字停下来；没有关键字的不用等 */
  function settle(field: string, keyword: string): Promise<boolean> {
    // 又打了字或换成了空的关键字，前一次查询就不用发了
    waiting.get(field)?.()
    waiting.delete(field)
    if (keyword === '')
      return Promise.resolve(true)
    return new Promise((resolve) => {
      const timer = setTimeout(() => {
        waiting.delete(field)
        resolve(true)
      }, SEARCH_DELAY)
      waiting.set(field, () => {
        clearTimeout(timer)
        resolve(false)
      })
    })
  }

  /** 取选项，短时间内同样的请求只发一次 */
  function load(source: string, keyword: string, values: readonly string[]): Promise<readonly FormOption[]> {
    const now = Date.now()
    for (const [key, entry] of recent) {
      if (now - entry.at >= REUSE_TIME)
        recent.delete(key)
    }
    const key = JSON.stringify([source, keyword, values])
    const hit = recent.get(key)
    if (hit)
      return hit.options
    const options = fetchOptions(source, keyword, values)
    recent.set(key, { at: now, options })
    options.then(
      items => items.forEach(option => names.set(nameKey(source, option.value), flatName(option))),
      (error) => {
        // 失败的不留着，重试时重新发
        recent.delete(key)
        onError(error)
      },
    )
    return options
  }

  return async ({ source, nodeId, path, values, query }) => {
    const document = documentOf()
    const kind = document
      ? findNode(document, nodeId)?.node.kind
      : undefined
    // 可提及文本存的是整段正文，没有要回显的值
    const picked = kind === 'mention'
      ? []
      : pickedValues(valueAt(values, path))
    const typed = (query ?? '').trim()
    // 选中后输入框里是选中项的名称，不是在搜它
    const keyword = picked.some(value => names.get(nameKey(source, value)) === typed)
      ? ''
      : typed.slice(0, MAX_KEYWORD)
    // 作废的查询给空的，渲染器只认最后一次的结果
    if (!await settle(path.join('.'), keyword))
      return []
    const options = await load(source, keyword, picked)
    return kind !== undefined && TREE_KINDS.has(kind)
      ? treeOf(options)
      : options.map(option => itemOf(option, flatName(option)))
  }
}

/** 列表容器里的字段在各行的数据路径：沿键链往下，每进一层列表就按现有的行展开 */
function rowPaths(values: unknown, keys: readonly string[], parent: DataPath = []): DataPath[] {
  const [key, ...rest] = keys
  if (key === undefined)
    return []
  const path = [...parent, key]
  // 键走完了，这就是字段自己
  if (rest.length === 0)
    return [path]
  const rows = (values as Record<string, unknown> | undefined)?.[key]
  return Array.isArray(rows)
    ? rows.flatMap((row, index) => rowPaths(row, rest, [...path, index]))
    : []
}

/**
 * 给新加的行取选项，挂在渲染器或带预览的设计器的 value-change 上
 * 渲染器只在表单建好时把选项取一遍，之后加进来的行由宿主补上
 */
export function loadRowOptions(event: Event): void {
  // 设计器里别的控件也派发同名的事件，只认渲染器自己的
  const renderer = event.composedPath()[0] as XhFormRenderer
  if (renderer.localName !== 'xh-form-renderer' || !renderer.controller || !renderer.schema)
    return
  const { controller, schema } = renderer
  const values = controller.getFormData()
  for (const { node, path } of listBindings(schema)) {
    // 顶层的字段在表单建好时取过了
    if (path.length < 2 || node.type !== 'field' || !node.data.optionSource)
      continue
    for (const target of rowPaths(values, path)) {
      // 还没取过的才取，已有的行不重复
      if (controller.getOptions(target).status === 'idle')
        void controller.reloadOptions(target)
    }
  }
}
