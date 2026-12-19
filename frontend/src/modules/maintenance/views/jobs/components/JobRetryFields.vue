<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { RetryForm } from '../job'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { XFieldLabel, XNumberInput, XSelect } from '~/components'
import { backoffOptions, MAX_RETRIES, MAX_RETRY_SECONDS } from '../job'

/**
 * 重试与执行时限：超时时间、最大重试次数、重试间隔、等待方式与指数退避的上限
 *
 * 新建与修改计划共用；时限与重试次数留空即不限时、不重试，设了重试次数才显示间隔与等待方式
 * 放在父表单的两列网格里，按字段排开
 */
defineOptions({ name: 'JobRetryFields' })

defineProps<{
  /** 重试间隔的提交前校验文案（设了重试次数却没填间隔）；没报出为空 */
  delayError?: string
}>()

const model = defineModel<RetryForm>({ required: true })

const { t } = useI18n()
const options = computed(() => backoffOptions(t))
const retrying = computed(() => model.value.maxRetries !== null)

/** 改一个字段，换成一份新的交给父表单 */
function set<K extends keyof RetryForm>(field: K, value: RetryForm[K]) {
  model.value = { ...model.value, [field]: value }
}
</script>

<template>
  <XhFieldRoot>
    <XFieldLabel :help="t('maintenance.jobs.timeout_hint')">
      {{ t('maintenance.jobs.timeout_label') }}
    </XFieldLabel>
    <XhFieldControl>
      <XNumberInput :value="model.timeoutSeconds" name="timeoutSeconds" :min="1" :max="MAX_RETRY_SECONDS" :precision="0" :placeholder="t('maintenance.jobs.no_timeout')" @update:value="(value: number | null) => set('timeoutSeconds', value)" />
    </XhFieldControl>
  </XhFieldRoot>

  <XhFieldRoot>
    <XFieldLabel :help="t('maintenance.jobs.retry_hint')">
      {{ t('maintenance.jobs.max_retry_count') }}
    </XFieldLabel>
    <XhFieldControl>
      <XNumberInput :value="model.maxRetries" name="maxRetries" :min="1" :max="MAX_RETRIES" :precision="0" :placeholder="t('maintenance.jobs.no_retry')" @update:value="(value: number | null) => set('maxRetries', value)" />
    </XhFieldControl>
  </XhFieldRoot>

  <template v-if="retrying">
    <XhFieldRoot :invalid="!!delayError" required>
      <XhFieldLabel>{{ t('maintenance.jobs.retry_delay_label') }}</XhFieldLabel>
      <XhFieldControl>
        <XNumberInput :value="model.retryDelaySeconds" name="retryDelaySeconds" :min="1" :max="MAX_RETRY_SECONDS" :precision="0" @update:value="(value: number | null) => set('retryDelaySeconds', value)" />
      </XhFieldControl>
      <XhFieldErrorText>{{ delayError }}</XhFieldErrorText>
    </XhFieldRoot>

    <XhFieldRoot>
      <XhFieldLabel>{{ t('maintenance.jobs.retry_backoff') }}</XhFieldLabel>
      <XhFieldControl>
        <XSelect :value="model.retryBackoff" name="retryBackoff" :options="options" @update:value="(value: unknown) => set('retryBackoff', value === 'Exponential' ? 'Exponential' : 'Fixed')" />
      </XhFieldControl>
    </XhFieldRoot>

    <XhFieldRoot v-if="model.retryBackoff === 'Exponential'" class="xh-span-2">
      <XFieldLabel :help="t('maintenance.jobs.retry_max_delay_hint')">
        {{ t('maintenance.jobs.retry_max_delay_label') }}
      </XFieldLabel>
      <XhFieldControl>
        <XNumberInput :value="model.retryMaxDelaySeconds" name="retryMaxDelaySeconds" :min="1" :max="MAX_RETRY_SECONDS" :precision="0" :placeholder="t('maintenance.jobs.no_timeout')" @update:value="(value: number | null) => set('retryMaxDelaySeconds', value)" />
      </XhFieldControl>
    </XhFieldRoot>
  </template>
</template>
