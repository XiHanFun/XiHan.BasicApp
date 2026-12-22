<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import { XhTimeFieldClearTrigger, XhTimeFieldControl, XhTimeFieldRoot, XhTimeFieldSegment, XhTimeFieldSegmentGroup } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useControlAttrs } from './control-attrs'
import { segmentGroupWiring } from './date-picker-wiring'

/**
 * 一天里的时刻（24 小时制，时:分），值是 HH:mm，没填为空串
 * 逐段输入或上下键调，写不出不合法的时刻；字段接线落在 role=group 的 Control 上，读屏先念字段标签再念段名
 */
defineOptions({ name: 'XTimeField', inheritAttrs: false })

withDefaults(defineProps<{
  invalid?: boolean
}>(), {
  invalid: undefined,
})

const value = defineModel<string>('value', { default: '' })

const { attrs, controlAttrs } = useControlAttrs()
const groupAttrs = computed(() => segmentGroupWiring(controlAttrs.value))
</script>

<template>
  <XhTimeFieldRoot
    v-slot="{ segments }"
    :class="attrs.class"
    :style="attrs.style"
    :value="value"
    granularity="minute"
    :hour-cycle="24"
    :invalid="invalid"
    size="sm"
    @update:value="(next: string) => (value = next)"
  >
    <XhTimeFieldControl v-bind="groupAttrs">
      <XhTimeFieldSegmentGroup>
        <template v-for="(segment, i) in segments" :key="segment">
          <span v-if="i > 0" aria-hidden="true">:</span>
          <XhTimeFieldSegment :segment="segment" />
        </template>
      </XhTimeFieldSegmentGroup>
      <XhTimeFieldClearTrigger />
    </XhTimeFieldControl>
  </XhTimeFieldRoot>
</template>
