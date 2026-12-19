/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Ref } from 'vue'
import { onBeforeUnmount, ref } from 'vue'

/**
 * 行悬停速览（Peek & Pop）的悬停意图管理
 *
 * - 悬停某行约 delay 毫秒后显示速览（防误触）；
 * - 已显示时移到相邻行即时切换内容（不重新等待）；
 * - 离行短暂宽限（行间缝隙不闪烁），滚动 / 按下 / 键盘即时隐藏
 */
export interface RowPeekState<TRow> {
  visible: Ref<boolean>
  row: Ref<TRow | null>
  x: Ref<number>
  y: Ref<number>
  /** 逐行附加属性（悬停事件）的工厂，由表格面板合进每一行 */
  rowProps: (row: TRow) => Record<string, unknown>
  hide: () => void
}

/** 行悬停速览的状态与行事件，须在组件 setup 里调用（随组件卸载摘掉全局监听） */
export function useRowPeek<TRow extends object>(options?: {
  /** 悬停出现延迟（默认 450ms） */
  delay?: number
  /** 启用判定（如移动端禁用） */
  enabled?: () => boolean
}): RowPeekState<TRow> {
  const delay = options?.delay ?? 450
  const visible = ref(false)
  const row = ref(null) as Ref<TRow | null>
  const x = ref(0)
  const y = ref(0)

  let showTimer: ReturnType<typeof setTimeout> | null = null
  let hideTimer: ReturnType<typeof setTimeout> | null = null
  let pointerX = 0
  let pointerY = 0

  /** 撤掉等待显示的计时 */
  function clearShow(): void {
    if (showTimer) {
      clearTimeout(showTimer)
      showTimer = null
    }
  }

  /** 撤掉等待隐藏的计时 */
  function clearHide(): void {
    if (hideTimer) {
      clearTimeout(hideTimer)
      hideTimer = null
    }
  }

  /** 立即隐藏，两个计时一并撤掉 */
  function hide(): void {
    clearShow()
    clearHide()
    visible.value = false
    row.value = null
  }

  /** 此刻是否启用；没给判定即一直启用 */
  function enabled(): boolean {
    return options?.enabled
      ? options.enabled()
      : true
  }

  /** 指针进到一行：已显示的立即换成这一行，没显示的停够延迟才出 */
  function onRowEnter(target: TRow, e: MouseEvent): void {
    pointerX = e.clientX
    pointerY = e.clientY
    clearHide()
    if (!enabled()) {
      return
    }
    if (visible.value) {
      // 已显示：切行即时跟随（重新按当前光标定位）
      row.value = target
      x.value = pointerX
      y.value = pointerY
      return
    }
    clearShow()
    showTimer = setTimeout(() => {
      showTimer = null
      // 等待期间可能被停用，到点再看一次
      if (!enabled()) {
        return
      }
      row.value = target
      x.value = pointerX
      y.value = pointerY
      visible.value = true
    }, delay)
  }

  /** 指针离开一行：取消等待显示，宽限片刻再隐藏 */
  function onRowLeave(): void {
    clearShow()
    // 行间缝隙宽限：100ms 内进入相邻行则不隐藏
    clearHide()
    hideTimer = setTimeout(hide, 100)
  }

  /** 挂到一行上的鼠标事件；移动时只记位置，到点按最新位置出 */
  function rowProps(target: TRow): Record<string, unknown> {
    return {
      onMouseenter: (e: MouseEvent) => onRowEnter(target, e),
      onMousemove: (e: MouseEvent) => {
        pointerX = e.clientX
        pointerY = e.clientY
      },
      onMouseleave: onRowLeave,
    }
  }

  // 滚动（捕获表格内部滚动）/ 按下 / 键盘 → 即时隐藏
  const onInterrupt = () => hide()
  window.addEventListener('scroll', onInterrupt, true)
  window.addEventListener('pointerdown', onInterrupt, true)
  window.addEventListener('keydown', onInterrupt, true)

  // 撤掉计时与全局监听
  onBeforeUnmount(() => {
    hide()
    window.removeEventListener('scroll', onInterrupt, true)
    window.removeEventListener('pointerdown', onInterrupt, true)
    window.removeEventListener('keydown', onInterrupt, true)
  })

  return { visible, row, x, y, rowProps, hide }
}
