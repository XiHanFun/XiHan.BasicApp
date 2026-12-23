<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ConfigDataType } from '../use-configs'
import { useFieldControl, XhNumberFieldControl, XhNumberFieldDecrementTrigger, XhNumberFieldIncrementTrigger, XhNumberFieldInput, XhNumberFieldRoot } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { XCodeEditor, XInput, XSegmented } from '~/components'
import { isConfigNumber } from '../use-configs'

/**
 * 参数值的输入控件，随数据类型换：文本用多行输入框，数字用数字框，布尔三选一，JSON 对象与数组用代码编辑器
 *
 * 收发的一律是要落库的那串文本；换类型后不符的内容原样留着，由表单校验指出来，不悄悄改掉或清空
 * 放在 `<XhFieldControl :as-child="false">` 里用，字段的 id 与 aria-* 由这里落到真正的控件上
 */
defineOptions({ name: 'ConfigValueInput' })

const props = withDefaults(defineProps<{
  /** 参数的数据类型 */
  dataType: ConfigDataType
  /** 控件的 name */
  name: string
  /** 文本类型的行数 */
  rows?: number
  /** 留空即保留原值（编辑加密参数），占位文案与布尔的空选项随之换 */
  keepsValue?: boolean
}>(), {
  rows: 3,
  keepsValue: false,
})

const value = defineModel<string>('value', { required: true })

const { t } = useI18n()
const fieldControl = useFieldControl()

const placeholder = computed(() => (props.keepsValue
  ? t('settings.configs.encrypted_hint')
  : undefined))

/** 编辑器的占位文案：没有原值可保留时给一个写法示例 */
const jsonPlaceholder = computed(() => placeholder.value ?? (props.dataType === 'Array'
  ? '["a", "b"]'
  : '{ "enabled": true }'))

/** 数字框读数：不是十进制数的当作读不出，留着原文，不被 0x1F 这类写法换算掉 */
function parseNumber(text: string): number {
  return isConfigNumber(text)
    ? Number(text)
    : Number.NaN
}

/**
 * 数字框失焦与步进后写回的文本：数没变就留着原来的写法，变了才按新数写
 * 1.50、1e3 不被改写，超出双精度的长数字也不会丢位
 */
function formatNumber(next: number): string {
  const text = value.value.trim()
  return parseNumber(text) === next
    ? text
    : String(next)
}

/** 布尔里代表没有值的那一项 */
const EMPTY_CHOICE = 'empty'

const booleanOptions = computed(() => [
  {
    label: props.keepsValue
      ? t('settings.configs.value_keep')
      : t('settings.configs.value_unset'),
    value: EMPTY_CHOICE,
  },
  // 选什么就存什么，与列表和接口里的写法一致，不翻译
  { label: 'true', value: 'true' },
  { label: 'false', value: 'false' },
])

/** 布尔选中的那一项；内容不是 true、false 时一项都不选中 */
const booleanChoice = computed({
  get: () => (value.value.trim() === ''
    ? EMPTY_CHOICE
    : value.value),
  set: (choice) => {
    value.value = choice === EMPTY_CHOICE
      ? ''
      : choice
  },
})
</script>

<template>
  <XhNumberFieldRoot
    v-if="dataType === 'Number'"
    v-model:value="value"
    :parse="parseNumber"
    :format="formatNumber"
    size="sm"
  >
    <XhNumberFieldControl>
      <XhNumberFieldDecrementTrigger />
      <XhNumberFieldInput v-bind="fieldControl" :name="name" :placeholder="placeholder" />
      <XhNumberFieldIncrementTrigger />
    </XhNumberFieldControl>
  </XhNumberFieldRoot>
  <XSegmented
    v-else-if="dataType === 'Boolean'"
    v-model:value="booleanChoice"
    v-bind="fieldControl"
    :options="booleanOptions"
    full-width
  />
  <div v-else-if="dataType === 'Json' || dataType === 'Array'" class="config-value-editor">
    <XCodeEditor
      v-model:value="value"
      v-bind="fieldControl"
      :name="name"
      language="json"
      height="100%"
      :placeholder="jsonPlaceholder"
      inline
    />
  </div>
  <XInput
    v-else
    v-model:value="value"
    v-bind="fieldControl"
    :name="name"
    type="textarea"
    :rows="rows"
    clearable
    autocomplete="off"
    :placeholder="placeholder"
  />
</template>

<style scoped>
/* 编辑器按需加载，外层先占好高度，加载出来时弹窗不跳 */
.config-value-editor {
  inline-size: 100%;
  block-size: calc(var(--xh-space-8) * 4);
}
</style>
