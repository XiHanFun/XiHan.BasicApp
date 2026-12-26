/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Component } from 'vue'
import { defineComponent } from 'vue'

/**
 * 造出「名字 = 页面名」的壳组件，页面放在它的缺省插槽里
 *
 * KeepAlive 的 include 按组件名匹配，而同一路由的几个标签用的是同一个页面组件，名字分不开它们；
 * 每份页面套一个自己名字的壳，关掉、刷新一个标签才能只作废它那一份
 * @param isCached 这个名字的页面还在不在缓存名单里
 * @returns 按名字取壳；缓存命中要求组件没换，在名单里的同一个名字永远给同一个壳
 */
export function createPageShells(isCached: (name: string) => boolean): (name: string) => Component {
  const shells = new Map<string, Component>()
  return (name) => {
    const existing = shells.get(name)
    if (existing)
      return existing
    // 换到新的一份时，顺手丢掉已经关掉、刷新掉的那些壳
    for (const key of shells.keys()) {
      if (!isCached(key))
        shells.delete(key)
    }
    const shell = defineComponent({
      name,
      setup(_, { slots }) {
        // 只取这一个节点：返回数组会成 Fragment，切页动画找不到根元素
        return () => slots.default?.()[0]
      },
    })
    shells.set(name, shell)
    return shell
  }
}
