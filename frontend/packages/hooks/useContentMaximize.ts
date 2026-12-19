/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { readonly, ref } from 'vue'

/**
 * 内容区域最大化的组合式函数
 *
 * 使用模块级单例 ref，所有调用方共享同一份状态，
 * 无需事件总线即可实现跨组件（Header、Tabbar、页面）同步
 *
 */
const _contentMaximized = ref(false)

/** 读取与切换内容最大化：占满整个页面区域，只留标签栏 */
export function useContentMaximize() {
  /** 当前是否处于内容最大化模式（只读） */
  const contentIsMaximize = readonly(_contentMaximized)

  /** 进入内容最大化模式（隐藏 header / sidebar，保留 tabbar） */
  function maximize() {
    _contentMaximized.value = true
  }

  /** 退出内容最大化模式 */
  function restore() {
    _contentMaximized.value = false
  }

  /** 切换最大化状态 */
  function toggleMaximize() {
    _contentMaximized.value = !_contentMaximized.value
  }

  return {
    contentIsMaximize,
    maximize,
    restore,
    toggleMaximize,
  }
}
