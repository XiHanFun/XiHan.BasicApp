<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ResponseOf } from '~/contracts'
import { XhFieldControl, XhFieldRoot } from '@xihan-ui/vue'
import { ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XFieldLabel, XInput } from '~/components'
import { toast } from '~/composables'
import { workflowLaunches } from '~/contracts'
import WorkflowFormView from '../../components/WorkflowFormView.vue'

/**
 * 发起中心的填表弹窗：取流程最新发布版绑定的表单与开始节点的字段权限，填好后发起
 *
 * 只交开始节点可写的字段；后端按同一份权限与模板规则复核，存进单据并作为流程变量
 */
defineOptions({ name: 'LaunchFormModal' })

const props = defineProps<{
  show: boolean
  /** 流程编码；null 是没选 */
  name: string | null
}>()

const emit = defineEmits<{
  'started': [instance: ResponseOf<'workflow-launches.start'>]
  'update:show': [value: boolean]
}>()

const { t } = useI18n()
const loading = ref(false)
const submitting = ref(false)
const launch = shallowRef<ResponseOf<'workflow-launches.get-form'> | null>(null)
const displayName = ref('')
const formRef = ref<InstanceType<typeof WorkflowFormView> | null>(null)

// 深链打开时挂载那一刻就是显示状态，故立即执行一次
watch(() => [props.show, props.name] as const, ([show, name]) => {
  if (show && name)
    void load(name)
}, { immediate: true })

/** 取这个流程的发起表单；取不到就关掉弹窗，没有表可填 */
async function load(name: string): Promise<void> {
  // 清掉上一个流程的表单与实例名称
  launch.value = null
  displayName.value = ''
  loading.value = true
  try {
    launch.value = await workflowLaunches.getForm({ name })
  }
  catch (error) {
    toast.danger((error as Error).message || t('workflow.launch.load_failed'))
    emit('update:show', false)
  }
  finally {
    loading.value = false
  }
}

/** 弹窗的开关交给宿主；提交还没回来时不让关，结果出来前弹窗一直在 */
function updateShow(value: boolean): void {
  if (!value && submitting.value)
    return
  emit('update:show', value)
}

/** 渲染器整表校验通过才提交，问题标在字段上；后端的错误用 toast 提示 */
async function submit(): Promise<void> {
  const current = launch.value
  // 表单还没取到，或上一次提交还没回来
  if (!current || submitting.value)
    return
  const data = formRef.value?.collect()
  // 整表校验没通过，焦点已停在第一个出问题的字段
  if (!data)
    return
  submitting.value = true
  try {
    // 带上取表单时的版本：填表期间发布了新版，也按眼前这张表发起
    const instance = await workflowLaunches.start({
      name: current.name,
      version: current.version,
      displayName: displayName.value.trim() || null,
      data: JSON.stringify(data),
    })
    toast.success(t('workflow.launch.started', { title: current.title }))
    // 发起成功先关弹窗，再通知宿主去看进度
    emit('update:show', false)
    emit('started', instance)
  }
  catch (error) {
    toast.danger((error as Error).message || t('workflow.launch.start_failed'))
  }
  finally {
    submitting.value = false
  }
}
</script>

<template>
  <XEditModal
    :show="show"
    :title="launch?.title || t('workflow.launch.form_title')"
    :width="760"
    :loading="submitting"
    :save-disabled="!launch"
    :save-text="t('workflow.launch.submit')"
    @update:show="updateShow"
    @save="submit"
  >
    <div v-if="loading" class="py-8 text-center text-sm text-muted-foreground">
      {{ t('workflow.launch.loading') }}
    </div>
    <div v-else-if="launch" class="flex flex-col gap-4">
      <p v-if="launch.description" class="m-0 text-sm text-muted-foreground">
        {{ launch.description }}
      </p>
      <XhFieldRoot>
        <XFieldLabel :help="t('workflow.launch.display_name_help')">
          {{ t('workflow.launch.display_name') }}
        </XFieldLabel>
        <XhFieldControl>
          <XInput v-model:value="displayName" :max-length="256" :placeholder="launch.title" />
        </XhFieldControl>
      </XhFieldRoot>
      <section class="flex flex-col gap-2" :aria-label="launch.templateName">
        <div class="text-sm font-medium">
          {{ launch.templateName }}
        </div>
        <WorkflowFormView
          ref="formRef"
          :schema="launch.schema"
          :access="launch.access"
          :scope="{ kind: 'launch', name: launch.name, version: launch.version }"
        />
      </section>
    </div>
  </XEditModal>
</template>
