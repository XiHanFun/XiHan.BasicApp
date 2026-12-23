<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { Size } from '@xihan-ui/core'
import { XhNumberFieldControl, XhNumberFieldDecrementTrigger, XhNumberFieldIncrementTrigger, XhNumberFieldInput, XhNumberFieldRoot } from '@xihan-ui/vue'
import { isDecimalText } from '~/utils'
import { useControlAttrs } from './control-attrs'

/**
 * 收发原文的数字输入：值以文本存的字段（参数值、条件值）用它，值本来就是数字的用 XNumberInput
 *
 * 1.50、1e3 不被改写，超出双精度的长数字不丢位；读不成数的内容原样留着，由表单校验指出来
 */
defineOptions({ name: 'XNumberTextInput', inheritAttrs: false })

withDefaults(defineProps<{
  placeholder?: string
  /** 三态不写时随外层 Field / Form 走；写了以本处为准 */
  disabled?: boolean
  invalid?: boolean
  /** 是否显示加减钮，默认显示 */
  showButton?: boolean
  size?: Size
}>(), {
  placeholder: undefined,
  disabled: undefined,
  invalid: undefined,
  showButton: true,
  size: 'sm',
})

const value = defineModel<string>('value', { required: true })

// 字段挂来的 id 与 aria-* 转交给输入框，见 control-attrs.ts
const { attrs, controlAttrs } = useControlAttrs()

/** 读数：不是十进制数的当作读不出，留着原文，不被 0x1F 这类写法换算掉 */
function parseNumber(text: string): number {
  return isDecimalText(text)
    ? Number(text)
    : Number.NaN
}

/** 失焦与步进后写回的文本：数没变就留着原来的写法，变了才按新数写 */
function formatNumber(next: number): string {
  const text = value.value.trim()
  return parseNumber(text) === next
    ? text
    : String(next)
}
</script>

<template>
  <XhNumberFieldRoot
    v-model:value="value"
    :class="attrs.class"
    :style="attrs.style"
    :parse="parseNumber"
    :format="formatNumber"
    :disabled="disabled"
    :invalid="invalid"
    :size="size"
  >
    <XhNumberFieldControl>
      <XhNumberFieldDecrementTrigger v-if="showButton" />
      <XhNumberFieldInput :placeholder="placeholder" v-bind="controlAttrs" />
      <XhNumberFieldIncrementTrigger v-if="showButton" />
    </XhNumberFieldControl>
  </XhNumberFieldRoot>
</template>
