<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ConfigDataType } from '../use-configs'
import { useFieldControl } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { XInput, XJsonInput, XNumberTextInput, XSegmented } from '~/components'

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
  <XNumberTextInput
    v-if="dataType === 'Number'"
    v-model:value="value"
    v-bind="fieldControl"
    :name="name"
    :placeholder="placeholder"
  />
  <XSegmented
    v-else-if="dataType === 'Boolean'"
    v-model:value="booleanChoice"
    v-bind="fieldControl"
    :options="booleanOptions"
    full-width
  />
  <XJsonInput
    v-else-if="dataType === 'Json' || dataType === 'Array'"
    v-model:value="value"
    v-bind="fieldControl"
    :name="name"
    :placeholder="jsonPlaceholder"
  />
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
