<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { Placement, Size } from '@xihan-ui/core'
import { XhPopoverContent, XhPopoverPositioner, XhPopoverRoot, XhPopoverTitle, XhPopoverTrigger } from '@xihan-ui/vue'
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { toast, useTimezoneOptions } from '~/composables'
import { useAppStore } from '~/stores'
import TimezonePicker from './TimezonePicker.vue'
import XCombobox from './XCombobox.vue'

/**
 * 时区切换组件（统一封装：选项 + 切换逻辑）
 *
 * - variant=select：行内可搜索下拉（个人中心）。四百多条目录必须能筛，故用 combobox 而非 select；
 *   输入框文字、本地筛选、空态与加载态都交给 XCombobox
 * - variant=dropdown：触发器 + 浮层（顶栏），触发器经默认插槽传入；浮层里是同一份完整目录，带搜索框
 * 选项取自 useTimezoneOptions 的共享目录（顶栏 / 个人中心 / 编号规则同一份），不在此另行硬编码
 * - apply=true：即时切换应用时区（appStore.appTimezone：界面上的时间随之按该时区显示）并提示；否则受控，仅 emit（如编号规则的时区字段）
 */
defineOptions({ name: 'TimezoneSwitcher' })

const props = withDefaults(defineProps<{
  /** 展示形态 */
  variant?: 'select' | 'dropdown'
  /** 受控值（v-model）；apply 为 true 时忽略，读写应用时区 */
  value?: string
  /** 为 true 时即时切换应用时区；否则受控仅 emit */
  apply?: boolean
  /** 下拉框尺寸 */
  size?: Size
  /** 下拉框宽度（数字按 px 处理） */
  selectWidth?: number | string
  /** 浮层弹出位置 */
  placement?: Placement
  /** 禁用（仅 select 形态）；不写时随外层 Field / Form 走 */
  disabled?: boolean
}>(), {
  variant: 'select',
  apply: false,
  size: 'md',
  disabled: undefined,
})

const emit = defineEmits<{
  'update:value': [string]
  'change': [string]
}>()

const appStore = useAppStore()
const { t } = useI18n()

const { loading, ensureLoaded, withCurrent } = useTimezoneOptions()

onMounted(() => {
  void ensureLoaded()
})

/** 当前选中：apply 取应用时区，否则取受控值（兜底应用时区） */
const current = computed(() => (props.apply
  ? appStore.appTimezone
  : (props.value ?? appStore.appTimezone)))

/** 完整目录；当前值不在目录里时补在最前 */
const zones = computed(() => withCurrent(current.value))
const selectOptions = computed(() => zones.value.map(zone => ({ value: zone.value, label: zone.label })))

/** 顶栏浮层开合 */
const open = ref(false)

/** 读屏名：切换应用时区时与偏好设置那一行同名，作普通字段用时只叫「时区」 */
const label = computed(() => (props.apply
  ? t('preference.general.timezone')
  : t('header.timezone.label')))

const selectStyle = computed(() =>
  props.selectWidth == null
    ? undefined
    : {
        inlineSize: typeof props.selectWidth === 'number'
          ? `${props.selectWidth}px`
          : props.selectWidth,
      })

/** 选中一个时区：apply 时立即切换应用时区，受控时只把值交给调用方 */
function choose(timezone: string) {
  if (props.apply) {
    // 落库并跨端同步；后端只返回 UTC，formatDate 按应用时区显示，切换后已渲染的时间随之重算
    appStore.setAppTimezone(timezone)
    toast.success(t('header.timezone.switch_success', { timezone }))
  }
  else {
    emit('update:value', timezone)
  }
  emit('change', timezone)
}

/** 单选不带清空钮，收上来的恒是字符串；选回当前那条不算切换 */
function onSelect(next: unknown) {
  if (typeof next === 'string' && next !== '' && next !== current.value) {
    choose(next)
  }
}

/** 顶栏浮层里选了一条：收起浮层，换了别的时区才切换 */
function onPick(timezone: string) {
  open.value = false
  onSelect(timezone)
}
</script>

<template>
  <!-- 读屏名放进视觉隐藏的 label 部件：页面上紧挨着的那行「时区」文字并没有关联到输入框 -->
  <XCombobox
    v-if="variant === 'select'"
    :options="selectOptions"
    :value="current || null"
    :loading="loading"
    :disabled="disabled"
    :size="size"
    :style="selectStyle"
    :placeholder="t('header.timezone.search')"
    :aria-label="label"
    @update:value="onSelect"
  />
  <!-- 四百多条只在打开时才渲染，收起后卸掉；下次打开重新定位到当前时区 -->
  <XhPopoverRoot v-else v-model:open="open" :placement="placement" lazy-mount unmount-on-exit>
    <XhPopoverTrigger as-child>
      <slot />
    </XhPopoverTrigger>
    <XhPopoverPositioner>
      <XhPopoverContent class="timezone-panel">
        <XhPopoverTitle class="sr-only">
          {{ label }}
        </XhPopoverTitle>
        <TimezonePicker :options="zones" :value="current" :loading="loading" @select="onPick" />
      </XhPopoverContent>
    </XhPopoverPositioner>
  </XhPopoverRoot>
</template>

<style scoped>
/* 宽度放得下最长的时区名带偏移，窄屏不超出视口；高度上限放宽到清单与搜索框都露出，滚动只在清单里 */
.timezone-panel {
  --xh-popover-max-w: 28rem;
  --xh-popover-max-h: 40rem;
  inline-size: min(28rem, calc(100vw - var(--xh-space-6)));
}
</style>
