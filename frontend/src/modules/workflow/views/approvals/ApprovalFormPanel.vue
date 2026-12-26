<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ResponseOf } from '~/contracts'
import { computed, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { toast } from '~/composables'
import { approvals } from '~/contracts'
import WorkflowFormView from '../../components/WorkflowFormView.vue'
import { standardOutcome } from '../instances/instance-labels'

/**
 * 审批详情里流程绑定的表单：按我在这条流程里的字段权限渲染单据（approvals.get-form）
 *
 * 有我的待办时按那个节点的权限，可写的字段能改，办理时经 getVariables() 随结果一并提交；没有待办只读看
 * 流程没绑表单时显示 fallback 插槽
 */
defineOptions({ name: 'ApprovalFormPanel' })

const props = defineProps<{
  instanceId: string
  /** 正在办理的待办；没有即只看 */
  taskId: string | null
}>()

type ApprovalForm = NonNullable<ResponseOf<'approvals.get-form'>['form']>

const { t } = useI18n()
const loading = ref(false)
const form = shallowRef<ApprovalForm | null>(null)
const formRef = ref<InstanceType<typeof WorkflowFormView> | null>(null)

/** 表单已有的数据；内容读不出来为 null，按模板的初始值显示 */
const values = computed<Record<string, unknown> | null>(() => {
  if (!form.value)
    return null
  try {
    return JSON.parse(form.value.data) as Record<string, unknown>
  }
  catch {
    return null
  }
})
/** 按待办节点的权限办理：有可写的字段才收 */
const editable = computed(() => {
  const current = form.value
  if (!current?.taskId)
    return false
  return current.access.default === 'Write' || Object.values(current.access.fields).includes('Write')
})

// 换了流程或待办就重取表单，权限随待办所在的节点变
watch(() => [props.instanceId, props.taskId] as const, ([instanceId, taskId]) => {
  void load(instanceId, taskId)
}, { immediate: true })

/** 取流程绑定的表单与我的字段权限，没绑表单为空 */
async function load(instanceId: string, taskId: string | null): Promise<void> {
  loading.value = true
  form.value = null
  try {
    form.value = (await approvals.getForm({ id: instanceId, taskId })).form ?? null
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_form'))
  }
  finally {
    loading.value = false
  }
}

/**
 * 办理时随结果提交的变量
 * @param outcome 办理结果：驳回不校验、不提交表单
 * @returns 可写字段的值；没有表单或没有可写字段为 undefined；没通过校验为 null，问题标在字段上
 */
function getVariables(outcome: string): Record<string, unknown> | null | undefined {
  // 没有可写的字段就没有可交的；驳回不要求先把表填完整
  if (!editable.value || standardOutcome(outcome) === 'rejected')
    return undefined
  return formRef.value?.collect() ?? null
}

defineExpose({ getVariables })
</script>

<template>
  <div v-if="loading" class="py-4 text-center text-sm text-muted-foreground">
    {{ t('workflow.approvals.form_loading') }}
  </div>
  <div v-else-if="form" class="flex flex-col gap-2">
    <div class="flex items-center gap-2 text-sm">
      <span class="font-medium">{{ form.templateName }}</span>
      <span class="text-muted-foreground">v{{ form.templateVersion }}</span>
    </div>
    <WorkflowFormView
      ref="formRef"
      :schema="form.schema"
      :access="form.access"
      :values="values"
      :readonly="!editable"
      :scope="{ kind: 'approval', instanceId, taskId: form.taskId ?? null }"
    />
  </div>
  <slot v-else name="fallback" />
</template>
