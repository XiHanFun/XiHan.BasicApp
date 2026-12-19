/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { AppDropdownOption, TabItem } from '~/types'

import { h } from 'vue'
import { Icon } from '~/iconify'

/** 右键菜单项前的图标 */
export function createDropdownIcon(icon: string) {
  return () => h(Icon, { icon, width: 16, height: 16 })
}

/** 按路径找标签，没有为空 */
export function getTabByPath(tabs: TabItem[], path: string) {
  return tabs.find(item => item.path === path)
}

/** 右键菜单里固定与各项关闭该不该置灰 */
export function getTabDisableState(tabs: TabItem[], path: string, closable: boolean) {
  const currentIndex = tabs.findIndex(item => item.path === path)
  const leftTabs = tabs.slice(0, currentIndex)
  const rightTabs = tabs.slice(currentIndex + 1)
  const currentTab = getTabByPath(tabs, path)

  // 某个范围里一个可关的标签都没有，对应那项关闭就置灰
  const hasLeftClosable = leftTabs.some(item => item.closable)
  const hasRightClosable = rightTabs.some(item => item.closable)
  const hasOtherClosable = tabs.some(item => item.closable && item.path !== path)
  const hasAnyClosable = tabs.some(item => item.closable)

  return {
    closeAllDisabled: !hasAnyClosable,
    closeCurrentDisabled: !closable,
    closeLeftDisabled: !hasLeftClosable,
    closeOthersDisabled: !hasOtherClosable,
    closeRightDisabled: !hasRightClosable,
    pinDisabled: Boolean(currentTab?.affix),
  }
}

/** 一个标签的右键菜单：刷新、新标签打开、分屏、收藏、固定、最大化与各项关闭 */
export function buildTabContextOptions(params: {
  path: string
  closable: boolean
  pinned: boolean
  favorited: boolean
  favoritesEnabled: boolean
  /** 该标签是否为分屏锚定标签（菜单显示「关闭分屏」） */
  isSplitTab: boolean
  /** 当前视口是否允许开启分屏（小屏禁用；不影响「关闭分屏」） */
  splitEnabled: boolean
  /** 分屏候选标签（其它已打开标签，用于「右侧分屏打开」子菜单） */
  splitTargets: { path: string, title: string }[]
  tabs: TabItem[]
  isContentMaximized: boolean
  t: (key: string) => string
}) {
  const { path, closable, pinned, favorited, favoritesEnabled, isSplitTab, splitEnabled, splitTargets, tabs, isContentMaximized, t } = params
  const {
    closeAllDisabled,
    closeCurrentDisabled,
    closeLeftDisabled,
    closeOthersDisabled,
    closeRightDisabled,
    pinDisabled,
  } = getTabDisableState(tabs, path, closable)

  // 分屏菜单项：锚定标签 → 「关闭分屏」；否则 → 「右侧分屏打开」子菜单（指向其它已打开标签）
  // 小屏（splitEnabled=false）不提供「分屏打开」，但仍允许对既有分屏「关闭分屏」
  let splitItems: AppDropdownOption[] = []
  if (isSplitTab) {
    splitItems = [
      {
        key: 'splitClose',
        label: t('tabbar.split_close'),
        icon: createDropdownIcon('lucide:columns-2'),
      },
    ]
  }
  else if (splitEnabled && splitTargets.length > 0) {
    splitItems = [
      {
        key: 'splitParent',
        label: t('tabbar.split_right'),
        icon: createDropdownIcon('lucide:columns-2'),
        children: splitTargets.map(target => ({
          key: `split:${target.path}`,
          label: target.title,
          icon: createDropdownIcon('lucide:file'),
        })),
      },
    ]
  }

  return [
    {
      key: 'reload',
      label: t('tabbar.reload'),
      icon: createDropdownIcon('lucide:refresh-cw'),
    },
    { key: 'divider-open-before', type: 'divider' },
    {
      key: 'open',
      label: t('tabbar.open'),
      icon: createDropdownIcon('lucide:external-link'),
    },
    ...splitItems,
    { key: 'divider-open-after', type: 'divider' },
    ...(favoritesEnabled
      ? [
          {
            key: 'favorite',
            label: favorited
              ? t('tabbar.unfavorite')
              : t('tabbar.favorite'),
            icon: createDropdownIcon(favorited ? 'lucide:star-off' : 'lucide:star'),
          },
        ]
      : []),
    {
      key: 'pin',
      label: pinned
        ? t('tabbar.unpin')
        : t('tabbar.pin'),
      disabled: pinDisabled,
      icon: createDropdownIcon(pinned ? 'lucide:pin-off' : 'lucide:pin'),
    },
    {
      key: 'maximize',
      label: isContentMaximized
        ? t('tabbar.unmaximize')
        : t('tabbar.maximize'),
      icon: createDropdownIcon(isContentMaximized ? 'lucide:minimize-2' : 'lucide:maximize-2'),
    },
    { key: 'divider-1', type: 'divider' },
    {
      key: 'close',
      label: t('tabbar.close'),
      disabled: closeCurrentDisabled,
      icon: createDropdownIcon('lucide:x'),
    },
    { key: 'divider-2', type: 'divider' },
    {
      key: 'closeLeft',
      label: t('tabbar.close_left'),
      disabled: closeLeftDisabled,
      icon: createDropdownIcon('lucide:panel-left-close'),
    },
    {
      key: 'closeRight',
      label: t('tabbar.close_right'),
      disabled: closeRightDisabled,
      icon: createDropdownIcon('lucide:panel-right-close'),
    },
    {
      key: 'closeOthers',
      label: t('tabbar.close_others'),
      disabled: closeOthersDisabled,
      icon: createDropdownIcon('lucide:circle-off'),
    },
    {
      key: 'closeAll',
      label: t('tabbar.close_all'),
      disabled: closeAllDisabled,
      icon: createDropdownIcon('lucide:rows-3'),
    },
  ] as AppDropdownOption[]
}

/** 在浏览器新标签里打开页面；hash 路由要把路径接在 # 后面 */
export function openTabInNewWindow(path: string) {
  window.open(
    import.meta.env.VITE_ROUTER_HISTORY === 'history'
      ? `${window.location.origin}${path}`
      : `${window.location.origin}${window.location.pathname}#${path}`,
    '_blank',
  )
}
