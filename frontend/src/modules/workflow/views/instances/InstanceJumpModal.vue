<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XFieldLabel, XInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { workflowInstances } from '~/contracts'
import { jumpTargets } from './instance-labels'

/**
 * 管理员把实例跳到指定的审批节点或并行网关重新办理：在办的待办作废，目标按受理人规则重新找人
 */
defineOptions({ name: 'InstanceJumpModal' })

const props = defineProps<{
  /** 流程实例 */
  instanceId: string | null
}>()

const emit = defineEmits<{
  done: []
}>()

const show = defineModel<boolean>('show', { required: true })

const { t } = useI18n()
/** 弹窗底部的确认钮靠这个 id 关联到表单，点它走表单提交 */
const formId = useId()
const loading = ref(false)
const saving = ref(false)
const options = ref<{ label: string, value: string }[]>([])
const target = ref<string | null>(null)
const reason = ref('')
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => ({
    target: !target.value && t('workflow.instances.jump_target_required'),
  }),
  root: formId,
})

// 节点从实例所用的定义里取，每次打开都重新读，定义换了版本也对得上
watch(show, async (value) => {
  if (!value || !props.instanceId)
    return
  target.value = null
  reason.value = ''
  options.value = []
  fieldErrors.clear()
  loading.value = true
  try {
    const detail = await workflowInstances.get({ id: props.instanceId })
    options.value = jumpTargets(detail.document).map(node => ({
      label: node.title,
      value: node.id,
    }))
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.instances.err_load_detail'))
  }
  finally {
    loading.value = false
  }
})

/** 跳到选中的节点；没选节点时停在字段下方的提示，后端拒绝时弹窗留着可以改选 */
async function submit() {
  if (!fieldErrors.check() || !props.instanceId || !target.value)
    return
  saving.value = true
  try {
    const result = await workflowInstances.jump({
      id: props.instanceId,
      targetNodeId: target.value,
      reason: reason.value.trim() || null,
    })
    // 跳转已经生效，但实例在目标节点上又故障了：给警告，不当成失败
    if (result.faultMessage)
      toast.warning(t('workflow.instances.warn_faulted', { message: result.faultMessage }))
    else
      toast.success(t('workflow.instances.msg_jumped'))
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
    :title="t('workflow.instances.jump_title')"
    :width="480"
    :loading="saving"
    :save-text="t('workflow.instances.btn_jump')"
    save-tone="warning"
    :form-id="formId"
  >
    <XhFormRoot :id="formId" class="xh-edit-form-grid" data-testid="instance-jump-form" @submit="submit">
      <XhFieldRoot class="xh-span-2" :invalid="fieldErrors.invalid('target')" required>
        <XFieldLabel :help="t('workflow.instances.jump_target_help')">
          {{ t('workflow.instances.jump_target') }}
        </XFieldLabel>
        <XhFieldControl>
          <XSelect
            v-model:value="target"
            name="target"
            :options="options"
            :loading="loading"
            :invalid="fieldErrors.invalid('target')"
            :placeholder="t('workflow.instances.jump_target_placeholder')"
          />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('target') }}</XhFieldErrorText>
      </XhFieldRoot>
      <XhFieldRoot class="xh-span-2">
        <XhFieldLabel>{{ t('workflow.instances.reason') }}</XhFieldLabel>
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
