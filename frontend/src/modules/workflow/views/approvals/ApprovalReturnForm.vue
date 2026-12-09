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

/**
 * 审批详情办理区的「退回」：选退回到哪个节点后提交，意见用办理区的同一个输入框
 * 可选的节点由后端给出、最近走过的在前，缺省选第一个（上一步）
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

const options = computed(() => props.task.returnTargets.map((node, index) => ({
  label: index === 0
    ? t('workflow.approvals.return_previous', { node: node.nodeName })
    : node.nodeName,
  value: node.nodeId,
})))

watch(() => props.task, (task) => {
  target.value = task.returnTargets[0]?.nodeId ?? null
}, { immediate: true })

async function submit() {
  const nodeId = target.value
  if (!nodeId)
    return
  submitting.value = true
  try {
    const result = await tasks.return({ id: props.task.taskId, targetNodeId: nodeId, comment: props.comment.trim() || null })
    const node = props.task.returnTargets.find(item => item.nodeId === nodeId)?.nodeName ?? nodeId
    if (result.faultMessage)
      toast.warning(t('workflow.approvals.warn_faulted', { message: result.faultMessage }))
    else
      toast.success(t('workflow.approvals.msg_returned', { node }))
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
