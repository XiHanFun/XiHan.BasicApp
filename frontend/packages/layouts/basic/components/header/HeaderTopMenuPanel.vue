<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { AppMenuOption } from '~/types'
import {
  XhNavigationMenuBranchContent,
  XhNavigationMenuBranchIndicator,
  XhNavigationMenuBranchTrigger,
  XhNavigationMenuLink,
} from '@xihan-ui/vue'
import { VNodeRender } from '~/components'

/**
 * 顶栏菜单面板里的一层条目，按 name 自引用逐层往下
 *
 * 目录是导航菜单的一枝子级：开关展开紧跟其后的子级，每一层同时只展开一枝，层数不限
 * 展开方式由根上的 branch-popout 决定，这里不分竖向横向
 * 条目是带真实地址的链接，普通左键由上层拦下走路由，中键与修饰键照常开新标签
 */
defineOptions({ name: 'HeaderTopMenuPanel' })

withDefaults(defineProps<{
  nodes: AppMenuOption[]
  /** 当前选中项（整条路径的末端 key） */
  activeKey?: string
  /** 条目的真实地址：外链取外链本身，站内取路由解析的地址 */
  linkOf: (key: string) => { href: string, external: boolean }
}>(), { activeKey: undefined })
</script>

<template>
  <template v-for="node in nodes" :key="node.key">
    <template v-if="node.children?.length">
      <XhNavigationMenuBranchTrigger :value="node.key" :disabled="node.disabled || undefined">
        <span v-if="node.icon" class="top-menu-panel__icon" aria-hidden="true">
          <VNodeRender :content="node.icon()" />
        </span>
        <span class="top-menu-panel__label">
          <VNodeRender v-if="typeof node.label === 'function'" :content="node.label()" />
          <template v-else>{{ node.label }}</template>
        </span>
        <XhNavigationMenuBranchIndicator :value="node.key" />
      </XhNavigationMenuBranchTrigger>
      <XhNavigationMenuBranchContent :value="node.key">
        <HeaderTopMenuPanel :nodes="node.children" :active-key="activeKey" :link-of="linkOf" />
      </XhNavigationMenuBranchContent>
    </template>
    <XhNavigationMenuLink v-else as-child :current="node.key === activeKey">
      <a
        :href="node.disabled ? undefined : linkOf(node.key).href"
        :rel="linkOf(node.key).external ? 'noopener noreferrer' : undefined"
        :aria-disabled="node.disabled || undefined"
        :data-top-menu-key="node.key"
      >
        <span v-if="node.icon" class="top-menu-panel__icon" aria-hidden="true">
          <VNodeRender :content="node.icon()" />
        </span>
        <span class="top-menu-panel__label">
          <VNodeRender v-if="typeof node.label === 'function'" :content="node.label()" />
          <template v-else>{{ node.label }}</template>
        </span>
      </a>
    </XhNavigationMenuLink>
  </template>
</template>

<style scoped>
/* 链接与子级开关的行、悬停 / 当前页 / 按下面、子级缩进与弹出浮面都归组件库，这里只排图标与文字 */
[data-part='link'],
[data-part='branch-trigger'] {
  gap: var(--xh-space-2);
  white-space: nowrap;
}

[data-part='link'][aria-disabled='true'] {
  color: var(--xh-fg-disabled);
  cursor: not-allowed;
}

.top-menu-panel__icon {
  display: inline-flex;
  flex: none;
  align-items: center;
}

.top-menu-panel__label {
  flex: 1;
  min-inline-size: 0;
  overflow: hidden;
  text-overflow: ellipsis;
}
</style>
