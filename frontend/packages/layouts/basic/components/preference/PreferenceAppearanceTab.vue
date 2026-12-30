<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { FontWeight, UiDensity } from '~/constants'
import type { useAppStore } from '~/stores'
import { XhRadioGroupItem, XhRadioGroupItemDescription, XhRadioGroupItemText, XhRadioGroupRoot, XhSwitch } from '@xihan-ui/vue'
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XHelpTip as PrefTip, XColorPicker, XInput, XNumberInput, XSegmented, XSlider } from '~/components'
import { LOADER_CURVES } from '~/components/common/math-curve-loaders'
import PageLoader from '~/components/common/PageLoader.vue'
import { desktopNotificationPermission, onDesktopNotificationPermissionChange, requestDesktopNotificationPermission, toast } from '~/composables'
import { ALL_THEME_COLORS, CHART_PALETTES, DEFAULT_THEME_COLOR, FONT_WEIGHTS, THEME_COLOR_PRESETS, UI_DENSITY_COMFORTABLE, UI_DENSITY_COMPACT } from '~/constants'
import { useTheme } from '~/hooks'
import { Icon } from '~/iconify'

/**
 * 偏好设置的外观页：明暗模式、主题色、圆角、密度、导航、字体、动画、图表配色、交互、效果等
 *
 * 直接改传入的 appStore（抽屉开着时是草稿）；明暗模式例外，经事件交给抽屉切换并播扩散动画
 */
defineOptions({ name: 'PreferenceAppearanceTab' })

const props = defineProps<PreferenceAppearanceTabProps>()
const emit = defineEmits<{
  themeModeChange: [value: 'light' | 'dark' | 'auto', origin?: { clientX: number, clientY: number }]
}>()

const appStore = props.appStore
const { t } = useI18n()
const { isDark } = useTheme()

const isNoSidebar = computed(() => ['top', 'full'].includes(appStore.layoutMode))
const isDualColumn = computed(() => ['side-mixed', 'header-mix'].includes(appStore.layoutMode))

const sidebarDarkDisabled = computed(() => isDark.value || isNoSidebar.value)
const sidebarSubDarkDisabled = computed(
  () => isDark.value || !isDualColumn.value || !appStore.sidebarDark,
)
const headerDarkDisabled = computed(() => isDark.value)

// 侧栏不用深色了，副栏的深色跟着关掉
watch(
  () => appStore.sidebarDark,
  (val) => {
    if (!val)
      appStore.sidebarSubDark = false
  },
)

// ── 桌面通知：打开开关时才向浏览器申请授权（只能在用户手势里问）；这个浏览器没授权时开关显示为关 ──
const desktopPermission = ref(desktopNotificationPermission())
const notifyDesktopOn = computed(() => appStore.notifyDesktop && desktopPermission.value === 'granted')
// 抽屉关上也不卸载：授权在开关之外变了（进入页面后第一下操作时的询问、浏览器的网站设置），开关跟着变
onBeforeUnmount(onDesktopNotificationPermissionChange(() => {
  desktopPermission.value = desktopNotificationPermission()
}))

/** 开关桌面通知：打开时先向浏览器要权限，没给就不打开并提示 */
async function handleNotifyDesktopChange(next: boolean) {
  if (!next) {
    appStore.notifyDesktop = false
    return
  }
  desktopPermission.value = await requestDesktopNotificationPermission()
  if (desktopPermission.value === 'granted') {
    appStore.notifyDesktop = true
  }
  else {
    toast.warning(t('preference.general.notify_desktop_denied'))
  }
}

interface PreferenceAppearanceTabProps {
  appStore: ReturnType<typeof useAppStore>
  themeMode: string
}

const themeModes = [
  { value: 'light', labelKey: 'preference.appearance.mode.light', icon: 'lucide:sun' },
  { value: 'dark', labelKey: 'preference.appearance.mode.dark', icon: 'lucide:moon' },
  { value: 'auto', labelKey: 'preference.appearance.mode.auto', icon: 'lucide:monitor' },
] as const

const themeColorPresets = THEME_COLOR_PRESETS
const allPresetColors = ALL_THEME_COLORS

const localizedModes = computed(() => themeModes.map(m => ({
  ...m,
  label: t(m.labelKey),
})))

/**
 * 切换明暗模式，以被点中卡片的中心为扩散起点
 * change 事件不带坐标，不给起点 useTheme 会从视口中心扩散
 */
function handleModeChange(value: 'light' | 'dark' | 'auto', event: Event) {
  const card = (event.currentTarget as HTMLElement | null)
    ?.closest('.mode-item')
    ?.querySelector('.theme-mode-card')
  // 找不到卡片就不给起点，从视口中心扩散
  if (!card) {
    emit('themeModeChange', value)
    return
  }
  const rect = card.getBoundingClientRect()
  emit('themeModeChange', value, {
    clientX: rect.left + rect.width / 2,
    clientY: rect.top + rect.height / 2,
  })
}

// 界面密度：两档对应 XiHan.UI 的 data-density，控件 28/32/36 与 24/28/32
const densityOptions = computed<Array<{ value: UiDensity, label: string }>>(() => [
  {
    value: UI_DENSITY_COMFORTABLE,
    label: t('preference.appearance.density.comfortable'),
  },
  {
    value: UI_DENSITY_COMPACT,
    label: t('preference.appearance.density.compact'),
  },
])

// 字重：细 / 标准 / 加粗，选中即预览
const fontWeightOptions = computed<Array<{ value: FontWeight, label: string }>>(() => FONT_WEIGHTS.map(value => ({
  value,
  label: t(`preference.appearance.font.weights.${value}`),
})))

// 图表配色：四套方案对应组件库的 data-xh-chart-palette。卡片里的色点取八个分类色槽，色点容器写上
// 自己的方案名，组件库的配色钩子只把这一块换成那套方案，不随当前生效的方案变
const CHART_SWATCHES = [
  'var(--xh-chart-categorical-1)',
  'var(--xh-chart-categorical-2)',
  'var(--xh-chart-categorical-3)',
  'var(--xh-chart-categorical-4)',
  'var(--xh-chart-categorical-5)',
  'var(--xh-chart-categorical-6)',
  'var(--xh-chart-categorical-7)',
  'var(--xh-chart-categorical-8)',
] as const
const chartPaletteItems = computed(() => CHART_PALETTES.map(value => ({
  value,
  label: t(`preference.appearance.chart.palettes.${value}`),
})))

/** 选图表配色，清空或不认识的值不理会 */
function onChartPaletteChange(value: string | null) {
  const palette = CHART_PALETTES.find(item => item === value)
  if (palette)
    appStore.setChartPalette(palette)
}

const transitionItems = computed(() => [
  {
    value: 'scale-up',
    label: t('preference.general.animation.scale_up'),
  },
  {
    value: 'scale-down',
    label: t('preference.general.animation.scale_down'),
  },
  {
    value: 'slide-left',
    label: t('preference.general.animation.slide_left'),
  },
  {
    value: 'slide-right',
    label: t('preference.general.animation.slide_right'),
  },
  {
    value: 'slide-up',
    label: t('preference.general.animation.slide_up'),
  },
  {
    value: 'slide-down',
    label: t('preference.general.animation.slide_down'),
  },
  {
    value: 'skew-slide',
    label: t('preference.general.animation.skew_slide'),
  },
  {
    value: 'fade',
    label: t('preference.general.animation.fade'),
  },
  {
    value: 'zoom-fade',
    label: t('preference.general.animation.zoom_fade'),
  },
  {
    value: 'blur-fade',
    label: t('preference.general.animation.blur_fade'),
  },
  {
    value: 'rotate-fade',
    label: t('preference.general.animation.rotate_fade'),
  },
  {
    value: 'flip-fade',
    label: t('preference.general.animation.flip_fade'),
  },
])

/**
 * 加载动画预览二十来个、每个几十个粒子节点，又排在本页靠下、打开时看不到的位置：
 * 挂载推到抽屉滑入那一帧之后的空闲时段，不和面板的首帧抢主线程。预览格子定了宽高比，
 * 晚到的粒子不推动布局
 */
const loaderPreviewsReady = ref(false)
let idleHandle = 0
onMounted(() => {
  const ready = () => {
    loaderPreviewsReady.value = true
  }
  // 没有空闲回调的浏览器改为延后 200 毫秒
  idleHandle = typeof requestIdleCallback === 'function'
    ? requestIdleCallback(ready, { timeout: 600 })
    : window.setTimeout(ready, 200)
})
// 卸载：预览还没挂就取消排好的空闲任务
onBeforeUnmount(() => {
  if (typeof cancelIdleCallback === 'function') {
    cancelIdleCallback(idleHandle)
  }
  else {
    clearTimeout(idleHandle)
  }
})

// 加载动画列表（名称按 locale 国际化）
const loaderItems = computed(() =>
  LOADER_CURVES.map(curve => ({
    value: curve.id,
    label: t(`preference.general.animation.loaders.${curve.id}`),
  })),
)
</script>

<template>
  <div class="space-y-2">
    <!-- 模式 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.appearance.mode.title') }}
      </div>
      <div role="radiogroup" class="w-full">
        <div class="grid grid-cols-3 gap-2">
          <label v-for="mode in localizedModes" :key="mode.value" class="mode-item">
            <input
              type="radio"
              name="appearance-theme-mode"
              :value="mode.value"
              class="sr-only"
              :checked="props.themeMode === mode.value"
              @change="(e: Event) => handleModeChange(mode.value, e)"
            >
            <div class="theme-mode-card" :class="{ 'is-active': props.themeMode === mode.value }">
              <Icon :icon="mode.icon" />
            </div>
            <span class="mode-label">{{ mode.label }}</span>
          </label>
        </div>
      </div>
    </section>

    <!-- 颜色 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.appearance.color.title') }}
      </div>
      <!-- 默认色、预设色与自定义排成一张 3 列网格，不分色系 -->
      <div class="theme-color-grid">
        <div class="color-item">
          <button
            type="button"
            class="theme-color-card"
            :class="{ 'is-active': appStore.themeColor === DEFAULT_THEME_COLOR }"
            :title="t('preference.appearance.color.default')"
            @click="appStore.setThemeColor(DEFAULT_THEME_COLOR)"
          >
            <div class="theme-color-dot" :style="{ backgroundColor: DEFAULT_THEME_COLOR }" />
          </button>
          <span class="theme-color-label">{{ t('preference.appearance.color.default') }}</span>
        </div>
        <div v-for="item in themeColorPresets" :key="item.color" class="color-item">
          <button
            type="button"
            class="theme-color-card"
            :class="{ 'is-active': appStore.themeColor === item.color }"
            :title="t(item.nameKey)"
            @click="appStore.setThemeColor(item.color)"
          >
            <div class="theme-color-dot" :style="{ backgroundColor: item.color }" />
          </button>
          <span class="theme-color-label">{{ t(item.nameKey) }}</span>
        </div>
        <div class="color-item">
          <div
            class="theme-color-card custom-color-card"
            :class="{ 'is-active': !allPresetColors.includes(appStore.themeColor) }"
          >
            <div class="theme-color-dot custom-dot">
              <Icon icon="lucide:pipette" />
            </div>
            <!-- 透明取色器整张铺在卡片上，点卡片任意处都打开取色面板 -->
            <div class="custom-color-overlay">
              <XColorPicker
                :value="appStore.themeColor"
                @update:value="(value) => appStore.setThemeColor(value)"
              />
            </div>
          </div>
          <span class="theme-color-label">{{ t('preference.appearance.color.custom') }}</span>
        </div>
      </div>
      <div class="pref-row mt-2">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.appearance.color.dynamic') }}</span>
          <PrefTip :content="t('preference.appearance.color.dynamic_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.themeDynamicColor" :aria-label="t('preference.appearance.color.dynamic')" />
      </div>
    </section>

    <!-- 圆角 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.appearance.radius.title') }}
      </div>
      <div class="grid grid-cols-5 gap-1.5">
        <button
          v-for="r in [0, 0.25, 0.5, 0.75, 1]"
          :key="r"
          type="button"
          class="radius-btn"
          :class="{ 'is-active': appStore.uiRadius === r }"
          @click="appStore.setUiRadius(r)"
        >
          {{ r }}
        </button>
      </div>
    </section>

    <!-- 密度 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.appearance.density.title') }}
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.appearance.density.level') }}</span>
          <PrefTip :content="t('preference.appearance.density.tip')" />
        </div>
        <XSegmented
          :value="appStore.uiDensity"
          :options="densityOptions"
          size="sm"
          @update:value="(value) => appStore.setUiDensity(value)"
        />
      </div>
    </section>

    <!-- 导航 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.appearance.navigation.title') }}
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span :class="{ 'text-[hsl(var(--muted-foreground))]': sidebarDarkDisabled }">
            {{ t('preference.appearance.navigation.sidebar_dark') }}
          </span>
          <PrefTip :content="t('preference.appearance.navigation.sidebar_dark_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.sidebarDark" :disabled="sidebarDarkDisabled" :aria-label="t('preference.appearance.navigation.sidebar_dark')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span :class="{ 'text-[hsl(var(--muted-foreground))]': sidebarSubDarkDisabled }">
            {{ t('preference.appearance.navigation.sidebar_sub_dark') }}
          </span>
          <PrefTip :content="t('preference.appearance.navigation.sidebar_sub_dark_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.sidebarSubDark" :disabled="sidebarSubDarkDisabled" :aria-label="t('preference.appearance.navigation.sidebar_sub_dark')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span :class="{ 'text-[hsl(var(--muted-foreground))]': headerDarkDisabled }">
            {{ t('preference.appearance.navigation.header_dark') }}
          </span>
          <PrefTip :content="t('preference.appearance.navigation.header_dark_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.headerDark" :disabled="headerDarkDisabled" :aria-label="t('preference.appearance.navigation.header_dark')" />
      </div>
    </section>

    <!-- 字体 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.appearance.font.title') }}
      </div>
      <div class="pref-row">
        <span>{{ t('preference.appearance.font.size') }}</span>
        <div class="flex gap-1.5 items-center">
          <XNumberInput
            :value="appStore.fontSize"
            :min="12"
            :max="20"
            :step="1"
            size="sm"
            class="pref-num pref-num--center w-37"
            :aria-label="t('preference.appearance.font.size')"
            @update:value="(value) => value !== null && appStore.setFontSize(value)"
          />
          <span class="unit-label">px</span>
        </div>
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.appearance.font.weight') }}</span>
          <PrefTip :content="t('preference.appearance.font.weight_tip')" />
        </div>
        <XSegmented
          :value="appStore.fontWeight"
          :options="fontWeightOptions"
          size="sm"
          @update:value="(value) => appStore.setFontWeight(value)"
        />
      </div>
    </section>

    <!-- 动画 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.general.animation.title') }}
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.animation.transition_progress') }}</span>
          <PrefTip :content="t('preference.general.animation.transition_progress_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.transitionProgress" :aria-label="t('preference.general.animation.transition_progress')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.animation.transition_loading') }}</span>
          <PrefTip :content="t('preference.general.animation.transition_loading_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.transitionLoading" :aria-label="t('preference.general.animation.transition_loading')" />
      </div>
      <div
        class="transition-grid"
        :class="{ 'pointer-events-none opacity-40': !appStore.transitionLoading }"
      >
        <div
          v-for="item in loaderItems"
          :key="item.value"
          class="transition-item"
          :class="{ 'is-active': appStore.loadingName === item.value }"
          @click="appStore.transitionLoading && (appStore.loadingName = item.value)"
        >
          <div class="transition-preview">
            <PageLoader v-if="loaderPreviewsReady" :name="item.value" :size="40" preview />
          </div>
          <span class="item-label" :title="item.label">{{ item.label }}</span>
        </div>
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.animation.theme_animation') }}</span>
          <PrefTip :content="t('preference.general.animation.theme_animation_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.themeAnimationEnabled" :aria-label="t('preference.general.animation.theme_animation')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.animation.transition_enable') }}</span>
          <PrefTip :content="t('preference.general.animation.transition_enable_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.transitionEnable" :aria-label="t('preference.general.animation.transition_enable')" />
      </div>
      <div
        class="transition-grid"
        :class="{ 'pointer-events-none opacity-40': !appStore.transitionEnable }"
      >
        <div
          v-for="item in transitionItems"
          :key="item.value"
          class="transition-item"
          :class="{ 'is-active': appStore.transitionName === item.value }"
          @click="appStore.transitionEnable && (appStore.transitionName = item.value)"
        >
          <div class="transition-preview">
            <div class="preview-block" :class="`anim-${item.value}`" />
          </div>
          <span class="item-label">{{ item.label }}</span>
        </div>
      </div>
    </section>

    <!-- 图表 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.appearance.chart.title') }}
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.appearance.chart.palette') }}</span>
          <PrefTip :content="t('preference.appearance.chart.palette_tip')" />
        </div>
      </div>
      <XhRadioGroupRoot
        :value="appStore.chartPalette"
        variant="card"
        orientation="horizontal"
        size="sm"
        :aria-label="t('preference.appearance.chart.palette')"
        @update:value="onChartPaletteChange"
      >
        <XhRadioGroupItem v-for="item in chartPaletteItems" :key="item.value" :value="item.value">
          <XhRadioGroupItemText>{{ item.label }}</XhRadioGroupItemText>
          <XhRadioGroupItemDescription>
            <span class="chart-swatches" :data-xh-chart-palette="item.value" aria-hidden="true">
              <span v-for="color in CHART_SWATCHES" :key="color" class="chart-swatch" :style="{ backgroundColor: color }" />
            </span>
          </XhRadioGroupItemDescription>
        </XhRadioGroupItem>
      </XhRadioGroupRoot>
      <div class="pref-row mt-2">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.appearance.chart.animate_in_view') }}</span>
          <PrefTip :content="t('preference.appearance.chart.animate_in_view_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.chartAnimateInView" :aria-label="t('preference.appearance.chart.animate_in_view')" />
      </div>
    </section>

    <!-- 交互 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.appearance.interaction.title') }}
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.dynamic_island') }}</span>
          <PrefTip :content="t('preference.general.dynamic_island_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.widgetDynamicIsland" :aria-label="t('preference.general.dynamic_island')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.notify_sound') }}</span>
          <PrefTip :content="t('preference.general.notify_sound_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.notifySound" :aria-label="t('preference.general.notify_sound')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.notify_desktop') }}</span>
          <PrefTip :content="t('preference.general.notify_desktop_tip')" />
        </div>
        <XhSwitch
          :checked="notifyDesktopOn"
          :disabled="desktopPermission === 'unsupported'"
          :aria-label="t('preference.general.notify_desktop')"
          @update:checked="handleNotifyDesktopChange"
        />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.table_row_peek') }}</span>
          <PrefTip :content="t('preference.general.table_row_peek_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.tableRowPeek" :aria-label="t('preference.general.table_row_peek')" />
      </div>
    </section>

    <!-- 效果 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.appearance.effects.title') }}
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.frosted_glass') }}</span>
          <PrefTip :content="t('preference.general.frosted_glass_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.frostedGlassEnabled" :aria-label="t('preference.general.frosted_glass')" />
      </div>
      <div v-if="appStore.frostedGlassEnabled" class="pref-row">
        <span>{{ t('preference.general.frosted_glass_intensity') }}</span>
        <XSlider
          v-model:value="appStore.frostedGlassIntensity"
          :min="1"
          :max="100"
          :step="1"
          show-value
          :aria-label="t('preference.general.frosted_glass_intensity')"
          class="w-43"
        />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.watermark') }}</span>
          <PrefTip :content="t('preference.general.watermark_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.watermarkEnabled" :aria-label="t('preference.general.watermark')" />
      </div>
      <div v-if="appStore.watermarkEnabled" class="mb-2 pref-row">
        <span>{{ t('preference.general.watermark_content') }}</span>
        <XInput
          v-model:value="appStore.watermarkText"
          size="sm"
          class="w-43"
          :placeholder="t('preference.general.watermark_text')"
          :aria-label="t('preference.general.watermark_content')"
        />
      </div>
    </section>

    <!-- 其它 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.appearance.other.title') }}
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.appearance.other.color_weakness') }}</span>
          <PrefTip :content="t('preference.appearance.other.color_weakness_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.colorWeaknessEnabled" :aria-label="t('preference.appearance.other.color_weakness')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.appearance.other.grayscale') }}</span>
          <PrefTip :content="t('preference.appearance.other.grayscale_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.grayscaleEnabled" :aria-label="t('preference.appearance.other.grayscale')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.appearance.other.high_contrast') }}</span>
          <PrefTip :content="t('preference.appearance.other.high_contrast_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.highContrastEnabled" :aria-label="t('preference.appearance.other.high_contrast')" />
      </div>
    </section>
  </div>
</template>

<style scoped>
/* 模式选项外层容器 */
.mode-item {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-1);
  cursor: pointer;
}

/* 主题模式卡片（仅图标，无文字） */
.theme-mode-card {
  display: flex;
  align-items: center;
  justify-content: center;
  padding: var(--xh-space-2_5) var(--xh-space-1_5);
  width: 100%;
  border: 1.5px solid var(--xh-border-default);
  border-radius: var(--xh-shape-control);
  background: var(--xh-bg-surface);
  color: var(--xh-fg-muted);
  transition:
    background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    box-shadow var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.mode-item:hover .theme-mode-card {
  border-color: color-mix(in srgb, var(--xh-fg-brand) 50%, transparent);
  color: var(--xh-fg-default);
  background: var(--xh-bg-subtle-hover);
}

.theme-mode-card.is-active {
  border-color: var(--xh-fg-brand);
  color: var(--xh-fg-brand);
  background: color-mix(in srgb, var(--xh-fg-brand) 8%, transparent);
  box-shadow: 0 0 0 2px color-mix(in srgb, var(--xh-fg-brand) 20%, transparent);
}

/* 模式文字标签 */
.mode-label {
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-muted);
  text-align: center;
  line-height: 1.2;
  transition: color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.mode-item:hover .mode-label {
  color: var(--xh-fg-default);
}

/* 一行三个色块 */
.theme-color-grid {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: var(--xh-space-1_5);
}

/* 每个色块 + 标签的包裹层 */
.color-item {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-1);
}

/* 内置主题颜色卡片 */
.theme-color-card {
  display: flex;
  align-items: stretch;
  justify-content: center;
  padding: 0;
  width: 100%;
  min-height: 42px;
  overflow: hidden;
  border: 1.5px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background: var(--xh-bg-surface);
  cursor: pointer;
  transition:
    border-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    box-shadow var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    outline-offset var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.theme-color-card:hover {
  border-color: color-mix(in srgb, var(--xh-fg-brand) 55%, transparent);
}

.theme-color-card.is-active {
  border-color: var(--xh-fg-brand);
  box-shadow: 0 0 0 2px color-mix(in srgb, var(--xh-fg-brand) 22%, transparent);
}

/* 键盘聚焦给与组件库同一道环：2px 画在卡片盒内。自定义卡片上的取色器是透明铺满的一层，
   它自己的环看不见，环改画在卡片上 */
.theme-color-card:focus-visible,
.custom-color-card:has(:focus-visible) {
  outline: var(--xh-ring-width) solid var(--xh-ring-focus);
  outline-offset: var(--xh-ring-offset);
}

/* 色块铺满卡片、颜色就是候选的主题色，环压在上面可能同色：与组件库的实心面同一套，环内侧衬一道底色间隔线
   线画在色块上（卡片自己的投影被色块盖住），从卡片描边以内铺一个环宽，露在环内侧的那一截就是间隔线 */
.theme-color-card:focus-visible .theme-color-dot:not(.custom-dot) {
  box-shadow: inset 0 0 0 var(--xh-ring-width) var(--xh-ring-gap);
}

/* 色块充满整个卡片 */
.theme-color-dot {
  width: 100%;
  min-height: 42px;
  flex-shrink: 0;
  position: relative;
}

/* 粗粒底层：低频 fractalNoise + overlay，模拟大颗粒涂料 */
.theme-color-dot:not(.custom-dot)::before {
  content: '';
  position: absolute;
  inset: 0;
  background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg'%3E%3Cfilter id='c'%3E%3CfeTurbulence type='fractalNoise' baseFrequency='0.38' numOctaves='3' stitchTiles='stitch'/%3E%3C/filter%3E%3Crect width='100%25' height='100%25' filter='url(%23c)'/%3E%3C/svg%3E");
  background-size: 120px 120px;
  mix-blend-mode: overlay;
  opacity: 0.55;
  pointer-events: none;
}

/* 细粒表层：高频 turbulence + soft-light，叠加细腻砂砾感 */
.theme-color-dot:not(.custom-dot)::after {
  content: '';
  position: absolute;
  inset: 0;
  background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg'%3E%3Cfilter id='f'%3E%3CfeTurbulence type='turbulence' baseFrequency='0.85' numOctaves='6' stitchTiles='stitch'/%3E%3C/filter%3E%3Crect width='100%25' height='100%25' filter='url(%23f)'/%3E%3C/svg%3E");
  background-size: 72px 72px;
  mix-blend-mode: soft-light;
  opacity: 0.62;
  pointer-events: none;
}

/* 取色器占位 */
.custom-dot {
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--xh-bg-subtle);
  color: var(--xh-fg-muted);
}

.theme-color-label {
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-muted);
  line-height: 1;
  white-space: nowrap;
}

/* 自定义卡片：relative 以便遮罩定位；虚线边框区分"非预设" */
.custom-color-card {
  position: relative;
  border-style: dashed;
}

/* 透明触发层：绝对覆盖整卡，点击即弹出取色器 */
.custom-color-overlay {
  position: absolute;
  inset: 0;
  z-index: 1;
  opacity: 0;
  cursor: pointer;
}

/* 取色器根、视觉盒与触发钮逐层充满整层，确保任意位置点击都能弹出取色器 */
.custom-color-overlay :deep([data-scope='color-picker'][data-part='root']),
.custom-color-overlay :deep([data-scope='color-picker'][data-part='control']),
.custom-color-overlay :deep([data-scope='color-picker'][data-part='trigger']) {
  width: 100%;
  height: 100%;
}

/* 圆角按钮 */
.radius-btn {
  padding: var(--xh-space-1_5) var(--xh-space-1);
  border: 1.5px solid var(--xh-border-default);
  border-radius: var(--xh-shape-control);
  background: var(--xh-bg-surface);
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-xs);
  cursor: pointer;
  transition:
    background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
  text-align: center;
}

.radius-btn:hover {
  border-color: color-mix(in srgb, var(--xh-fg-brand) 50%, transparent);
  color: var(--xh-fg-default);
}

.radius-btn.is-active {
  border-color: var(--xh-fg-brand);
  background: color-mix(in srgb, var(--xh-fg-brand) 10%, transparent);
  color: var(--xh-fg-brand);
  font-weight: var(--xh-font-weight-semibold);
}

/* 图表配色卡片的说明行：一排色点，取这张卡片所写方案的八个分类色槽 */
.chart-swatches {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-1);
  padding-block-start: var(--xh-space-1);
}

.chart-swatch {
  inline-size: var(--xh-space-3);
  block-size: var(--xh-space-3);
  border-radius: var(--xh-shape-circle);
  /* 这一排展示的就是颜色本身，强制色模式下也保留 */
  forced-color-adjust: none;
}

/* 过渡动画预览选择器 */
.transition-grid {
  display: grid;
  /* minmax(0,1fr) 允许列收缩，避免长标签（如加载动画英文名）撑破栅格导致横向溢出 */
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: var(--xh-space-2);
  margin-top: 4px;
}

.transition-item {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-1);
  cursor: pointer;
}

.transition-preview {
  width: 100%;
  aspect-ratio: 4 / 3;
  border-radius: var(--xh-shape-control);
  border: 2px solid var(--xh-border-default);
  background: var(--xh-bg-subtle);
  /* clip-path 只在视觉上裁，元素照样算进祖先的可滚动区：预览块滑到 115% 时看不见，
     却把抽屉撑出一条横向滚动条。overflow: clip 才真正把它移出滚动区，
     clip-margin 与 clip-path 的 -7px 外扩对齐，观感不变 */
  overflow: clip;
  overflow-clip-margin: 7px;
  clip-path: inset(-7px round calc(var(--radius) + 5px));
  position: relative;
  /* 居中容器内的加载器（绝对定位的 .preview-block 不受影响） */
  display: grid;
  place-items: center;
  transition: border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.transition-item.is-active .transition-preview {
  border-color: var(--xh-fg-brand);
}

.item-label {
  font-size: var(--xh-font-size-xs);
  line-height: 1.3;
  color: var(--xh-fg-muted);
  text-align: center;
  /* 长名换行并最多 2 行截断，保证卡片宽度统一、不溢出 */
  display: -webkit-box;
  overflow: hidden;
  word-break: break-word;
  -webkit-box-orient: vertical;
  -webkit-line-clamp: 2;
}

.transition-item.is-active .item-label {
  color: var(--xh-fg-brand);
  font-weight: var(--xh-font-weight-medium);
}

.preview-block {
  position: absolute;
  inset: 5px;
  border-radius: var(--xh-shape-inset);
  background: color-mix(in srgb, var(--xh-fg-brand) 72%, transparent);
}

/* 下面是过渡选项的预览循环：一次循环里含进场、停留、退场三段，时长按预览节奏写，
   不取组件库的单段过渡档；曲线取组件库的语义令牌 */
@keyframes anim-fade {
  0%,
  100% {
    opacity: 0;
  }
  35%,
  65% {
    opacity: 1;
  }
}
.anim-fade {
  animation: anim-fade 2s var(--xh-motion-ease-sweep) infinite;
}

@keyframes anim-slide-left {
  0% {
    transform: translateX(115%);
    opacity: 0;
  }
  25% {
    opacity: 1;
  }
  75% {
    opacity: 1;
  }
  100% {
    transform: translateX(-115%);
    opacity: 0;
  }
}
.anim-slide-left {
  animation: anim-slide-left 2.2s var(--xh-motion-ease-sweep) infinite;
}

@keyframes anim-slide-up {
  0% {
    transform: translateY(115%);
    opacity: 0;
  }
  25% {
    opacity: 1;
  }
  75% {
    opacity: 1;
  }
  100% {
    transform: translateY(-115%);
    opacity: 0;
  }
}
.anim-slide-up {
  animation: anim-slide-up 2.2s var(--xh-motion-ease-sweep) infinite;
}

@keyframes anim-slide-down {
  0% {
    transform: translateY(-115%);
    opacity: 0;
  }
  25% {
    opacity: 1;
  }
  75% {
    opacity: 1;
  }
  100% {
    transform: translateY(115%);
    opacity: 0;
  }
}
.anim-slide-down {
  animation: anim-slide-down 2.2s var(--xh-motion-ease-sweep) infinite;
}

@keyframes anim-slide-right {
  0% {
    transform: translateX(-115%);
    opacity: 0;
  }
  25% {
    opacity: 1;
  }
  75% {
    opacity: 1;
  }
  100% {
    transform: translateX(115%);
    opacity: 0;
  }
}
.anim-slide-right {
  animation: anim-slide-right 2.2s var(--xh-motion-ease-sweep) infinite;
}

@keyframes anim-zoom-fade {
  0%,
  100% {
    transform: scale(0.86);
    opacity: 0;
  }
  35%,
  65% {
    transform: scale(1);
    opacity: 1;
  }
}
.anim-zoom-fade {
  animation: anim-zoom-fade 2s var(--xh-motion-ease-enter-strong) infinite;
}

@keyframes anim-flip-fade {
  0%,
  100% {
    transform: perspective(300px) rotateY(-22deg) scale(0.95);
    opacity: 0;
  }
  35%,
  65% {
    transform: perspective(300px) rotateY(0deg) scale(1);
    opacity: 1;
  }
}
.anim-flip-fade {
  transform-origin: center;
  animation: anim-flip-fade 2.1s var(--xh-motion-ease-sweep) infinite;
}

@keyframes anim-scale-up {
  0%,
  100% {
    transform: scale(0.8);
    opacity: 0;
  }
  35%,
  65% {
    transform: scale(1);
    opacity: 1;
  }
}
.anim-scale-up {
  animation: anim-scale-up 2s var(--xh-motion-ease-sweep) infinite;
}

@keyframes anim-scale-down {
  0%,
  100% {
    transform: scale(1.18);
    opacity: 0;
  }
  35%,
  65% {
    transform: scale(1);
    opacity: 1;
  }
}
.anim-scale-down {
  animation: anim-scale-down 2.1s var(--xh-motion-ease-sweep) infinite;
}

@keyframes anim-blur-fade {
  0%,
  100% {
    filter: blur(5px);
    opacity: 0;
  }
  35%,
  65% {
    filter: blur(0);
    opacity: 1;
  }
}
.anim-blur-fade {
  animation: anim-blur-fade 2s var(--xh-motion-ease-sweep) infinite;
}

@keyframes anim-rotate-fade {
  0%,
  100% {
    transform: rotate(-10deg) scale(0.92);
    opacity: 0;
  }
  35%,
  65% {
    transform: rotate(0deg) scale(1);
    opacity: 1;
  }
}
.anim-rotate-fade {
  transform-origin: center;
  animation: anim-rotate-fade 2s var(--xh-motion-ease-sweep) infinite;
}

@keyframes anim-skew-slide {
  0% {
    transform: translateX(115%) skewX(-12deg);
    opacity: 0;
  }
  25% {
    opacity: 1;
  }
  75% {
    opacity: 1;
  }
  100% {
    transform: translateX(-115%) skewX(12deg);
    opacity: 0;
  }
}
.anim-skew-slide {
  animation: anim-skew-slide 2.2s var(--xh-motion-ease-sweep) infinite;
}

/* 数字输入框里的文字对齐：减钮在前、加钮在后，数字居中夹在两钮之间；input 由组件库渲染，只能经 :deep 够到 */
.pref-num--center :deep([data-scope='number-field'][data-part='input']) {
  text-align: center;
}

.pref-num--right :deep([data-scope='number-field'][data-part='input']) {
  text-align: right;
}
</style>
