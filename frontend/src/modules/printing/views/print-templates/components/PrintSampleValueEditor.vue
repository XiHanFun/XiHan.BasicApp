<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { PrintSampleFormField, PrintSampleInputType } from '~/printing'
import { XhSwitch } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { XDatePicker, XInput, XNumberInput } from '~/components'
import { inferPrintSampleInputType } from '~/printing'

/**
 * 模拟打印数据单值编辑器：按登记的字段类型或当前样例值选输入控件
 *
 * 交出的值保持打印数据的字符串、数值与布尔类型；图片、条码、二维码一律按文本
 * 开关与日期没有占位文字可作名字：字段里由字段标签起名（aria-labelledby 优先），明细表单元格里靠 aria-label 取列名
 */
defineOptions({ name: 'PrintSampleValueEditor' })

const props = defineProps<{
  field: PrintSampleFormField
  value: unknown
}>()

const emit = defineEmits<{
  'update:value': [value: unknown]
}>()

const { t } = useI18n()
const inputType = computed<PrintSampleInputType>(() => props.field.kind === 'image'
  || props.field.kind === 'barcode'
  || props.field.kind === 'qrcode'
  ? 'text'
  : inferPrintSampleInputType(props.field.inputType, props.value))
const placeholder = computed(() => props.field.placeholder
  || t('printing.print_templates.sample_field_placeholder', { label: props.field.label }))
const stringValue = computed(() => props.value === null || props.value === undefined
  ? ''
  : String(props.value))
const numberValue = computed(() => typeof props.value === 'number'
  ? props.value
  : null)
const booleanValue = computed(() => props.value === true)
/** 样值以文本存，日期选择收发时间戳：解析不出来就当未填 */
const dateValue = computed(() => {
  const parsed = stringValue.value
    ? new Date(stringValue.value).getTime()
    : Number.NaN
  return Number.isNaN(parsed)
    ? null
    : parsed
})

/**
 * 发布文本值；不自动转换数字，避免条码、二维码和前导零编码被破坏
 * @param value 输入框的新值
 * @returns 无返回值
 */
function updateText(value: string): void {
  emit('update:value', value)
}

/**
 * 发布日期格式化字符串，清空时使用空字符串，打印出来是空白
 * @param value DatePicker 格式化值
 * @returns 无返回值
 */
function updateDate(value: null | number | [number, number]): void {
  // 清空时交空串；日期区间这里用不到，同样当没填
  if (value == null || Array.isArray(value)) {
    emit('update:value', '')
    return
  }
  // 按本地时间拼成文本，只有日期时间类型才带时分秒
  const date = new Date(value)
  const pad = (part: number) => String(part).padStart(2, '0')
  const day = `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
  emit('update:value', inputType.value === 'datetime'
    ? `${day} ${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}`
    : day)
}
</script>

<template>
  <XhSwitch
    v-if="inputType === 'boolean'"
    :checked="booleanValue"
    :aria-label="field.label"
    @update:checked="emit('update:value', $event)"
  />
  <XNumberInput
    v-else-if="inputType === 'number'"
    :value="numberValue"
    :placeholder="placeholder"
    class="w-full"
    @update:value="emit('update:value', $event)"
  />
  <XDatePicker
    v-else-if="inputType === 'date' || inputType === 'datetime'"
    :value="dateValue"
    :show-time="inputType === 'datetime'"
    :aria-label="field.label"
    class="w-full"
    clearable
    @update:value="updateDate"
  />
  <XInput
    v-else
    :value="stringValue"
    :type="inputType === 'textarea' ? 'textarea' : 'text'"
    :autosize="inputType === 'textarea' ? { minRows: 2, maxRows: 5 } : false"
    :placeholder="placeholder"
    clearable
    @update:value="updateText"
  />
</template>
