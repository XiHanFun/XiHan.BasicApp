<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { FormAttachmentScope } from './form-attachments'
import type { FileUploader, FormAccess, FormDocument, FormRendererEventMap, XhFormRenderer } from '~/designers/form'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { toast } from '~/composables'
import { applyFormAccess, ensureFormRenderer, linkAttachments, parseFormDocument, pickWritable } from '~/designers/form'
import { createFormOptionLoader, loadRowOptions } from '~/designers/form-options'
import { attachmentHref, attachmentIdOf, hasPendingAttachments, openFormAttachment, uploadFormAttachment } from './form-attachments'

/**
 * 流程表单视图：按字段权限渲染流程绑定的表单，发起中心填表与办理时看表、改可写字段共用
 *
 * 渲染器（<xh-form-renderer>）按模板排布、校验与联动；字段权限经控制器强制只读与隐藏，后端按同一份权限复核
 * 文件字段选了文件就上传，已有的附件点文件名打开；写了选项来源的字段从后端取选项
 * 宿主提交前调 collect()，附件都传完、整表校验通过才交出可写字段的值
 */
defineOptions({ name: 'WorkflowFormView' })

const props = defineProps<{
  /** 模板文档 JSON */
  schema: string
  access: FormAccess
  /** 已有的数据；不给即取模板的初始值 */
  values?: Record<string, unknown> | null
  /** 整表只读：没有待办时只看不改 */
  readonly?: boolean
  /** 正在填或看的是哪张表单，附件的上传与打开凭它 */
  scope: FormAttachmentScope
}>()

const { t } = useI18n()

ensureFormRenderer()

const rendererRef = ref<XhFormRenderer | null>(null)
/** 渲染器认不出这份模板 */
const failed = ref(false)

/** 解析后的模板；JSON 坏了为 null，只显示提示 */
const document = computed<FormDocument | null>(() => {
  try {
    return parseFormDocument(props.schema)
  }
  catch {
    return null
  }
})

/** 写了选项来源的字段从这里取选项 */
const loadOptions = createFormOptionLoader(
  () => document.value,
  error => toast.danger((error as Error).message || t('workflow.form_view.options_failed')),
)

// 渲染器挂上、换了模板或换了数据：先给值再给模板，表单建出来就带着数据
watch([
  rendererRef,
  document,
  () => props.values,
], ([renderer, value, values]) => {
  if (!renderer || !value)
    return
  renderer.uploadFile = upload
  renderer.loadOptions = loadOptions
  renderer.values = linkAttachments(values ?? {}, value, attachmentHref) as Record<string, never>
  renderer.schema = value
}, { flush: 'post' })

/** 上传一个附件；没传上的提示原因，文件留在字段里可以重试或去掉 */
async function upload(request: Parameters<FileUploader>[0]): Promise<{ id: string }> {
  try {
    return await uploadFormAttachment(props.scope, request)
  }
  catch (error) {
    // 传到一半去掉文件或关掉表单，是用户自己取消的，不提示
    if (!request.signal.aborted)
      toast.danger((error as Error).message || t('workflow.form_view.upload_failed'))
    throw error
  }
}

/** 点了附件的文件名：取限时地址打开。中键与左键一样，都开新标签页 */
async function onAttachmentClick(event: MouseEvent): Promise<void> {
  const fileId = attachmentIdOf(event)
  // 不是附件链接、按的是右键，或字段禁用时组件库已拦下
  if (!fileId || event.button > 1 || event.defaultPrevented)
    return
  // 链接上只是占位地址，不能真的跳过去
  event.preventDefault()
  try {
    await openFormAttachment(props.scope, fileId)
  }
  catch (error) {
    toast.danger((error as Error).message || t('workflow.form_view.open_failed'))
  }
}

/** 字段没收下的文件逐个说明原因：拖进来的不经过选择框，类型不对或放满了时控件自己不出声 */
function onFileReject(event: Event): void {
  const { files } = (event as CustomEvent<{ files: { file: File, reasons: string[] }[] }>).detail
  for (const { file, reasons } of files) {
    toast.warning(reasons.includes('too-many-files')
      ? t('workflow.form_view.files_full', { name: file.name })
      : t('workflow.form_view.file_rejected', { name: file.name }))
  }
}

/** 每次建好表单（换了模板也会重建）都重新强制一遍字段权限 */
function onReady(event: Event): void {
  // 能建出来就说明模板认得
  failed.value = false
  if (document.value)
    applyFormAccess((event as FormRendererEventMap['ready']).detail.controller, document.value, props.access)
}

// 表单已建好时权限又变了，直接在现有表单上改，不重建
watch(() => props.access, (access) => {
  const controller = rendererRef.value?.controller
  if (controller && document.value)
    applyFormAccess(controller, document.value, access)
})

/**
 * 整表校验，通过时交出可写的字段
 * @returns 可写字段的值；没通过校验时为 null，焦点停在第一个出问题的字段
 */
function collect(): Record<string, unknown> | null {
  const renderer = rendererRef.value
  // 没传完的文件还不在字段的值里，这时提交会悄悄丢掉它
  if (renderer && hasPendingAttachments(renderer)) {
    toast.warning(t('workflow.form_view.uploads_pending'))
    return null
  }
  // 模板读不出来也当作没通过，拦住提交
  if (!renderer || !document.value || !renderer.validate().valid)
    return null
  // 只读与隐藏的字段不交，后端也不收
  return pickWritable(renderer.getFormData(), document.value, props.access)
}

defineExpose({ collect })
</script>

<template>
  <div @click="onAttachmentClick" @auxclick="onAttachmentClick" @file-reject="onFileReject">
    <p v-if="!document || failed" class="m-0 py-6 text-center text-sm text-muted-foreground">
      {{ t('workflow.form_view.invalid') }}
    </p>
    <xh-form-renderer
      v-if="document"
      v-show="!failed"
      ref="rendererRef"
      :readonly="readonly"
      @ready="onReady"
      @schema-error="failed = true"
      @value-change="loadRowOptions"
    />
  </div>
</template>
