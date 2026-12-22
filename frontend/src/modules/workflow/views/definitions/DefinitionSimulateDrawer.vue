<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { Tone } from '@xihan-ui/core'
import type { WorkflowDefinitionRow } from './definition-metadata'
import type { SimulationNode, SimulationResult } from './definition-simulation'
import { XhButton, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldRoot, XhSeparator, XhStepsDescription, XhStepsIndicator, XhStepsItem, XhStepsList, XhStepsRoot, XhStepsSeparator, XhStepsTitle, XhStepsTrigger, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, reactive, ref, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, XFieldLabel, XInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { workflowDefinitions } from '~/contracts'
import WorkflowUserPicker from '../../components/WorkflowUserPicker.vue'
import { outcomeLabel } from '../approvals/approval-labels'
import { simulationEnd, simulationForm, simulationNodes, simulationProblems, simulationStepLines, simulationStepTitle, toSimulationRequest } from './definition-simulation'

/**
 * 推演流程定义：按发起人、起始变量与每个审批节点假定的结论把定义走一遍，看会经过哪些节点、找到哪些人
 *
 * 只读，不发起流程；推演的是已保存的定义
 */
defineOptions({ name: 'DefinitionSimulateDrawer' })

const props = defineProps<{
  /** 推演的定义；为空时不加载 */
  source: WorkflowDefinitionRow | null
}>()

const open = defineModel<boolean>('open', { required: true })

const { t } = useI18n()

const loading = ref(false)
const running = ref(false)
const nodes = ref<SimulationNode[]>([])
const form = reactive(simulationForm([]))
const result = ref<SimulationResult | null>(null)

/** 变量格式报在字段下方；后端返回的错误用 toast */
const conditions = useTemplateRef<HTMLElement>('conditions')
const fieldErrors = useFieldErrors({
  validate: () => simulationProblems(t, form),
  root: conditions,
})

/** 推演收场的文案与色调，还没推演为 null */
const end = computed(() => result.value
  ? simulationEnd(t, result.value)
  : null)
/** 出错的那一步标红，其余跟随步骤条 */
const stepTones = computed(() => {
  const tones: Record<number, Tone> = {}
  result.value?.steps.forEach((step, index) => {
    if (step.faultMessage)
      tones[index] = 'danger'
  })
  return tones
})

/** 取定义的当前内容，列出每个审批节点供假定结论 */
async function load(source: WorkflowDefinitionRow) {
  loading.value = true
  result.value = null
  // 上次推演的结果与报错不留给这次
  fieldErrors.clear()
  try {
    const detail = await workflowDefinitions.get({ id: source.id })
    nodes.value = simulationNodes(detail.document)
    Object.assign(form, simulationForm(nodes.value))
  }
  catch (error) {
    // 取不到定义就没法推演，提示后收起抽屉
    toast.danger((error as Error)?.message || t('workflow.definitions.err_load_detail'))
    open.value = false
  }
  finally {
    loading.value = false
  }
}

// 打开抽屉或换了定义就重新取
watch(() => [open.value, props.source] as const, ([isOpen, source]) => {
  if (isOpen && source)
    void load(source)
}, { immediate: true })

/** 按填好的条件推演一遍，结果画成步骤条；可以改了条件再推 */
async function run() {
  // 没有定义，或变量不是 JSON 对象（错误已显示在字段下方）
  if (!props.source || !fieldErrors.check())
    return
  running.value = true
  try {
    result.value = await workflowDefinitions.simulate(toSimulationRequest(props.source.id, form, nodes.value))
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.definitions.err_simulate'))
  }
  finally {
    running.value = false
  }
}
</script>

<template>
  <XhDrawerRoot v-model:open="open" placement="right">
    <XhDrawerContent class="w-3xl">
      <XhDrawerTitle>{{ t('workflow.definitions.simulate_title', { name: source?.displayName || source?.name || '' }) }}</XhDrawerTitle>
      <XhDrawerCloseTrigger />

      <div v-if="loading" class="py-8 text-center text-muted-foreground">
        {{ t('workflow.definitions.loading') }}
      </div>

      <div v-else class="flex flex-col gap-4">
        <section ref="conditions" class="flex flex-col gap-3" :aria-label="t('workflow.definitions.simulate_conditions')">
          <XhSeparator>{{ t('workflow.definitions.simulate_conditions') }}</XhSeparator>
          <XhFieldRoot>
            <XFieldLabel :help="t('workflow.definitions.simulate_starter_help')">
              {{ t('workflow.definitions.simulate_starter') }}
            </XFieldLabel>
            <XhFieldControl>
              <WorkflowUserPicker
                :value="form.starterId"
                :placeholder="t('workflow.definitions.simulate_starter_placeholder')"
                @update:value="(value: string | string[] | null) => form.starterId = Array.isArray(value) ? (value[0] ?? null) : value"
              />
            </XhFieldControl>
          </XhFieldRoot>
          <XhFieldRoot :invalid="fieldErrors.invalid('variables')">
            <XFieldLabel :help="t('workflow.definitions.simulate_variables_help')">
              {{ t('workflow.definitions.variables') }}
            </XFieldLabel>
            <XhFieldControl>
              <XInput v-model:value="form.variables" type="textarea" :autosize="{ minRows: 3, maxRows: 8 }" class="font-mono" />
            </XhFieldControl>
            <XhFieldErrorText>{{ fieldErrors.error('variables') }}</XhFieldErrorText>
          </XhFieldRoot>
          <div v-if="nodes.length > 0" class="grid grid-cols-2 gap-3">
            <XhFieldRoot v-for="node in nodes" :key="node.nodeId">
              <XFieldLabel :help="t('workflow.definitions.simulate_outcome_help')">
                {{ node.nodeName }}
              </XFieldLabel>
              <XhFieldControl>
                <XSelect
                  :value="form.outcomes[node.nodeId] ?? null"
                  :options="node.outcomes.map(outcome => ({ label: outcomeLabel(t, outcome), value: outcome }))"
                  @update:value="(value: string | number | Array<string | number> | null) => form.outcomes[node.nodeId] = typeof value === 'string' ? value : 'approved'"
                />
              </XhFieldControl>
            </XhFieldRoot>
          </div>
          <p v-else class="m-0 text-sm text-muted-foreground">
            {{ t('workflow.definitions.simulate_no_user_tasks') }}
          </p>
          <div class="flex justify-end">
            <XhButton size="sm" :loading="running" @click="run">
              <Icon icon="lucide:route" />
              {{ t('workflow.definitions.btn_simulate') }}
            </XhButton>
          </div>
        </section>

        <section v-if="result && end" class="flex flex-col gap-2" :aria-label="t('workflow.definitions.simulate_result')">
          <XhSeparator>{{ t('workflow.definitions.simulate_result') }}</XhSeparator>
          <div>
            <XhTagRoot variant="subtle" :tone="end.tone" size="sm">
              <XhTagLabel>{{ end.label }}</XhTagLabel>
            </XhTagRoot>
          </div>
          <XhStepsRoot
            :count="result.steps.length"
            :value="result.steps.length"
            :tones="stepTones"
            orientation="vertical"
            size="sm"
            read-only
            :translations="{ list: t('workflow.definitions.simulate_result') }"
          >
            <XhStepsList>
              <XhStepsItem v-for="(step, index) in result.steps" :key="`${step.nodeId}-${index}`" :value="index">
                <XhStepsTrigger>
                  <XhStepsIndicator>
                    <Icon v-if="step.faultMessage" icon="lucide:x" />
                  </XhStepsIndicator>
                  <XhStepsTitle>{{ simulationStepTitle(t, step) }}</XhStepsTitle>
                  <XhStepsDescription v-if="simulationStepLines(t, step).length > 0">
                    <span v-for="(line, lineIndex) in simulationStepLines(t, step)" :key="lineIndex" class="block whitespace-pre-wrap">{{ line }}</span>
                  </XhStepsDescription>
                </XhStepsTrigger>
                <XhStepsSeparator />
              </XhStepsItem>
            </XhStepsList>
          </XhStepsRoot>
        </section>
      </div>
    </XhDrawerContent>
  </XhDrawerRoot>
</template>
