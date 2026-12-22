<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { Size } from '@xihan-ui/core'
import {
  XhTagsInputControl,
  XhTagsInputInput,
  XhTagsInputItem,
  XhTagsInputItemDeleteTrigger,
  XhTagsInputItemPreview,
  XhTagsInputItemText,
  XhTagsInputRoot,
} from '@xihan-ui/vue'
import { useControlAttrs } from './control-attrs'

/**
 * 可增删的标签串：回车成条，退格/叉号删条
 */
defineOptions({ name: 'XTagsInput', inheritAttrs: false })

withDefaults(defineProps<{
  placeholder?: string
  /** 不写时随外层 Field / Form 的 disabled 走；写了以本处为准 */
  disabled?: boolean
  /** 最多几条 */
  maxTags?: number
  /** 除回车外还有哪些字符断成一条，如逗号与空格 */
  delimiter?: string | string[]
  /** 粘贴时按 delimiter 一次拆成多条 */
  addOnPaste?: boolean
  /** 焦点离开时框里没回车的文字：add 成条，clear 丢掉；不写时原样留着 */
  blurBehavior?: 'add' | 'clear'
  /** 标出出错，接字段的 invalid */
  invalid?: boolean
  /** 与表单里的其它字段同一档：缺省 sm，与 XInput / XSelect 一致 */
  size?: Size
}>(), {
  placeholder: undefined,
  disabled: undefined,
  maxTags: undefined,
  delimiter: undefined,
  addOnPaste: false,
  blurBehavior: undefined,
  invalid: undefined,
  size: 'sm',
})

// 字段挂来的 id 与 aria-* 转交给输入框，见 control-attrs.ts
const { attrs, controlAttrs } = useControlAttrs()

const value = defineModel<string[]>('value', {
  default: () => [],
})
</script>

<template>
  <XhTagsInputRoot
    v-slot="{ value: items }"
    class="x-tags-input"
    :class="attrs.class"
    :style="attrs.style"
    :value="value"
    :disabled="disabled"
    :max-tags="maxTags"
    :delimiter="delimiter"
    :add-on-paste="addOnPaste"
    :blur-behavior="blurBehavior"
    :invalid="invalid"
    :size="size"
    @update:value="(next: string[]) => (value = next)"
  >
    <XhTagsInputControl>
      <XhTagsInputItem v-for="item in items" :key="item" :value="item">
        <XhTagsInputItemPreview>
          <XhTagsInputItemText>{{ item }}</XhTagsInputItemText>
          <XhTagsInputItemDeleteTrigger />
        </XhTagsInputItemPreview>
      </XhTagsInputItem>
      <XhTagsInputInput :placeholder="placeholder" v-bind="controlAttrs" />
    </XhTagsInputControl>
  </XhTagsInputRoot>
</template>
