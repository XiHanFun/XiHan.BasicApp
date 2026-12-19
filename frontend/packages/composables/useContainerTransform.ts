/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 容器变形转场（Material Container Transform）—— 全局零侵入
 *
 * 机制：
 * - 全局捕获 pointerdown，记录最近点击的「容器元素」（按钮 / 表格行 / 链接）矩形；
 * - MutationObserver 监听弹窗内容挂载：若弹窗在点击后短窗口内出现，则生成一枚
 *   「幽灵容器」从点击源矩形飞向弹窗矩形（FLIP + WAAPI），末段淡出露出真实弹窗——
 *   视觉上点击的行/按钮「长大」成了弹窗；
 * - 弹窗卸载时反向播放：幽灵从弹窗矩形收回点击源位置
 *
 * 弹窗在进场缩放动画中测量会失真：用 offsetWidth/offsetHeight（布局尺寸，
 * 不受 transform 影响）+ 按计算样式的 transform 矩阵与 transform-origin 反解出布局位置
 */

import { onScopeDispose } from 'vue'

interface SourceCapture {
  rect: DOMRect
  time: number
}

/** 点击源识别选择器（就近匹配）：表格行优先于行内按钮之外的小元素 */
const SOURCE_SELECTOR = 'button, [role="button"], a, [data-scope="table"][data-part="row"], [data-scope="card"][data-part="root"]'

/** 弹窗正文：变形的目标 */
const DIALOG_SELECTOR = '[data-scope="dialog"][data-part="content"]'

/** 点击 → 弹窗出现 的关联窗口（毫秒） */
const LINK_WINDOW = 800

const OPEN_DURATION = 300
const CLOSE_DURATION = 240
const EASING = 'cubic-bezier(0.3, 0.9, 0.3, 1)'

let installed = false
let lastSource: SourceCapture | null = null
/** 弹窗元素 → 关联的点击源/弹窗布局矩形（关闭反向动画用） */
const linked = new WeakMap<Element, { source: DOMRect, modal: DOMRect }>()

/** 系统是否要求减弱动效 */
function reducedMotion(): boolean {
  return typeof window !== 'undefined' && window.matchMedia('(prefers-reduced-motion: reduce)').matches
}

/** 元素的布局矩形：按 transform 矩阵与 origin 消去进行中的 scale */
function layoutRect(el: HTMLElement): DOMRect {
  const rect = el.getBoundingClientRect()
  const style = getComputedStyle(el)
  const matrix = new DOMMatrixReadOnly(style.transform === 'none'
    ? ''
    : style.transform)
  const sx = matrix.a || 1
  const sy = matrix.d || 1
  // 没有缩放，量到的就是布局矩形
  if (sx === 1 && sy === 1) {
    return rect
  }
  // 缩放以 origin 为中心，把它造成的左上角偏移还原回去
  const [ox = 0, oy = 0] = style.transformOrigin.split(' ').map(Number.parseFloat)
  const left = rect.left + ox * sx - ox
  const top = rect.top + oy * sy - oy
  return new DOMRect(left, top, el.offsetWidth, el.offsetHeight)
}

/** 幽灵容器：定位在 to 矩形，从 from 矩形经 transform 飞入并末段淡出 */
function morph(from: DOMRect, to: DOMRect, duration: number): void {
  // 有一头没有宽度就没法换算缩放比，不播
  if (from.width <= 0 || to.width <= 0) {
    return
  }
  const ghost = document.createElement('div')
  Object.assign(ghost.style, {
    position: 'fixed',
    left: `${to.left}px`,
    top: `${to.top}px`,
    width: `${to.width}px`,
    height: `${to.height}px`,
    borderRadius: 'var(--xh-shape-surface)',
    background: 'hsl(var(--card))',
    border: '1px solid hsl(var(--border))',
    boxShadow: '0 18px 48px hsl(var(--foreground) / 18%)',
    zIndex: '9999',
    pointerEvents: 'none',
    willChange: 'transform, opacity',
  } as Partial<CSSStyleDeclaration>)
  document.body.appendChild(ghost)

  // 起始帧用位移加缩放贴住来源矩形，结束帧回到目标矩形
  const dx = from.left - to.left
  const dy = from.top - to.top
  const sx = from.width / to.width
  const sy = from.height / to.height
  const animation = ghost.animate(
    [
      {
        transform: `translate(${dx}px, ${dy}px) scale(${sx}, ${sy})`,
        opacity: 0.96,
        transformOrigin: 'top left',
        offset: 0,
      },
      { opacity: 0.96, offset: 0.6 },
      {
        transform: 'translate(0, 0) scale(1, 1)',
        opacity: 0,
        transformOrigin: 'top left',
        offset: 1,
      },
    ],
    { duration, easing: EASING, fill: 'forwards' },
  )
  /** 播完或被打断都移除幽灵容器 */
  const cleanup = () => ghost.remove()
  animation.finished.then(cleanup).catch(cleanup)
}

/** 节点本身或它的后代里有没有弹窗正文；没有为 null */
function findModal(node: Node): HTMLElement | null {
  if (!(node instanceof HTMLElement)) {
    return null
  }
  if (node.matches(DIALOG_SELECTOR)) {
    return node
  }
  return node.querySelector<HTMLElement>(DIALOG_SELECTOR)
}

/** 未安装时返回的空卸载函数 */
function noop(): void {}

/** 当前这次安装的卸载入口（重复安装时原样返回，保证幂等语义下拿到的是同一个） */
let teardown: (() => void) | null = null

/**
 * 安装容器变形转场（幂等，应用内调用一次），返回卸载函数
 * options.enabled 是动态开关（如跟随「页面切换动画」偏好）
 * 在 effect 作用域（组件 setup）内调用时随作用域自动卸载
 */
export function setupContainerTransform(options?: { enabled?: () => boolean }): () => void {
  if (typeof document === 'undefined') {
    return noop
  }
  if (installed) {
    return teardown ?? noop
  }
  installed = true

  /** 此刻播不播：偏好开着，且系统没要求减弱动效 */
  const enabled = () => (options?.enabled
    ? options.enabled()
    : true) && !reducedMotion()

  // 记录点击源（捕获期，任何 UI 框架处理前）
  const onPointerDown = (e: Event) => {
    const target = (e.target as HTMLElement | null)?.closest<HTMLElement>(SOURCE_SELECTOR)
    if (target) {
      lastSource = {
        rect: target.getBoundingClientRect(),
        time: Date.now(),
      }
    }
  }
  document.addEventListener('pointerdown', onPointerDown, true)

  /** 弹窗出现：从刚点过的元素长成弹窗 */
  const onModalOpened = (modal: HTMLElement) => {
    // 离上一次点击太久，弹窗不是点出来的，没有来源可用
    if (!enabled() || !lastSource || Date.now() - lastSource.time > LINK_WINDOW) {
      return
    }
    const source = lastSource.rect
    // 双 rAF：等弹窗完成首帧布局后测量（transform 失真由 layoutRect 反解）
    requestAnimationFrame(() => {
      requestAnimationFrame(() => {
        // 等布局的这两帧里弹窗已经关了
        if (!modal.isConnected) {
          return
        }
        const modalRect = layoutRect(modal)
        if (modalRect.width <= 0) {
          return
        }
        // 记下来源与弹窗的矩形，关闭时按原路收回
        linked.set(modal, { source, modal: modalRect })
        morph(source, modalRect, OPEN_DURATION)
      })
    })
  }

  /** 弹窗移除：打开时有来源的，反向收回去 */
  const onModalClosed = (modal: HTMLElement) => {
    const link = linked.get(modal)
    if (!link || !enabled()) {
      return
    }
    linked.delete(modal)
    // 反向：从弹窗矩形收回点击源位置
    morph(link.modal, link.source, CLOSE_DURATION)
  }

  const observer = new MutationObserver((mutations) => {
    for (const mutation of mutations) {
      for (const node of mutation.addedNodes) {
        const modal = findModal(node)
        if (modal) {
          onModalOpened(modal)
        }
      }
      for (const node of mutation.removedNodes) {
        const modal = findModal(node)
        if (modal) {
          onModalClosed(modal)
        }
      }
    }
  })
  observer.observe(document.body, { childList: true })

  /** 卸载：摘掉监听，清掉记着的点击来源 */
  const dispose = () => {
    // 只有当前这次安装的持有者能卸载；重复卸载与卸载后再装互不干扰
    if (teardown !== dispose) {
      return
    }
    installed = false
    teardown = null
    lastSource = null
    document.removeEventListener('pointerdown', onPointerDown, true)
    observer.disconnect()
  }
  teardown = dispose
  // 在组件 setup 内安装时随作用域自动卸载；脱离作用域调用则静默跳过（由调用方自行 dispose）
  onScopeDispose(dispose, true)
  return dispose
}
