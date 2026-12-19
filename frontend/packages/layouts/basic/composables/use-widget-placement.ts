/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Ref } from 'vue'
import type { PreferenceEntryPlacement, WidgetPlacement } from '~/types'
import { useResizeObserver } from '@vueuse/core'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useIsMobile } from '~/composables'
import { useContentMaximize } from '~/hooks'
import { useAppStore } from '~/stores'
import { useEffectiveLayoutMode } from './use-effective-layout-mode'

/** 一个工具此刻落在哪：顶栏、悬浮组，或不显示 */
export type ResolvedWidgetPlacement = 'header' | 'floating' | 'hidden'

/** 顶栏上从左到右的次序：挤不下时按它从左往右一个个让到悬浮组，放得下了从右往左放回 */
const WIDGET_KEYS = [
  'search',
  'language',
  'timezone',
  'theme',
  'fullscreen',
  'preference',
] as const
type WidgetKey = typeof WIDGET_KEYS[number]

// 模块级单例：顶栏量出来的挤压程度，顶栏、悬浮组与偏好抽屉读的是同一份
/**
 * 挤压档：0 不挤；1 命令面板收成图标钮；再往上每一档从左往右多让一个「自动」的工具到悬浮组
 * 面包屑排在最后让：前面几档都用完了才轮到它截断
 */
const squeezeLevel = ref(0)
/** 「自动」且本该在顶栏的工具里，从左数已经让到悬浮组的个数 */
const squeezedCount = computed(() => Math.max(0, squeezeLevel.value - 1))

/**
 * 顶栏工具与偏好入口落在顶栏还是悬浮组，二者共用此判定且互斥
 * header：顶栏不显示或小屏（< 768）时回落悬浮，免得挤掉右上角的账号入口
 * auto：内容最大化、顶栏隐藏、全屏内容布局时悬浮，否则放顶栏，挤不下时从左往右让到悬浮组（见 useHeaderSqueeze）
 */
export function useWidgetPlacement() {
  const appStore = useAppStore()
  const { contentIsMaximize } = useContentMaximize()
  const effectiveLayoutMode = useEffectiveLayoutMode()
  const { isMobile } = useIsMobile()

  const settings = computed<Record<WidgetKey, WidgetPlacement | PreferenceEntryPlacement>>(() => ({
    search: appStore.widgetSearchPlacement,
    language: appStore.widgetLanguagePlacement,
    timezone: appStore.widgetTimezonePlacement,
    theme: appStore.widgetThemePlacement,
    fullscreen: appStore.widgetFullscreenPlacement,
    preference: appStore.widgetPreferencePosition,
  }))

  const headerUnavailable = computed(() => !appStore.headerShow || isMobile.value)
  const autoInHeader = computed(() =>
    !contentIsMaximize.value
    && appStore.headerShow
    && effectiveLayoutMode.value !== 'full')

  /** 会被挤压的工具：设成自动、此刻本该在顶栏的，按顶栏上的次序排 */
  const squeezable = computed(() => autoInHeader.value
    ? WIDGET_KEYS.filter(key => settings.value[key] === 'auto')
    : [])

  /** 按设置与当前布局定出一个工具落在顶栏、悬浮组还是隐藏 */
  function resolve(key: WidgetKey): ResolvedWidgetPlacement {
    switch (settings.value[key]) {
      case 'hidden':
        return 'hidden'
      case 'floating':
        return 'floating'
      // 指定放顶栏，但顶栏没显示或是小屏时放不下，回落悬浮组
      case 'header':
        return headerUnavailable.value ? 'floating' : 'header'
      default:
        // 自动：此刻没有可用的顶栏就悬浮
        if (!autoInHeader.value) {
          return 'floating'
        }
        // 顶栏挤时从左数让出去的几个进悬浮组，其余留在顶栏
        return squeezable.value.indexOf(key) < squeezedCount.value
          ? 'floating'
          : 'header'
    }
  }

  const search = computed(() => resolve('search'))
  const language = computed(() => resolve('language'))
  const timezone = computed(() => resolve('timezone'))
  const theme = computed(() => resolve('theme'))
  const fullscreen = computed(() => resolve('fullscreen'))
  const preference = computed(() => resolve('preference'))

  /** 悬浮组里是否有东西（没有就不渲染悬浮按钮） */
  const hasFloating = computed(() =>
    [
      search,
      language,
      timezone,
      theme,
      fullscreen,
      preference,
    ].some(item => item.value === 'floating'))

  /** 顶栏挤压到第一档：命令面板收成图标钮 */
  const searchSqueezed = computed(() => squeezeLevel.value >= 1)

  return {
    search,
    language,
    timezone,
    theme,
    fullscreen,
    preference,
    hasFloating,
    squeezable,
    searchSqueezed,
  }
}

/**
 * 截断的这段是不是顶到了自己（或面包屑里某一层祖先）的宽度上限
 * 组件库给面包屑每一级设了最大宽，长标题（如法文）在空档很多时也截断，这与顶栏挤不挤无关
 */
function cappedByMaxWidth(node: HTMLElement, root: HTMLElement): boolean {
  // 从自己逐层往上看到面包屑根为止
  for (let el: HTMLElement | null = node; el; el = el === root
    ? null
    : el.parentElement) {
    const max = getComputedStyle(el).maxInlineSize
    // 没设上限的层（none）跳过；留 0.5px 余量抵掉小数宽度的误差
    if (max.endsWith('px') && el.getBoundingClientRect().width >= Number.parseFloat(max) - 0.5) {
      return true
    }
  }
  return false
}

/** 面包屑因挤而被截掉的宽度：各段自行裁切的文字超出可视宽的总和，顶到自身宽度上限而截的不算 */
export function squeezedTruncation(root: HTMLElement): number {
  let width = 0
  for (const node of root.querySelectorAll<HTMLElement>('*')) {
    // overflow 可见的元素只是内容撑出去，没有被截断
    if (node.scrollWidth > node.clientWidth && getComputedStyle(node).overflowX !== 'visible' && !cappedByMaxWidth(node, root)) {
      width += node.scrollWidth - node.clientWidth
    }
  }
  return width
}

/**
 * 顶栏挤压的测量端，只在 AppHeader 挂一份
 * 挤时（溢出或面包屑截断）逐档加挤：先收命令面板，再把「自动」工具从左往右让到悬浮组，记下每档腾出的宽度；空档够放回上一档时放回，放回又挤就退回改记
 * 腾出宽度只看工具自身，路由与断点变化不会记过时；加挤与放回在同一轮微任务里完成，不会逐档闪
 * @param row 溢出按它的 scrollWidth 与 clientWidth 比
 * @param toolbar 腾出的宽度按它的宽度差量；账号名、租户名变宽也会挤，要盯它的尺寸
 * @param breadcrumb 能压缩、会截断，截掉的宽度也算挤；它排在最后让
 * @param spacer 中间的弹性区，放得下时多出来的宽度都在它身上，就是这一行的空档
 */
export function useHeaderSqueeze(
  row: Readonly<Ref<HTMLElement | null | undefined>>,
  toolbar: Readonly<Ref<HTMLElement | null | undefined>>,
  breadcrumb: Readonly<Ref<HTMLElement | null | undefined>>,
  spacer: Readonly<Ref<HTMLElement | null | undefined>>,
) {
  const appStore = useAppStore()
  const { squeezable } = useWidgetPlacement()
  /** freed[k]：从第 k 档加到第 k + 1 档时工具区腾出的宽度 */
  const freed: number[] = []
  let settling = false
  const maxLevel = computed(() => 1 + squeezable.value.length)

  /** 挤了多少：这一行溢出的宽度加面包屑因挤而被截掉的宽度 */
  function pressure(el: HTMLElement) {
    return el.scrollWidth - el.clientWidth + (breadcrumb.value
      ? squeezedTruncation(breadcrumb.value)
      : 0)
  }

  /** 工具区此刻的宽度，还没挂上时为 0 */
  function toolbarWidth() {
    return toolbar.value?.getBoundingClientRect().width ?? 0
  }

  /** 加一档，记下这一档从工具区腾出的宽度 */
  async function squeezeOnce() {
    const before = toolbarWidth()
    squeezeLevel.value++
    await nextTick()
    freed[squeezeLevel.value - 1] = before - toolbarWidth()
  }

  /** 量一遍并停在合适的档：挤就逐档加，空档够了就逐档放回 */
  async function settle() {
    const el = row.value
    // 顶栏还没挂上，或上一轮还在逐档量
    if (!el || settling) {
      return
    }
    settling = true
    try {
      // 先加挤：一档一档加到不挤，或已经没有可让的
      while (pressure(el) > 0 && squeezeLevel.value < maxLevel.value) {
        await squeezeOnce()
      }
      // 再放回：空档放得下当初腾出的宽度才退一档，没记过宽度的档按放不下处理
      while (
        squeezeLevel.value > 0
        && pressure(el) <= 0
        && (spacer.value?.clientWidth ?? 0) >= (freed[squeezeLevel.value - 1] ?? Number.POSITIVE_INFINITY)
      ) {
        squeezeLevel.value--
        await nextTick()
        // 放回后又挤：退回这一档并重记宽度，就此停手
        if (pressure(el) > 0) {
          await squeezeOnce()
          break
        }
      }
    }
    finally {
      settling = false
    }
  }

  /**
   * 清掉挤压档与记下的宽度，从头量
   * 参与挤压的工具换了（改位置设置、切布局）或自身宽度变了（换语言）时调用
   */
  async function remeasure() {
    squeezeLevel.value = 0
    freed.length = 0
    await nextTick()
    await settle()
  }

  // 尺寸变化在 ResizeObserver 回调里只记一笔、下一帧再量：回调里当场加挤会改动被观察元素的尺寸，
  // 浏览器这一轮会报「ResizeObserver loop completed with undelivered notifications」。下一帧的量在绘制之前，照样不闪
  let frame = 0
  /** 排到下一帧再量；这一帧已经排过就不再排 */
  function scheduleSettle() {
    if (frame) {
      return
    }
    frame = requestAnimationFrame(() => {
      frame = 0
      settle()
    })
  }

  useResizeObserver(row, scheduleSettle)
  useResizeObserver(toolbar, scheduleSettle)
  useResizeObserver(breadcrumb, scheduleSettle)
  onBeforeUnmount(() => cancelAnimationFrame(frame))
  watch(() => [
    squeezable.value.join(),
    appStore.locale,
  ], () => remeasure())
  onMounted(() => remeasure())
}
