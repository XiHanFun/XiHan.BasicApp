/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ChartPalette, FontWeight, UiDensity } from '~/constants'
import { computed, ref } from 'vue'
import {
  CHART_ANIMATE_IN_VIEW_KEY,
  CHART_PALETTE_KEY,
  COLOR_WEAKNESS_ENABLED_KEY,
  DEFAULT_CHART_PALETTE,
  DEFAULT_FONT_SIZE,
  DEFAULT_FONT_WEIGHT,
  DEFAULT_THEME,
  DEFAULT_THEME_COLOR,
  DEFAULT_UI_DENSITY,
  DEFAULT_UI_RADIUS,
  FONT_SIZE_KEY,
  FONT_WEIGHT_KEY,
  FROSTED_GLASS_ENABLED_KEY,
  FROSTED_GLASS_INTENSITY_KEY,
  GRAYSCALE_ENABLED_KEY,
  HIGH_CONTRAST_ENABLED_KEY,
  LOADING_NAME_KEY,
  THEME_ANIMATION_ENABLED_KEY,
  THEME_AUTO,
  THEME_COLOR_KEY,
  THEME_DYNAMIC_COLOR_KEY,
  THEME_MODE_KEY,
  TRANSITION_ENABLE_KEY,
  TRANSITION_LOADING_KEY,
  TRANSITION_NAME_KEY,
  TRANSITION_PROGRESS_KEY,
  UI_DENSITY_KEY,
  UI_RADIUS_KEY,
  WATERMARK_ENABLED_KEY,
  WATERMARK_TEXT_KEY,
} from '~/constants'
import { LocalStorage } from '~/utils'
import { bindPersist, save } from '../helpers'

/** 主题、外观、动画、无障碍相关状态 */
export function createThemeSlice() {
  const themeMode = ref<'light' | 'dark' | 'auto'>(
    LocalStorage.get<'light' | 'dark' | 'auto'>(THEME_MODE_KEY) ?? DEFAULT_THEME,
  )
  const themeColor = ref<string>(LocalStorage.get<string>(THEME_COLOR_KEY) ?? DEFAULT_THEME_COLOR)
  // Material You 动态取色：从品牌色派生整套和谐色阶（默认开启）
  const themeDynamicColor = ref<boolean>(LocalStorage.get<boolean>(THEME_DYNAMIC_COLOR_KEY) ?? true)
  const uiRadius = ref<number>(LocalStorage.get<number>(UI_RADIUS_KEY) ?? DEFAULT_UI_RADIUS)
  const fontSize = ref<number>(LocalStorage.get<number>(FONT_SIZE_KEY) ?? DEFAULT_FONT_SIZE)
  // 字重：由 useHtmlStyle 写到 <html data-font-weight>，令牌桥按它改写基础字重，组件与页面文字一起变
  const fontWeight = ref<FontWeight>(LocalStorage.get<FontWeight>(FONT_WEIGHT_KEY) ?? DEFAULT_FONT_WEIGHT)
  // 界面密度：由 useHtmlStyle 写到 <html data-density>，XiHan.UI 的控件高度、内距、列表行距整轴换档
  const uiDensity = ref<UiDensity>(LocalStorage.get<UiDensity>(UI_DENSITY_KEY) ?? DEFAULT_UI_DENSITY)
  // 图表配色：由 useHtmlStyle 写到 <html data-xh-chart-palette>，组件库的图表、图例与提示框整套换分类色槽
  const chartPalette = ref<ChartPalette>(LocalStorage.get<ChartPalette>(CHART_PALETTE_KEY) ?? DEFAULT_CHART_PALETTE)
  // 视口内动画：图表滚进视口才挂载、才播入场（ChartInView），缺省开启
  const chartAnimateInView = ref<boolean>(LocalStorage.get<boolean>(CHART_ANIMATE_IN_VIEW_KEY) ?? true)

  const themeAnimationEnabled = ref<boolean>(
    LocalStorage.get<boolean>(THEME_ANIMATION_ENABLED_KEY) ?? true,
  )
  const transitionEnable = ref<boolean>(LocalStorage.get<boolean>(TRANSITION_ENABLE_KEY) ?? true)
  const transitionName = ref<string>(LocalStorage.get<string>(TRANSITION_NAME_KEY) ?? 'scale-up')
  // 页面加载动画（数学曲线加载器）
  const loadingName = ref<string>(LocalStorage.get<string>(LOADING_NAME_KEY) ?? 'lissajous-drift')
  const transitionProgress = ref<boolean>(
    LocalStorage.get<boolean>(TRANSITION_PROGRESS_KEY) ?? true,
  )
  const transitionLoading = ref<boolean>(LocalStorage.get<boolean>(TRANSITION_LOADING_KEY) ?? true)

  const frostedGlassEnabled = ref<boolean>(LocalStorage.get<boolean>(FROSTED_GLASS_ENABLED_KEY) ?? false)
  const frostedGlassIntensity = ref<number>(LocalStorage.get<number>(FROSTED_GLASS_INTENSITY_KEY) ?? 10)

  const grayscaleEnabled = ref<boolean>(LocalStorage.get<boolean>(GRAYSCALE_ENABLED_KEY) ?? false)
  const colorWeaknessEnabled = ref<boolean>(
    LocalStorage.get<boolean>(COLOR_WEAKNESS_ENABLED_KEY) ?? false,
  )
  // 高对比度：由 useHtmlStyle 写到 <html data-contrast>，组件库的描边、分隔线、图表网格与材质整套换档
  const highContrastEnabled = ref<boolean>(LocalStorage.get<boolean>(HIGH_CONTRAST_ENABLED_KEY) ?? false)
  const watermarkEnabled = ref<boolean>(LocalStorage.get<boolean>(WATERMARK_ENABLED_KEY) ?? false)
  const watermarkText = ref<string>(
    LocalStorage.get<string>(WATERMARK_TEXT_KEY) ?? '',
  )

  const isDark = computed(() => themeMode.value === 'dark')

  bindPersist(THEME_MODE_KEY, themeMode, DEFAULT_THEME)
  bindPersist(THEME_COLOR_KEY, themeColor, DEFAULT_THEME_COLOR)
  bindPersist(THEME_DYNAMIC_COLOR_KEY, themeDynamicColor, true)
  bindPersist(UI_RADIUS_KEY, uiRadius, DEFAULT_UI_RADIUS)
  bindPersist(FONT_SIZE_KEY, fontSize, DEFAULT_FONT_SIZE)
  bindPersist(FONT_WEIGHT_KEY, fontWeight, DEFAULT_FONT_WEIGHT)
  bindPersist(UI_DENSITY_KEY, uiDensity, DEFAULT_UI_DENSITY)
  bindPersist(CHART_PALETTE_KEY, chartPalette, DEFAULT_CHART_PALETTE)
  bindPersist(CHART_ANIMATE_IN_VIEW_KEY, chartAnimateInView, true)
  bindPersist(THEME_ANIMATION_ENABLED_KEY, themeAnimationEnabled, true)
  bindPersist(TRANSITION_ENABLE_KEY, transitionEnable, true)
  bindPersist(TRANSITION_NAME_KEY, transitionName, 'scale-up')
  bindPersist(LOADING_NAME_KEY, loadingName, 'lissajous-drift')
  bindPersist(TRANSITION_PROGRESS_KEY, transitionProgress, true)
  bindPersist(TRANSITION_LOADING_KEY, transitionLoading, true)
  bindPersist(FROSTED_GLASS_ENABLED_KEY, frostedGlassEnabled, false)
  bindPersist(FROSTED_GLASS_INTENSITY_KEY, frostedGlassIntensity, 10)
  bindPersist(GRAYSCALE_ENABLED_KEY, grayscaleEnabled, false)
  bindPersist(COLOR_WEAKNESS_ENABLED_KEY, colorWeaknessEnabled, false)
  bindPersist(HIGH_CONTRAST_ENABLED_KEY, highContrastEnabled, false)
  bindPersist(WATERMARK_ENABLED_KEY, watermarkEnabled, false)
  bindPersist(WATERMARK_TEXT_KEY, watermarkText, '')

  /** 明暗互换；此刻是跟随系统时切到明亮 */
  function toggleTheme() {
    save(THEME_MODE_KEY, themeMode, themeMode.value === 'light'
      ? 'dark'
      : 'light')
  }
  function setTheme(mode: 'light' | 'dark' | 'auto') {
    save(THEME_MODE_KEY, themeMode, mode)
  }
  function setFollowSystemTheme() {
    save(THEME_MODE_KEY, themeMode, THEME_AUTO)
  }
  function setThemeColor(color: string) {
    save(THEME_COLOR_KEY, themeColor, color)
  }
  function setThemeDynamicColor(v: boolean) {
    save(THEME_DYNAMIC_COLOR_KEY, themeDynamicColor, v)
  }
  function setUiRadius(value: number) {
    save(UI_RADIUS_KEY, uiRadius, value)
  }
  function setFontSize(size: number) {
    save(FONT_SIZE_KEY, fontSize, size)
  }
  function setFontWeight(v: FontWeight) {
    save(FONT_WEIGHT_KEY, fontWeight, v)
  }
  function setUiDensity(v: UiDensity) {
    save(UI_DENSITY_KEY, uiDensity, v)
  }
  function setChartPalette(v: ChartPalette) {
    save(CHART_PALETTE_KEY, chartPalette, v)
  }
  function setChartAnimateInView(v: boolean) {
    save(CHART_ANIMATE_IN_VIEW_KEY, chartAnimateInView, v)
  }
  function setThemeAnimationEnabled(v: boolean) {
    save(THEME_ANIMATION_ENABLED_KEY, themeAnimationEnabled, v)
  }
  function setTransitionEnable(v: boolean) {
    save(TRANSITION_ENABLE_KEY, transitionEnable, v)
  }
  function setTransitionName(v: string) {
    save(TRANSITION_NAME_KEY, transitionName, v)
  }
  function setLoadingName(v: string) {
    save(LOADING_NAME_KEY, loadingName, v)
  }
  function setTransitionProgress(v: boolean) {
    save(TRANSITION_PROGRESS_KEY, transitionProgress, v)
  }
  function setTransitionLoading(v: boolean) {
    save(TRANSITION_LOADING_KEY, transitionLoading, v)
  }
  function setFrostedGlassEnabled(v: boolean) {
    save(FROSTED_GLASS_ENABLED_KEY, frostedGlassEnabled, v)
  }
  function setFrostedGlassIntensity(v: number) {
    save(FROSTED_GLASS_INTENSITY_KEY, frostedGlassIntensity, Math.min(100, Math.max(0, v)))
  }
  function setGrayscaleEnabled(v: boolean) {
    save(GRAYSCALE_ENABLED_KEY, grayscaleEnabled, v)
  }
  function setColorWeaknessEnabled(v: boolean) {
    save(COLOR_WEAKNESS_ENABLED_KEY, colorWeaknessEnabled, v)
  }
  function setHighContrastEnabled(v: boolean) {
    save(HIGH_CONTRAST_ENABLED_KEY, highContrastEnabled, v)
  }
  function setWatermarkEnabled(v: boolean) {
    save(WATERMARK_ENABLED_KEY, watermarkEnabled, v)
  }
  function setWatermarkText(v: string) {
    save(WATERMARK_TEXT_KEY, watermarkText, v)
  }

  return {
    themeMode,
    themeColor,
    themeDynamicColor,
    uiRadius,
    fontSize,
    fontWeight,
    uiDensity,
    chartPalette,
    chartAnimateInView,
    isDark,
    themeAnimationEnabled,
    transitionEnable,
    transitionName,
    loadingName,
    transitionProgress,
    transitionLoading,
    frostedGlassEnabled,
    frostedGlassIntensity,
    grayscaleEnabled,
    colorWeaknessEnabled,
    highContrastEnabled,
    watermarkEnabled,
    watermarkText,
    toggleTheme,
    setTheme,
    setFollowSystemTheme,
    setThemeColor,
    setThemeDynamicColor,
    setUiRadius,
    setFontSize,
    setFontWeight,
    setUiDensity,
    setChartPalette,
    setChartAnimateInView,
    setThemeAnimationEnabled,
    setTransitionEnable,
    setTransitionName,
    setLoadingName,
    setTransitionProgress,
    setTransitionLoading,
    setFrostedGlassEnabled,
    setFrostedGlassIntensity,
    setGrayscaleEnabled,
    setColorWeaknessEnabled,
    setHighContrastEnabled,
    setWatermarkEnabled,
    setWatermarkText,
  }
}
