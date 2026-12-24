<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { FileUploadFileRejectDetails } from '@xihan-ui/headless'
import type { FileUploadRequest } from '@xihan-ui/vue'
import type { AttachmentUpload } from './attachment-upload'
import { useFieldControl, XhButton, XhButtonIndicator, XhButtonLabel, XhButtonPrefix, XhFileUploadHiddenInput, XhFileUploadRoot, XhFileUploadTrigger } from '@xihan-ui/vue'
import { computed, onMounted, ref, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { toast } from '~/composables'
import { uploadAccept } from '~/files'
import { Icon } from '~/iconify'
import { formatFileSize } from '~/utils'
import XIconButton from './XIconButton.vue'

/** 多个附件的上传与已传清单：传完只记在这次提交里，提交之后才归业务对象 */
defineOptions({ name: 'XAttachmentUpload' })

const props = defineProps<{
  uploads: AttachmentUpload
  disabled?: boolean
}>()

const { t } = useI18n()
/** 字段接线落在上传钮上，标签的 for 才指得到 */
const fieldControl = useFieldControl()
/** 取不到时不限制，上传前的核对照样拦下并给出原因 */
const accept = ref<string>()
/** 选好还在传的；传完或失败都从这里拿掉，已传的看 uploads */
const pending = shallowRef<File[]>([])
const remaining = computed(() => Math.max(1, props.uploads.max.value - props.uploads.items.value.length))

onMounted(() => {
  uploadAccept({ attachment: props.uploads.source }).then((value) => {
    accept.value = value
  }, () => undefined)
})

/** 上传组件拦下的原因 */
function rejection(file: File, reasons: readonly string[]): string {
  if (reasons.includes('type'))
    return t('component.file_ref_upload.type_rejected', { name: file.name })
  if (reasons.includes('size-too-large') && props.uploads.maxBytes)
    return t('component.file_ref_upload.too_large', { size: props.uploads.maxBytes / 1024 / 1024 })
  return reasons.includes('too-many-files')
    ? t('component.attachment_upload.too_many', { max: props.uploads.max.value })
    : t('component.file_ref_upload.failed')
}

/** 类型、大小与个数由上传组件先拦，同样的提示只报一次 */
function onReject(details: FileUploadFileRejectDetails) {
  const messages = new Set(details.files.map(({ file, reasons }) => rejection(file, reasons)))
  for (const message of messages)
    toast.danger(message)
}

/** 传一个：失败当场提示（自己取消的不提示），再抛回上传组件；传完或失败都从待传里拿掉 */
async function onUpload(request: FileUploadRequest): Promise<void> {
  try {
    await props.uploads.add(request.file, request.onProgress, request.signal)
  }
  catch (error) {
    if (!(error instanceof DOMException && error.name === 'AbortError'))
      toast.danger((error as Error).message || t('common.messages.operation_failed'))
    throw error
  }
  finally {
    pending.value = pending.value.filter(file => file !== request.file)
  }
}
</script>

<template>
  <div class="flex flex-col gap-2 items-start min-w-0">
    <XhFileUploadRoot
      v-model:files="pending"
      :accept="accept"
      :max-files="remaining"
      :max-file-size="uploads.maxBytes"
      :disabled="disabled || uploads.full.value"
      :upload="onUpload"
      @file-reject="onReject"
    >
      <XhFileUploadHiddenInput />
      <XhFileUploadTrigger as-child>
        <XhButton
          v-bind="fieldControl"
          size="sm"
          variant="outline"
          :loading="uploads.uploading.value > 0"
          :disabled="disabled || uploads.full.value"
        >
          <XhButtonIndicator />
          <XhButtonPrefix><Icon icon="lucide:paperclip" /></XhButtonPrefix>
          <XhButtonLabel>{{ t('component.attachment_upload.attach') }}</XhButtonLabel>
        </XhButton>
      </XhFileUploadTrigger>
    </XhFileUploadRoot>
    <ul v-if="uploads.items.value.length > 0" class="flex flex-col gap-1 p-0 m-0 w-full list-none">
      <li v-for="item in uploads.items.value" :key="item.fileId" class="flex gap-2 items-center min-w-0 text-sm">
        <Icon :icon="item.contentType.startsWith('image/') ? 'lucide:image' : 'lucide:file-text'" />
        <span class="truncate" :title="item.fileName">{{ item.fileName }}</span>
        <span class="shrink-0 text-fg-muted">{{ formatFileSize(item.fileSize) }}</span>
        <XIconButton
          icon="lucide:x"
          :label="t('component.attachment_upload.remove', { name: item.fileName })"
          :disabled="disabled"
          @click="uploads.remove(item.fileId)"
        />
      </li>
    </ul>
  </div>
</template>
