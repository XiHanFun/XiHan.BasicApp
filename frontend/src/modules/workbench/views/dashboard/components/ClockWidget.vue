<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useAppStore } from '~/stores'
import { formatDateTime } from '~/utils'
import WidgetCard from './WidgetCard.vue'

/**
 * 时钟小组件：当前时刻、日期与问候语，按应用语言与应用时区显示
 */
defineOptions({ name: 'ClockWidget' })

const { t } = useI18n()
const appStore = useAppStore()
const now = ref(new Date())
let timer: number | undefined

// 每秒走一次，从看板上拿掉时停表
onMounted(() => {
  timer = window.setInterval(() => (now.value = new Date()), 1000)
})
onUnmounted(() => {
  if (timer)
    window.clearInterval(timer)
})

// 时间与日期都跟随应用语言；时刻与问候按应用时区，与界面上其他时间一致
const time = computed(() => now.value.toLocaleTimeString(appStore.locale, { hour12: false, timeZone: appStore.appTimezone }))
const date = computed(() =>
  now.value.toLocaleDateString(appStore.locale, {
    year: 'numeric',
    month: 'long',
    day: 'numeric',
    weekday: 'long',
    timeZone: appStore.appTimezone,
  }),
)
const greeting = computed(() => {
  const h = Number(formatDateTime(now.value, appStore.appTimezone, 'H'))
  if (h < 11)
    return t('workbench.widgets.greeting_morning')
  if (h < 13)
    return t('workbench.widgets.greeting_noon')
  if (h < 18)
    return t('workbench.widgets.greeting_afternoon')
  return t('workbench.widgets.greeting_evening')
})
</script>

<template>
  <WidgetCard icon="lucide:clock" :title="t('workbench.widgets.clock.title')">
    <div class="flex h-full flex-col items-center justify-center gap-1 text-center">
      <!-- 字号随小组件宽度流式缩放（cqi = 容器内宽 1%）：窄栅格下不再溢出出现横向滚动条 -->
      <div class="font-mono text-[length:clamp(1.25rem,18cqi,2.25rem)] font-bold leading-tight tabular-nums text-foreground">
        {{ time }}
      </div>
      <div class="text-sm text-muted-foreground">
        {{ date }}
      </div>
      <div class="mt-1 text-sm font-medium text-[hsl(var(--primary))]">
        {{ greeting }}
      </div>
    </div>
  </WidgetCard>
</template>
