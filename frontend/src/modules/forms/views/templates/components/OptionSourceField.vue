<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ResponseOf } from '~/contracts'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { XCombobox } from '~/components'

/**
 * 表单设计器属性面板里的「选项来源」：从能用的来源里选一个，清空即改回自己写选项
 *
 * 字典多的时候靠搜索找，名称与编码都能搜；模板里原来写的来源已经没有了，照样显示出来并说明，不悄悄清掉
 */
defineOptions({ name: 'OptionSourceField' })

const props = defineProps<{
  /** 模板里现在写的来源名 */
  value?: string
  /** 能用的来源；还没取回时为 null */
  sources: ResponseOf<'form-templates.list-option-sources'>['items'] | null
  /** 属性面板这一行的名称，作输入框的可访问名 */
  label?: string
  readonly?: boolean
}>()

const emit = defineEmits<{
  /** 换了来源；清空时为 undefined */
  'update:value': [value: string | undefined]
}>()

const { t } = useI18n()

/** 成组的来源（字典）名称可能相同，第二行写上组名与编码 */
const options = computed(() => (props.sources ?? []).map(({ source, name, group }) => ({
  value: source,
  label: name,
  ...(group
    ? { description: `${group} · ${source.slice(source.indexOf(':') + 1)}` }
    : {}),
})))

/** 来源取回来了，模板里写的却不在里面 */
const missing = computed(() => Boolean(props.value) && props.sources !== null && !props.sources.some(({ source }) => source === props.value))

/** 单选，收上来的是来源名，清空是 null */
function onChange(value: unknown): void {
  emit('update:value', typeof value === 'string' && value !== ''
    ? value
    : undefined)
}
</script>

<template>
  <div class="option-source-field">
    <XCombobox
      :value="value ?? null"
      :options="options"
      :loading="sources === null"
      :read-only="readonly"
      :invalid="missing || undefined"
      :placeholder="t('forms.templates.option_source_placeholder')"
      :aria-label="label"
      clearable
      @update:value="onChange"
    />
    <p v-if="missing" class="option-source-field__hint" role="status">
      {{ t('forms.templates.option_source_missing') }}
    </p>
  </div>
</template>

<style scoped>
.option-source-field {
  --xh-control-w: 100%;

  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1_5);
}

.option-source-field__hint {
  margin: 0;
  font-size: var(--xh-text-caption-size);
  color: var(--xh-fg-danger);
}
</style>
