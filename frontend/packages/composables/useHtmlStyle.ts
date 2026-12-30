/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { watchEffect } from 'vue'
import { DEFAULT_CHART_PALETTE, DEFAULT_FONT_WEIGHT } from '~/constants'
import { useTheme } from '~/hooks/useTheme'
import { useAppStore } from '~/stores'
import { ensureColorVisionFilter } from './color-vision-filter'

/** 换算根字号百分比时的参照基准：CSS 规范里浏览器默认的根字号（px） */
const ROOT_FONT_SIZE_BASELINE = 16

/** 把主题、密度、字号等偏好实时同步到 <html>，在 App 根组件调用一次 */
export function useHtmlStyle() {
  const appStore = useAppStore()
  const { isDark } = useTheme()

  watchEffect(() => {
    const el = document.documentElement

    el.classList.toggle('dark', isDark.value)
    el.classList.toggle('light', !isDark.value)

    // XiHan.UI 的令牌按 [data-theme] 取值（color-scheme 也在那儿声明），
    // 与上面两个类名一并写，组件库与应用样式才认同一个明暗
    el.dataset.theme = isDark.value ? 'dark' : 'light'

    // 密度轴同样由组件库按 [data-density] 取值：控件高度、内距、列表行距整套换档，
    // Portal 视觉桥再把它投影到浮层壳，下拉、菜单与页面同一档
    el.dataset.density = appStore.uiDensity

    // 字重由令牌桥（design/xihan-ui.css）按 [data-font-weight] 改写基础字重；标准档就是组件库的取值，把属性撤掉
    if (appStore.fontWeight === DEFAULT_FONT_WEIGHT)
      delete el.dataset.fontWeight
    else
      el.dataset.fontWeight = appStore.fontWeight

    // 图表配色由组件库按 [data-xh-chart-palette] 取值：分类色槽与色块内文字整套换掉，画布渲染的图表跟着重画
    // 多彩分类是不写这个属性时的缺省方案，选它就把属性撤掉
    if (appStore.chartPalette === DEFAULT_CHART_PALETTE)
      delete el.dataset.xhChartPalette
    else
      el.dataset.xhChartPalette = appStore.chartPalette

    // 对比度轴由组件库按 [data-contrast] 取值：高对比档的描边、分隔线与图表网格换成实色，
    // 半透明材质退回实底、撤掉阴影与模糊；Portal 视觉桥把它带到浮层壳，下拉、菜单与页面同一档
    el.dataset.contrast = appStore.highContrastEnabled ? 'more' : 'default'

    // 灰度压过色弱：两个都开时整页已经没有颜色可校正
    el.style.filter = appStore.grayscaleEnabled
      ? 'grayscale(100%)'
      : appStore.colorWeaknessEnabled
        ? ensureColorVisionFilter()
        : ''

    // 根字号写成相对于浏览器默认字号的百分比：偏好里的档位仍表示「浏览器默认设置下等于多少 px」，
    // 而用户在浏览器/系统里调大默认字号时，应用会按同一比例跟着放大
    el.style.fontSize = `${(appStore.fontSize / ROOT_FONT_SIZE_BASELINE) * 100}%`

    el.classList.toggle('frosted-glass', appStore.frostedGlassEnabled)
    if (appStore.frostedGlassEnabled) {
      el.style.setProperty('--frosted-intensity', `${appStore.frostedGlassIntensity / 100}`)
    }
    else {
      el.style.removeProperty('--frosted-intensity')
    }
  })
}
