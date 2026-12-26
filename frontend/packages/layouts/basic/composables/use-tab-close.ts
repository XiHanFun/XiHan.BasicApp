/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { TabItem } from '~/types'
import { useRoute, useRouter } from 'vue-router'
import { useAccessStore, useSplitViewStore, useTabbarStore } from '~/stores'

/** 关哪些标签：这一个、其余的、左侧、右侧、全部 */
export type TabCloseScope = 'self' | 'others' | 'left' | 'right' | 'all'

/**
 * 算出一次关闭要关哪些标签、正在看的页面也要关时由哪个标签接替
 *
 * 不可关闭的标签（钉住的、菜单固定的）不在要关的里面
 * @param tabs 标签栏里的全部标签
 * @param scope 关哪些
 * @param key 以哪个标签为准
 * @param home 一个标签都不剩时去的首页
 */
export function planTabClose(tabs: readonly TabItem[], scope: TabCloseScope, key: string, home: string): { keys: string[], next: string } {
  const index = tabs.findIndex(tab => tab.key === key)
  const inScope: Record<TabCloseScope, (at: number) => boolean> = {
    self: at => at === index,
    others: at => at !== index,
    left: at => at < index,
    right: at => index >= 0 && at > index,
    all: () => true,
  }
  const keys = tabs.filter((tab, at) => tab.closable && inScope[scope](at)).map(tab => tab.key)
  // 只关这一个：由左邻接替，没有左邻就右邻；全部关闭：留下的第一个；其余三种留着作准的那个
  const heir = {
    self: (tabs[index - 1] ?? tabs[index + 1])?.key,
    all: tabs.find(tab => !tab.closable)?.key,
    others: key,
    left: key,
    right: key,
  }[scope]
  return { keys, next: heir ?? home }
}

/** 关闭标签：标签栏的关闭钮、中键、右键菜单与标签总览共用 */
export function useTabClose() {
  const route = useRoute()
  const router = useRouter()
  const accessStore = useAccessStore()
  const tabbarStore = useTabbarStore()
  const splitViewStore = useSplitViewStore()

  /**
   * 关掉一批标签
   *
   * 正在看的页面也在其中时先跳到接替它的标签，跳成了才关：
   * 页面可以拦下离开（有没保存的内容，用户选了留下），那时标签要一个不少地留着
   * @param scope 关哪些
   * @param key 以哪个标签为准
   */
  async function closeTabs(scope: TabCloseScope, key: string): Promise<void> {
    // 跳转会往标签栏里添标签，要关的先算好，免得把刚打开的那个也关了
    const { keys, next } = planTabClose(tabbarStore.tabs, scope, key, accessStore.homePath)
    const from = route.fullPath
    // 关闭其他与全部关闭总是落到留下的那个；其余三种只在正在看的页面要关时才跳
    const moves = next !== from && (scope === 'others' || scope === 'all' || keys.includes(from))
    if (moves) {
      // 接替的页面打不开会抛错，提示由路由的错误处理给出，这里只看有没有离开
      await router.push(next).catch(() => undefined)
      if (route.fullPath === from) {
        return
      }
    }

    // 分屏的任一侧要关，先收起分屏
    if (keys.some(item => splitViewStore.isSplitTab(item) || splitViewStore.isMergedTab(item))) {
      splitViewStore.close()
    }
    for (const item of keys) {
      // 只剩首页时接替的就是它自己，留着
      if (item !== route.fullPath) {
        tabbarStore.removeTab(item)
      }
    }
  }

  return { closeTabs }
}
