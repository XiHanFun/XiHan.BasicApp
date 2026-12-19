<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ResponseOf } from '~/contracts'
import { XhButton, XhFieldControl, XhFieldRoot } from '@xihan-ui/vue'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XFieldLabel, XSelect } from '~/components'
import { toast } from '~/composables'
import { tasks } from '~/contracts'
import { returnOptions, STARTER_TARGET } from './approval-return'

/**
 * 审批详情办理区的「退回」：选退回到哪个节点或发起人后提交，意见用办理区的同一个输入框
 *
 * 可选的节点由后端给出、最近走过的在前，缺省选第一个（上一步）；退回给发起人时发起人改过后重新提交，流程不结束
 */
defineOptions({ name: 'ApprovalReturnForm' })

const props = defineProps<{
  task: NonNullable<ResponseOf<'approvals.get'>['task']>
  comment: string
}>()

const emit = defineEmits<{
  /** 不退回，回到办理按钮 */
  back: []
  /** 已退回 */
  done: []
}>()

const { t } = useI18n()

const target = ref<string | null>(null)
const submitting = ref(false)

const options = computed(() => returnOptions(t, props.task))

// 换了待办重新选缺省目标，即列表里的第一个
watch(() => props.task, () => {
  target.value = options.value[0]?.value ?? null
}, { immediate: true })

/** 提交退回 */
async function submit() {
  const nodeId = target.value
  if (!nodeId)
    return
  submitting.value = true
  try {
    const toStarter = nodeId === STARTER_TARGET
    const comment = props.comment.trim() || null
    const result = toStarter
      ? await tasks.return({ id: props.task.taskId, toStarter: true, comment })
      : await tasks.return({ id: props.task.taskId, targetNodeId: nodeId, comment })
    // 退回已经生效，是流程往下走时出了故障
    if (result.faultMessage)
      toast.warning(t('workflow.approvals.warn_faulted', { message: result.faultMessage }))
    else if (toStarter)
      toast.success(t('workflow.approvals.msg_returned_starter'))
    else
      toast.success(t('workflow.approvals.msg_returned', { node: options.value.find(item => item.value === nodeId)?.label ?? nodeId }))
    emit('done')
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
  finally {
    submitting.value = false
  }
}
</script>

<template>
  <div class="flex flex-col gap-2">
    <XhFieldRoot required>
      <XFieldLabel :help="t('workflow.approvals.return_target_help')">
        {{ t('workflow.approvals.return_target') }}
      </XFieldLabel>
      <XhFieldControl>
        <XSelect
          :value="target"
          :options="options"
          @update:value="(value: string | number | Array<string | number> | null) => target = typeof value === 'string' ? value : null"
        />
      </XhFieldControl>
    </XhFieldRoot>
    <div class="flex justify-end gap-2">
      <XhButton variant="subtle" size="sm" :disabled="submitting" @click="emit('back')">
        {{ t('workflow.approvals.btn_back') }}
      </XhButton>
      <XhButton tone="warning" size="sm" :loading="submitting" :disabled="!target" @click="submit">
        {{ t('workflow.approvals.btn_confirm_return') }}
      </XhButton>
    </div>
  </div>
</template>
