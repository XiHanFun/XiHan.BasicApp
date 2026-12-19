/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { FileUploadPurpose, ResponseOf } from '~/contracts'
import { files as filesOps } from '~/contracts'
import { $t } from '~/locales'
import { formatFileSize } from '~/utils'

export type UploadPolicy = ResponseOf<'files.upload-policy'>

/**
 * 按哪套白名单核对
 * 用途（文件库与表单的文件引用、插件包）、导入的源文件，或某个来源的业务附件（没另设的同通用）
 */
export type UploadScope = FileUploadPurpose | 'Import' | { attachment: string }

/**
 * 上传前在浏览器里先拦下的文件，`message` 已本地化
 * 只看扩展名与大小，后端上传时照样核对扩展名并按文件头核对内容
 */
export class UploadRejectedError extends Error {
  constructor(message: string) {
    super(message)
    this.name = 'UploadRejectedError'
  }
}

/** 本页取过的那份规则；存的是 Promise，同时要用的几处共用一次请求 */
let policy: Promise<UploadPolicy> | null = null

/**
 * 当前一侧上传的类型规则，整页只取一次
 * 取失败的不留，下次再取；换租户、换账号会整页重建，随之重取
 */
export function loadUploadPolicy(): Promise<UploadPolicy> {
  policy ??= filesOps.uploadPolicy({}).catch((error: unknown) => {
    policy = null
    throw error
  })
  return policy
}

/** 某套白名单允许的扩展名（小写含点） */
export function extensionsOf(rules: UploadPolicy, scope: UploadScope): readonly string[] {
  // 业务附件：按来源找它自己的白名单，没另设的用通用那份
  if (typeof scope === 'object')
    return rules.attachments.find(item => item.source === scope.attachment)?.extensions ?? rules.general
  if (scope === 'Plugin')
    return rules.plugin
  return scope === 'Import'
    ? rules.import
    : rules.general
}

/** 文件选择框的 `accept`：允许的扩展名以逗号相连 */
export async function uploadAccept(scope: UploadScope): Promise<string> {
  return extensionsOf(await loadUploadPolicy(), scope).join(',')
}

/**
 * 文件名的扩展名（小写含点），取法同后端：最后一个点起，只认 1–19 个字母与数字
 * 认不出的为空串
 */
export function extensionOf(name: string): string {
  const dot = name.lastIndexOf('.')
  const extension = dot < 0
    ? ''
    : name.slice(dot).toLowerCase()
  // 太长、带别的字符或根本没有点的都当作没有扩展名
  return /^\.[a-z0-9]{1,19}$/.test(extension)
    ? extension
    : ''
}

/** 类型不在白名单时给用户看的原因（文件选择框按 `accept` 拒收时也用它） */
export function typeRejectionOf(name: string): string {
  const extension = extensionOf(name)
  return extension
    ? $t('file_upload.type_not_allowed', { extension })
    : $t('file_upload.extension_missing', { name })
}

/**
 * 上传前先核对扩展名与大小，不合的抛 {@link UploadRejectedError}
 * 规则取不到时照常抛出（上传本身也走不通）
 */
export async function assertUploadAllowed(file: File, scope: UploadScope): Promise<void> {
  const rules = await loadUploadPolicy()
  // 没有扩展名的也不收，再看大小有没有超限
  const extension = extensionOf(file.name)
  if (!extension || !extensionsOf(rules, scope).includes(extension))
    throw new UploadRejectedError(typeRejectionOf(file.name))
  if (file.size > rules.maxBytes) {
    throw new UploadRejectedError($t('file_upload.too_large', {
      max: formatFileSize(rules.maxBytes),
    }))
  }
}
