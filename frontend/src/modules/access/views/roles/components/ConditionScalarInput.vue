<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ConditionValueKind } from '../permission-condition'
import { computed } from 'vue'
import { XDatePicker, XInput, XNumberTextInput, XSegmented, XTimeField } from '~/components'
import { isoToTimestamp, timestampToIso } from '~/components/common/date-picker-value'

/**
 * 条件里的一个值：数字、布尔、时刻、日期各用自己的控件，其余用文本框，收发文本
 */
defineOptions({ name: 'ConditionScalarInput' })

const props = withDefaults(defineProps<{
  kind: ConditionValueKind
  /** 写法提示，只有文本框显示 */
  placeholder?: string
  /** 不写时随外层 Field 走 */
  invalid?: boolean
  /** 两个并排时省掉加减钮 */
  compact?: boolean
}>(), {
  placeholder: undefined,
  invalid: undefined,
})

const value = defineModel<string>('value', { required: true })

const BOOLEAN_OPTIONS = [
  { value: 'true', label: 'true' },
  { value: 'false', label: 'false' },
]

const withTime = computed(() => props.kind === 'DateTime')

/** 布尔认 1 / 0 与大小写不同的写法，都对到同一项上；认不出的一项都不选中 */
const booleanValue = computed({
  get: () => {
    const text = value.value.trim().toLowerCase()
    if (text === '1')
      return 'true'
    return text === '0'
      ? 'false'
      : text
  },
  set: (next) => {
    value.value = next
  },
})

/** 日期控件收发时间戳，条件里存不带时区的日期（时间），由后端按配置的时区解释 */
const timestamp = computed({
  get: () => isoToTimestamp(value.value.trim()),
  set: (next) => {
    value.value = next === null
      ? ''
      : timestampToIso(next, withTime.value)
  },
})
</script>

<template>
  <XNumberTextInput v-if="kind === 'Number'" v-model:value="value" :invalid="invalid" :show-button="!compact" />
  <XSegmented v-else-if="kind === 'Boolean'" v-model:value="booleanValue" :options="BOOLEAN_OPTIONS" />
  <XTimeField v-else-if="kind === 'TimeOfDay'" v-model:value="value" :invalid="invalid" />
  <XDatePicker v-else-if="kind === 'Date' || kind === 'DateTime'" v-model:value="timestamp" :show-time="withTime" :invalid="invalid" />
  <XInput v-else v-model:value="value" :invalid="invalid" :placeholder="placeholder" clearable />
</template>
