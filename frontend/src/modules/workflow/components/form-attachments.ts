/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { components } from '~/contracts'
import type { UploadRequest, XhFormRenderer } from '~/designers/form'
import { approvals } from '~/contracts'
import { assertUploadAllowed } from '~/files'
import { endpointUrl, uploadForm } from '~/request'

/**
 * 流程表单的附件：选了文件就先上传，随单据提交后留下；打开时现取限时地址
 *
 * 谁能传、谁能看由后端按节点的字段权限判断，不要通用的文件权限
 */

type WorkflowFormAttachment = components['schemas']['WorkflowFormAttachmentResponse']

/** 正在填或看的是哪张表单：要发起的流程，或一条审批（没有待办时只能看） */
export type FormAttachmentScope
  = | { kind: 'launch', name: string, version: number }
    | { kind: 'approval', instanceId: string, taskId: string | null }

/** 上传端点（multipart 字段 file，不在操作路由表里） */
export const FORM_ATTACHMENT_UPLOAD_PATH = '/api/workflow-forms/attachments'

/** 流程表单的附件在文件包里的来源，上传按它的白名单核对（没另设的同通用） */
const FORM_ATTACHMENT_SOURCE = 'workflow-form'

/** 附件链接的占位地址：真正的地址有时限，点开时才取 */
const PLACEHOLDER = '#attachment-'

/** 附件链接的占位地址 */
export function attachmentHref(fileId: string): string {
  return `${PLACEHOLDER}${fileId}`
}

/** 点的是不是附件链接；是就返回文件 ID */
export function attachmentIdOf(event: MouseEvent): string | null {
  const target = event.target instanceof Element
    ? event.target
    : null
  const href = target?.closest('a[href]')?.getAttribute('href')
  return href?.startsWith(PLACEHOLDER)
    ? href.slice(PLACEHOLDER.length)
    : null
}

/**
 * 上传一个附件
 * @param scope 正在填的表单
 * @param request 渲染器给的上传请求，带文件与所在的字段
 * @returns 文件 ID；渲染器据此把文件记进字段的值
 */
export async function uploadFormAttachment(scope: FormAttachmentScope, request: Pick<UploadRequest, 'file' | 'onProgress' | 'path' | 'signal'>): Promise<{ id: string }> {
  // 类型与大小先在浏览器里核对，不合的直接给出原因；后端照样核对
  await assertUploadAllowed(request.file, { attachment: FORM_ATTACHMENT_SOURCE })
  // 子表里的字段带着行号，后端只按数据键认字段
  const query = new URLSearchParams({
    field: request.path.filter(key => typeof key === 'string').join('.'),
  })
  if (scope.kind === 'launch') {
    query.set('name', scope.name)
    query.set('version', String(scope.version))
  }
  else if (scope.taskId) {
    query.set('taskId', scope.taskId)
  }
  const form = new FormData()
  form.append('file', request.file, request.file.name)
  const uploaded = await uploadForm<WorkflowFormAttachment>(`${FORM_ATTACHMENT_UPLOAD_PATH}?${query}`, form, {
    onProgress: request.onProgress,
    signal: request.signal,
  })
  return { id: uploaded.fileId }
}

/** 在新标签页打开单据里的一个附件，地址每次现取 */
export async function openFormAttachment(scope: FormAttachmentScope, fileId: string): Promise<void> {
  // 发起时单据还没有，表单里也不会有带链接的附件
  if (scope.kind !== 'approval')
    return
  const signed = await approvals.presignAttachment({ id: scope.instanceId, fileId, taskId: scope.taskId })
  if (signed.url)
    window.open(endpointUrl(signed.url), '_blank', 'noopener')
}

/** 表单里还有没有没传完或没传上的文件；隐藏的字段不提交，不算 */
export function hasPendingAttachments(renderer: Pick<XhFormRenderer, 'querySelectorAll'>): boolean {
  return Array.from(renderer.querySelectorAll<HTMLElement & { files?: readonly File[] }>('xh-file-upload'))
    .some(field => (field.files?.length ?? 0) > 0 && !field.closest('[hidden]'))
}
