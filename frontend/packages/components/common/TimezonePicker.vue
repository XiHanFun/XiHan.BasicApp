<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { TimezoneOption } from '~/composables'
import { XhListboxContent, XhListboxEmpty, XhListboxItem, XhListboxItemIndicator, XhListboxItemText, XhListboxLoading, XhListboxRoot } from '@xihan-ui/vue'
import { computed, nextTick, onMounted, ref, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'
import XInput from './XInput.vue'

/**
 * 时区清单：搜索框加完整目录，放在顶栏「切换时区」的浮层里
 *
 * 打开时把当前时区滚到中间；打字即筛，回车选第一条，向下键进到清单里用方向键挑
 */
defineOptions({ name: 'TimezonePicker' })

const props = defineProps<{
  /** 时区目录 */
  options: TimezoneOption[]
  /** 当前时区 */
  value: string
  /** 目录正在取 */
  loading?: boolean
}>()

const emit = defineEmits<{
  /** 选了一条；点的是当前这条也会发，由调用方收起浮层 */
  select: [timezone: string]
}>()

const { t } = useI18n()
const keyword = ref('')
const listRef = useTemplateRef<InstanceType<typeof XhListboxRoot>>('list')

/** 检索用的文字：不分大小写，时区名里的下划线当空格，搜 new york 找得到 America/New_York */
function searchable(text: string): string {
  return text.toLowerCase().replaceAll('_', ' ')
}

const matched = computed(() => {
  const needle = searchable(keyword.value.trim())
  return needle === ''
    ? props.options
    : props.options.filter(zone => searchable(zone.label).includes(needle))
})
const collection = computed(() => matched.value.map(zone => ({ value: zone.value, label: zone.label })))

/** 清单里那块可滚动的内容 */
function contentEl(): HTMLElement | null {
  const root = listRef.value?.$el as HTMLElement | undefined
  return root?.querySelector<HTMLElement>('[role="listbox"]') ?? null
}

/**
 * 把当前时区滚到清单中间；只动清单自己的滚动条，不带着页面滚
 * 距离取 offsetTop：浮层正在播进场的缩放，按屏幕坐标量会偏
 */
async function revealCurrent() {
  await nextTick()
  const content = contentEl()
  const item = content?.querySelector<HTMLElement>('[role="option"][aria-selected="true"]')
  if (!content || !item) {
    return
  }
  const top = item.offsetParent === content
    ? item.offsetTop
    : item.offsetTop - content.offsetTop
  content.scrollTop = top - (content.clientHeight - item.offsetHeight) / 2
}

/** 单选列表收上来的是数组；取消选中（再点当前这条）收上来是空的，不当作选择 */
function onSelect(next: unknown) {
  const [timezone] = Array.isArray(next)
    ? next
    : []
  if (typeof timezone === 'string') {
    emit('select', timezone)
  }
}

/** 搜索框里回车：选第一条匹配的；没打字时不选，免得误换成目录里的头一个时区 */
function pickFirst() {
  const first = matched.value[0]
  if (keyword.value.trim() !== '' && first) {
    emit('select', first.value)
  }
}

/** 搜索框里按向下键：焦点进清单，由组件库落到选中的那条，没有就落到第一条 */
function enterList() {
  contentEl()?.focus()
}

onMounted(revealCurrent)
// 打开时目录还在取：取到了再滚一次
watch(() => props.options, revealCurrent)
</script>

<template>
  <div class="timezone-picker">
    <!-- 回车要拦下缺省动作：选完浮层收起、焦点回到触发器，同一次回车会把它再点开 -->
    <XInput
      v-model:value="keyword"
      clearable
      :placeholder="t('header.timezone.search')"
      :aria-label="t('header.timezone.search')"
      @enter="pickFirst"
      @keydown.enter.prevent
      @keydown.down.prevent="enterList"
    >
      <template #prefix>
        <Icon icon="lucide:search" width="14" height="14" class="text-muted-foreground" />
      </template>
    </XInput>
    <XhListboxRoot
      ref="list"
      class="timezone-picker__list"
      size="sm"
      :value="[value]"
      :collection="collection"
      :loading="loading"
      :aria-label="t('header.timezone.label')"
      @update:value="onSelect"
    >
      <XhListboxContent>
        <XhListboxItem
          v-for="zone in matched"
          :key="zone.value"
          :value="zone.value"
          @click="zone.value === value && emit('select', zone.value)"
        >
          <XhListboxItemText>{{ zone.label }}</XhListboxItemText>
          <XhListboxItemIndicator />
        </XhListboxItem>
      </XhListboxContent>
      <XhListboxEmpty>{{ t('common.no_result') }}</XhListboxEmpty>
      <XhListboxLoading>{{ t('common.loading') }}</XhListboxLoading>
    </XhListboxRoot>
  </div>
</template>

<style scoped>
/* 搜索框留在原处，只有清单滚；窗口矮时先压清单的高度 */
.timezone-picker {
  display: flex;
  flex: 1 1 auto;
  flex-direction: column;
  gap: var(--xh-space-2);
  min-block-size: 0;
}

/* 浮层已经有面与描边，清单不再画框 */
.timezone-picker__list {
  --xh-listbox-content-border: transparent;
  --xh-listbox-content-bg: transparent;
  --xh-listbox-content-px: var(--xh-space-0);
  --xh-listbox-content-max-h: var(--xh-viewport-h-lg);
  flex: 1 1 auto;
  min-block-size: 0;
}
</style>
