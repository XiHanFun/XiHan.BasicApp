<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XhFieldControl, XhFieldErrorText, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XFieldLabel, XInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { workflowInstances } from '~/contracts'
import WorkflowUserPicker from '../../components/WorkflowUserPicker.vue'

/**
 * 管理员把实例的一条待办从当前受理人改给另一位，新受理人收到转办通知
 */
defineOptions({ name: 'InstanceReassignModal' })

const props = defineProps<{
  /** 流程实例 */
  instanceId: string | null
  /** 待办（实例详情里用户任务等待的 ID） */
  taskId: string | null
  /** 待办所在的节点名，写进标题 */
  nodeTitle?: string
}>()

const emit = defineEmits<{
  done: []
}>()

const show = defineModel<boolean>('show', { required: true })

const { t } = useI18n()
/** 弹窗底部的确认钮靠这个 id 关联到表单，点它走表单提交 */
const formId = useId()
const saving = ref(false)
const targetUser = ref<string | null>(null)
const reason = ref('')
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => ({
    targetUser: !targetUser.value && t('workflow.instances.reassign_user_required'),
  }),
  root: formId,
})

// 每次打开都从空表单开始，不带上次选的人、原因与报错
watch(show, (value) => {
  if (!value)
    return
  targetUser.value = null
  reason.value = ''
  fieldErrors.clear()
})

/** 把这条待办改给选中的人；没选人时停在字段下方的提示，后端拒绝时弹窗留着可以改选 */
async function submit() {
  if (!fieldErrors.check() || !props.instanceId || !props.taskId || !targetUser.value)
    return
  saving.value = true
  try {
    await workflowInstances.reassign({
      id: props.instanceId,
      taskId: props.taskId,
      targetUserId: targetUser.value,
      reason: reason.value.trim() || null,
    })
    toast.success(t('workflow.instances.msg_reassigned'))
    show.value = false
    emit('done')
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.instances.err_operation'))
  }
  finally {
    saving.value = false
  }
}
</script>

<template>
  <XEditModal
    v-model:show="show"
    :title="nodeTitle ? t('workflow.instances.reassign_title_node', { node: nodeTitle }) : t('workflow.instances.reassign_title')"
    :width="480"
    :loading="saving"
    :save-text="t('workflow.instances.btn_reassign')"
    :form-id="formId"
  >
    <XhFormRoot :id="formId" class="xh-edit-form-grid" data-testid="instance-reassign-form" @submit="submit">
      <XhFieldRoot class="xh-span-2" :invalid="fieldErrors.invalid('targetUser')" required>
        <XFieldLabel :help="t('workflow.instances.reassign_user_help')">
          {{ t('workflow.instances.reassign_user') }}
        </XFieldLabel>
        <XhFieldControl>
          <WorkflowUserPicker
            :value="targetUser"
            :invalid="fieldErrors.invalid('targetUser')"
            :placeholder="t('workflow.approvals.user_placeholder')"
            @update:value="(value: string | string[] | null) => targetUser = Array.isArray(value) ? (value[0] ?? null) : value"
          />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('targetUser') }}</XhFieldErrorText>
      </XhFieldRoot>
      <XhFieldRoot class="xh-span-2">
        <XFieldLabel :help="t('workflow.instances.reassign_reason_help')">
          {{ t('workflow.instances.reason') }}
        </XFieldLabel>
        <XhFieldControl>
          <XInput
            v-model:value="reason"
            type="textarea"
            :max-length="500"
            :autosize="{ minRows: 2, maxRows: 5 }"
            :placeholder="t('workflow.instances.reason_placeholder')"
          />
        </XhFieldControl>
      </XhFieldRoot>
    </XhFormRoot>
  </XEditModal>
</template>
