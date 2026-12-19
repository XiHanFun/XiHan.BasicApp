/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { FormDocument } from '@xihan-form/core'
import type { FormController } from '@xihan-form/runtime'
import type { XhConfig } from '@xihan-ui/web-components'
import { FORM_SCHEMA_VERSION, scopeKeys } from '@xihan-form/core'
import { defineFormRenderer } from '@xihan-form/runtime'
import { formDeDE, formEnUS, formEsES, formFrFR, formJaJP, formKoKR, formPtBR, formRuRU, formZhCN, formZhTW } from '@xihan-form/runtime/locale'
import { registerXhElementsLocale } from './elements-config'
import '@xihan-form/runtime/style.css'

/**
 * 表单渲染器（@xihan-form/runtime）的注册、文案与应用要用的接口
 *
 * 应用层经本模块取 @xihan-form 的接口，不直接依赖它。设计器另在 ./form-designer：
 * 只填表单的页面不带上设计器的代码与样式
 */

export type { FormDocument, FormNode } from '@xihan-form/core'
export type { FormController, FormRendererEventMap, XhFormRenderer } from '@xihan-form/runtime'

/** 一个字段对当前办理人的权限：可写、只读或隐藏，与后端的 FormFieldAccess 同名 */
export type FormFieldAccess = 'Write' | 'Read' | 'Hidden'

/** 一张表单对当前办理人的字段权限：没列出的顶层字段取 default */
export interface FormAccess {
  readonly default: FormFieldAccess
  readonly fields: Readonly<Record<string, FormFieldAccess>>
}

/** 语言标签 → 表单的语言包（渲染器、设计器与设计器零件） */
const FORM_LOCALES: Readonly<Record<string, XhConfig>> = {
  'de-DE': formDeDE,
  'en-US': formEnUS,
  'es-ES': formEsES,
  'fr-FR': formFrFR,
  'ja-JP': formJaJP,
  'ko-KR': formKoKR,
  'pt-BR': formPtBR,
  'ru-RU': formRuRU,
  'zh-CN': formZhCN,
  'zh-TW': formZhTW,
}

/** 表单的语言包；没有这种语言时为 undefined（元素缺省英文） */
export function formLocale(locale: string): XhConfig | undefined {
  return FORM_LOCALES[locale]
}

/** 注册 <xh-form-renderer> 并跟随应用语言；可重复调用 */
export function ensureFormRenderer(): void {
  defineFormRenderer()
  registerXhElementsLocale(formLocale)
}

/**
 * 解析后端存的模板文档
 * @param json 模板 JSON
 * @returns 模板文档；不是对象、格式版本不对或没有节点数组时抛错，由调用方提示
 */
export function parseFormDocument(json: string): FormDocument {
  const raw: unknown = JSON.parse(json)
  // 先看是不是对象，再看格式版本与节点数组，免得坏文档进了设计器才出错
  if (typeof raw !== 'object' || raw === null || Array.isArray(raw))
    throw new TypeError('form template must be a JSON object')
  const document = raw as Partial<FormDocument>
  if (document.schemaVersion !== FORM_SCHEMA_VERSION || !Array.isArray(document.children))
    throw new TypeError(`form template must be schemaVersion ${FORM_SCHEMA_VERSION} with a children array`)
  return document as FormDocument
}

/** 顶层字段的权限 */
export function fieldAccess(access: FormAccess, key: string): FormFieldAccess {
  return access.fields[key] ?? access.default
}

/**
 * 按字段权限强制渲染器里各顶层字段只读或隐藏，盖过模板与联动；可写的撤销强制
 * 只在前端生效，后端按同一份权限复核提交的数据
 */
export function applyFormAccess(controller: Pick<FormController, 'setHidden' | 'setReadOnly'>, document: FormDocument, access: FormAccess): void {
  for (const key of scopeKeys(document, null)) {
    // true 为强制，null 为撤销强制、交还给模板与联动决定
    const value = fieldAccess(access, key)
    controller.setHidden([key], value === 'Hidden'
      ? true
      : null)
    controller.setReadOnly([key], value === 'Read'
      ? true
      : null)
  }
}

/** 只留可写的顶层字段：提交时只交这些，后端也只收这些 */
export function pickWritable<T>(values: Readonly<Record<string, T>>, document: FormDocument, access: FormAccess): Record<string, T> {
  const writable = new Set(scopeKeys(document, null).filter(key => fieldAccess(access, key) === 'Write'))
  return Object.fromEntries(Object.entries(values).filter(([key]) => writable.has(key)))
}
