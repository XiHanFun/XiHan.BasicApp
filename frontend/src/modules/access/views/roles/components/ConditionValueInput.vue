<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ConditionOperator, ConditionValueKind } from '../permission-condition'
import { computed, useTemplateRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { XInput } from '~/components'
import { useControlAttrs } from '~/components/common/control-attrs'
import { conditionValueShape, fitsConditionControl, joinConditionRange, splitConditionRange } from '../condition-value'
import ConditionScalarInput from './ConditionScalarInput.vue'

/**
 * 条件值的输入控件，随属性的值种类与运算符换，收发的一律是后端认的文本
 *
 * 单个值用这一种的控件，区间排两个，一串值用文本框；已存的写法控件显示不了时退回文本框显示原文。
 * 对不对由调用方按 conditionValueProblem 报在下方
 */
defineOptions({ name: 'ConditionValueInput', inheritAttrs: false })

const props = withDefaults(defineProps<{
  /** 属性的值种类；还没选属性时不传，按文本填 */
  kind?: ConditionValueKind
  operator: ConditionOperator
  /** 写法提示，只有文本框显示 */
  placeholder?: string
  /** 不写时随外层 Field 走 */
  invalid?: boolean
}>(), {
  kind: undefined,
  placeholder: undefined,
  invalid: undefined,
})

const emit = defineEmits<{
  /** 焦点离开整个控件；在区间两端之间切换、去控件自己的浮层里选都不算 */
  leave: []
}>()

const value = defineModel<string>('value', { required: true })

const { t } = useI18n()
const { attrs, controlAttrs } = useControlAttrs()
const rootRef = useTemplateRef<HTMLElement>('root')

/** 区间的两端；不是区间或拆不成两端为 null */
const range = computed(() => (props.kind && conditionValueShape(props.operator) === 'range'
  ? splitConditionRange(value.value)
  : null))

/** 用哪一种摆法：区间两端、单个值的控件，或一个文本框 */
const layout = computed(() => {
  const { kind } = props
  if (!kind)
    return 'text'
  if (range.value) {
    return range.value.every(end => fitsConditionControl(kind, end))
      ? 'range'
      : 'text'
  }
  return conditionValueShape(props.operator) === 'scalar' && fitsConditionControl(kind, value.value.trim())
    ? 'scalar'
    : 'text'
})

/** 区间那一组的接线：出错状态落在两端的控件上，组本身接不了焦点 */
const groupAttrs = computed(() => Object.fromEntries(Object.entries(controlAttrs.value)
  .filter(([key]) => key !== 'aria-invalid' && key !== 'aria-required')))

/** 焦点还在控件里，或正去它自己打开的浮层，都不算离开 */
function onFocusout(event: FocusEvent) {
  const root = rootRef.value
  if (!root || root.contains(event.relatedTarget as Node | null) || root.querySelector('[aria-expanded="true"]'))
    return
  emit('leave')
}
</script>

<template>
  <div ref="root" class="condition-value" :class="attrs.class" @focusout="onFocusout">
    <div v-if="layout === 'range' && kind && range" v-bind="groupAttrs" role="group" class="condition-value__range">
      <ConditionScalarInput
        :kind="kind"
        :value="range[0]"
        :invalid="invalid"
        compact
        :aria-label="t('access.conditions.range_from')"
        :aria-invalid="controlAttrs['aria-invalid']"
        @update:value="next => (value = joinConditionRange(next, range![1]))"
      />
      <span aria-hidden="true">~</span>
      <ConditionScalarInput
        :kind="kind"
        :value="range[1]"
        :invalid="invalid"
        compact
        :aria-label="t('access.conditions.range_to')"
        :aria-invalid="controlAttrs['aria-invalid']"
        @update:value="next => (value = joinConditionRange(range![0], next))"
      />
    </div>
    <ConditionScalarInput
      v-else-if="layout === 'scalar' && kind"
      v-bind="controlAttrs"
      v-model:value="value"
      :kind="kind"
      :invalid="invalid"
      :placeholder="placeholder"
    />
    <XInput v-else v-bind="controlAttrs" v-model:value="value" :invalid="invalid" :placeholder="placeholder" clearable />
  </div>
</template>

<style scoped>
.condition-value {
  inline-size: 100%;
  min-inline-size: 0;
}

/* 放不下两个控件时折成两行 */
.condition-value__range {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-1) var(--xh-space-2);
  align-items: center;
}

.condition-value__range > :not(span) {
  flex: 1 1 8em;
  min-inline-size: 0;
}
</style>
