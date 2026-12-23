<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { JobCreateForm, JobResponse, JobTypeOption, RetryForm } from '../job'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSwitch } from '@xihan-ui/vue'
import { computed, reactive, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XCombobox, XEditModal, XFieldLabel, XInput, XJsonInput } from '~/components'
import { toast, useFieldErrors, useTimezoneOptions } from '~/composables'
import { errorText } from '~/utils'
import { blankHttpCall, blankRetry, createJob, HTTP_CALL_JOB_TYPE, jobCreateProblems, loadJobTypeOptions } from '../job'
import HttpCallFields from './HttpCallFields.vue'
import JobRetryFields from './JobRetryFields.vue'
import JobScheduleEditor from './JobScheduleEditor.vue'

/**
 * 新建作业：按已登记的作业类型运行时登记
 *
 * 填作业名、类型、计划（Cron 构建器或间隔秒数）与时区、参数（JSON 对象；HTTP 调用改填地址、方法、请求头与请求体）、重试与执行时限、是否允许并发与说明
 * 必填、作业名文法、参数是不是 JSON 对象、HTTP 调用的地址、请求头与请求体和重试间隔在提交前校验，落在字段下方，JSON 离开字段时就报；
 * 保存走 jobs.create，后端拒绝的（作业名重复、类型没登记、计划写错等）弹提示
 */
defineOptions({ name: 'JobCreateDialog' })

const props = defineProps<{
  show: boolean
}>()

const emit = defineEmits<{
  (e: 'update:show', value: boolean): void
  (e: 'saved', job: JobResponse): void
}>()

/** 参数的示例（JSON 与语言无关，不进文案；花括号也会被 vue-i18n 当成插值） */
const DATA_EXAMPLE = '{ "days": 7 }'

const { t } = useI18n()
const formId = useId()
const timeZones = useTimezoneOptions()

/** 新建时的空表单；重试与执行时限另存一份 */
function blank(): Omit<JobCreateForm, keyof RetryForm> {
  return {
    name: '',
    jobType: '',
    expression: '',
    timeZone: '',
    data: '',
    http: blankHttpCall(),
    allowConcurrent: false,
    description: '',
  }
}

const form = reactive(blank())
const retry = ref<RetryForm>(blankRetry())
const saving = ref(false)
const typeOptions = ref<JobTypeOption[]>([])
const concurrentLabelId = useId()
const fieldErrors = useFieldErrors({
  validate: () => jobCreateProblems(t, {
    ...form,
    ...retry.value,
  }),
  root: formId,
})

const timeZoneOptions = computed(() => timeZones.withCurrent(form.timeZone).map(zone => ({ label: zone.label, value: zone.value })))

// 每次打开都从空表单开始，再取作业类型的选项；取不到只提示
watch(() => props.show, async (show) => {
  if (!show)
    return
  Object.assign(form, blank())
  retry.value = blankRetry()
  fieldErrors.clear()
  void timeZones.ensureLoaded()
  try {
    typeOptions.value = await loadJobTypeOptions()
  }
  catch (error) {
    toast.danger(errorText(error) || t('maintenance.jobs.create_failed'))
  }
}, { immediate: true })

/** 选时区，清空写成空串 */
function onTimeZone(value: unknown) {
  form.timeZone = value === null || value === undefined
    ? ''
    : String(value)
}

/** 提交新建作业，成功后通知列表并关弹窗 */
async function submit() {
  // 正在保存，或没填对（问题报在字段下方）就不提交
  if (saving.value || !fieldErrors.check())
    return
  saving.value = true
  try {
    const saved = await createJob({
      ...form,
      ...retry.value,
    })
    toast.success(t('maintenance.jobs.created'))
    emit('saved', saved)
    emit('update:show', false)
  }
  catch (error) {
    // 后端拒绝的只提示，弹窗留着，填过的不丢
    toast.danger(errorText(error) || t('maintenance.jobs.create_failed'))
  }
  finally {
    saving.value = false
  }
}
</script>

<template>
  <XEditModal
    :show="show"
    :title="t('maintenance.jobs.create_title')"
    :loading="saving"
    :form-id="formId"
    @update:show="(value: boolean) => emit('update:show', value)"
  >
    <XhFormRoot :id="formId" class="xh-edit-form-grid" data-testid="job-create-form" @submit="submit">
      <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
        <XFieldLabel :help="t('maintenance.jobs.name_hint')">
          {{ t('maintenance.jobs.task_code') }}
        </XFieldLabel>
        <XhFieldControl>
          <XInput v-model:value="form.name" name="name" clearable autocomplete="off" :placeholder="t('maintenance.jobs.name_placeholder')" />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
      </XhFieldRoot>

      <XhFieldRoot :invalid="fieldErrors.invalid('jobType')" required>
        <XhFieldLabel>{{ t('maintenance.jobs.job_type') }}</XhFieldLabel>
        <XhFieldControl>
          <XCombobox
            :value="form.jobType || null"
            name="jobType"
            :options="typeOptions"
            :placeholder="t('maintenance.jobs.job_type_placeholder')"
            @update:value="value => form.jobType = typeof value === 'string' ? value : ''"
          />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('jobType') }}</XhFieldErrorText>
      </XhFieldRoot>

      <XhFieldRoot class="xh-span-2" :invalid="fieldErrors.invalid('expression')" required>
        <XhFieldLabel>{{ t('maintenance.jobs.schedule') }}</XhFieldLabel>
        <XhFieldControl :as-child="false">
          <JobScheduleEditor v-model:expression="form.expression" :invalid="fieldErrors.invalid('expression')" />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('expression') }}</XhFieldErrorText>
      </XhFieldRoot>

      <XhFieldRoot class="xh-span-2">
        <XFieldLabel :help="t('maintenance.jobs.time_zone_hint')">
          {{ t('maintenance.jobs.time_zone') }}
        </XFieldLabel>
        <XhFieldControl>
          <XCombobox
            :options="timeZoneOptions"
            :value="form.timeZone || null"
            :loading="timeZones.loading.value"
            :placeholder="t('maintenance.jobs.time_zone_placeholder')"
            clearable
            allow-custom-value
            @update:value="onTimeZone"
          />
        </XhFieldControl>
      </XhFieldRoot>

      <HttpCallFields
        v-if="form.jobType === HTTP_CALL_JOB_TYPE"
        v-model="form.http"
        :url-error="fieldErrors.error('httpUrl')"
        :headers-error="fieldErrors.error('httpHeaders')"
        :body-error="fieldErrors.error('httpBody')"
        @body-leave="fieldErrors.reveal('httpBody')"
      />

      <XhFieldRoot v-else class="xh-span-2" :invalid="fieldErrors.invalid('data')" @focusout="fieldErrors.reveal('data')">
        <XFieldLabel :help="t('maintenance.jobs.data_hint')">
          {{ t('maintenance.jobs.data') }}
        </XFieldLabel>
        <XhFieldControl>
          <XJsonInput v-model:value="form.data" name="data" :placeholder="DATA_EXAMPLE" />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('data') }}</XhFieldErrorText>
      </XhFieldRoot>

      <JobRetryFields v-model="retry" :delay-error="fieldErrors.error('retryDelaySeconds')" />

      <XhFieldRoot>
        <XhFieldLabel :id="concurrentLabelId">
          {{ t('maintenance.jobs.allow_concurrent') }}
        </XhFieldLabel>
        <XhFieldControl>
          <XhSwitch v-model:checked="form.allowConcurrent" :aria-labelledby="concurrentLabelId" />
        </XhFieldControl>
      </XhFieldRoot>

      <XhFieldRoot class="xh-span-2">
        <XhFieldLabel>{{ t('maintenance.jobs.task_description') }}</XhFieldLabel>
        <XhFieldControl>
          <XInput v-model:value="form.description" name="description" type="textarea" :max-length="500" show-count :autosize="{ minRows: 2, maxRows: 6 }" :placeholder="t('maintenance.jobs.description_placeholder')" />
        </XhFieldControl>
      </XhFieldRoot>
    </XhFormRoot>
  </XEditModal>
</template>
