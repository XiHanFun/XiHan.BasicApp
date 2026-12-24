<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { StyleValue } from 'vue'
import type { CodeEditorAutosize } from './code-editor-size'
import { defineAsyncComponent } from 'vue'
import { inlineEditorHeight } from './code-editor-size'
import { useControlAttrs } from './control-attrs'

/**
 * JSON 输入：表单里填 JSON 的字段用它，收发原文
 *
 * 外观同多行输入框，高度在行数区间内随内容走；写错的地方输入途中就标出波浪线，
 * 字段下方的文案由调用方用 jsonTextProblem 查，放在 XhFieldControl 里时字段的 id 与 aria-* 照样接得上
 */
defineOptions({ name: 'XJsonInput', inheritAttrs: false })

withDefaults(defineProps<{
  /** JSON 原文 */
  value?: null | string
  /** 没有内容时的占位文案，一般写个示例 */
  placeholder?: string
  readonly?: boolean
  /** 高度随内容走的行数区间 */
  autosize?: CodeEditorAutosize
}>(), {
  value: '',
  placeholder: undefined,
  readonly: false,
  autosize: () => ({ minRows: 4, maxRows: 12 }),
})

const emit = defineEmits<{
  'update:value': [value: string]
}>()

// monaco 体积大，用到时才加载
const XCodeEditor = defineAsyncComponent(() => import('./XCodeEditor.vue'))

const { attrs, controlAttrs } = useControlAttrs()
</script>

<template>
  <!-- 编辑器加载出来之前先占好最少行数的高度，弹窗不跳 -->
  <div class="x-json-input" :class="attrs.class" :style="[{ minBlockSize: inlineEditorHeight(autosize) }, attrs.style as StyleValue]">
    <XCodeEditor
      v-bind="controlAttrs"
      :value="value"
      language="json"
      inline
      :autosize="autosize"
      :placeholder="placeholder"
      :readonly="readonly"
      @update:value="(next: string) => emit('update:value', next)"
    />
  </div>
</template>

<style scoped>
.x-json-input {
  inline-size: 100%;
}
</style>
