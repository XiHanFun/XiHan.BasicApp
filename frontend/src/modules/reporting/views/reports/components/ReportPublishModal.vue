<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XhFieldControl, XhFieldLabel, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XInput } from '~/components'

/**
 * 发布报表弹窗：写一句版本说明，把草稿冻成新的版本；报表中心、大屏与按编码解析从此用它
 *
 * 由报表编辑器的菜单栏打开；有未保存的修改时先保存再发布
 */
defineOptions({ name: 'ReportPublishModal' })

const props = defineProps<{
  /** 下一个版本号 */
  nextVersion: number
  show: boolean
  submitting: boolean
}>()

const emit = defineEmits<{
  'publish': [note: string]
  'update:show': [value: boolean]
}>()

const { t } = useI18n()
const note = ref('')

// 每次打开清空上一次的说明
watch(() => props.show, (show) => {
  if (show)
    note.value = ''
})

/** 发布进行中不许关；取消、关闭钮与 Esc 都走这里 */
function updateShow(value: boolean): void {
  if (!value && props.submitting)
    return
  emit('update:show', value)
}
</script>

<template>
  <XEditModal
    :show="show"
    :title="t('reporting.reports.publish_title', { version: nextVersion })"
    :loading="submitting"
    :save-text="t('reporting.reports.command_publish')"
    @update:show="updateShow"
    @save="emit('publish', note)"
  >
    <XhFormRoot novalidate>
      <XhFieldRoot>
        <XhFieldLabel>{{ t('reporting.reports.version_note') }}</XhFieldLabel>
        <XhFieldControl>
          <XInput
            v-model:value="note"
            type="textarea"
            :max-length="500"
            :placeholder="t('reporting.reports.version_note_placeholder')"
            :autosize="{ minRows: 3, maxRows: 6 }"
          />
        </XhFieldControl>
      </XhFieldRoot>
    </XhFormRoot>
  </XEditModal>
</template>
