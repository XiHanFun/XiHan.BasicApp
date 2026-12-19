<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XhFieldControl, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XFieldLabel, XInput } from '~/components'
import { toast } from '~/composables'
import { tasks } from '~/contracts'
import { approveSummary } from './approval-labels'
import ApprovalOpinionPicker from './ApprovalOpinionPicker.vue'

/**
 * 批量同意选中的待办：每条按「同意」与同一句意见办理，办不了的逐项报回
 */
defineOptions({ name: 'ApprovalBatchApproveModal' })

const props = defineProps<{
  /** 选中的待办 */
  taskIds: readonly string[]
}>()

const emit = defineEmits<{
  done: []
}>()

const show = defineModel<boolean>('show', { required: true })

const { t } = useI18n()
/** 弹窗底部的确认钮靠这个 id 关联到表单，点它走表单提交 */
const formId = useId()
const saving = ref(false)
const comment = ref('')

// 每次打开都从空意见开始
watch(show, (value) => {
  if (value)
    comment.value = ''
})

/** 批量同意选中的待办 */
async function submit() {
  if (props.taskIds.length === 0)
    return
  saving.value = true
  try {
    const result = await tasks.approve({
      ids: [
        ...props.taskIds,
      ],
      comment: comment.value.trim() || null,
    })
    const summary = approveSummary(t, result)
    // 有办不了的用警示提示，带上第一条原因；办掉的已经生效，弹窗照样收起
    if (summary.tone === 'success')
      toast.success(summary.text)
    else
      toast.warning(summary.text)
    show.value = false
    emit('done')
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
  finally {
    saving.value = false
  }
}
</script>

<template>
  <XEditModal
    v-model:show="show"
    :title="t('workflow.approvals.batch_title', { count: taskIds.length })"
    :width="480"
    :loading="saving"
    :save-text="t('workflow.approvals.btn_batch_approve')"
    save-tone="success"
    :form-id="formId"
  >
    <XhFormRoot :id="formId" class="xh-edit-form-grid" data-testid="approval-batch-form" @submit="submit">
      <XhFieldRoot class="xh-span-2">
        <div class="flex items-center justify-between gap-2">
          <XFieldLabel :help="t('workflow.approvals.batch_comment_help')">
            {{ t('workflow.approvals.comment') }}
          </XFieldLabel>
          <ApprovalOpinionPicker v-model:comment="comment" />
        </div>
        <XhFieldControl>
          <XInput
            v-model:value="comment"
            type="textarea"
            :max-length="2000"
            :autosize="{ minRows: 2, maxRows: 5 }"
            :placeholder="t('workflow.approvals.comment_placeholder')"
          />
        </XhFieldControl>
      </XhFieldRoot>
    </XhFormRoot>
  </XEditModal>
</template>
