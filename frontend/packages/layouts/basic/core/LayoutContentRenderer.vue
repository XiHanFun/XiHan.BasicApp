<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import PageLoader from '~/components/common/PageLoader.vue'
import { useAppStore, useTabbarStore } from '~/stores'
import { cancelPageLeave, playPageEnter, playPageLeave } from './page-motion'
import { createPageShells } from './page-shell'

interface LayoutContentRendererProps {
  transitionName: string
}

/**
 * 正文路由出口：渲染当前页面，按已打开的标签缓存、播切页动画，导航期间可罩上加载动画
 *
 * 普通正文与分屏的锚定侧都用它，同一时刻只挂一个；每个标签的页面各有一份缓存，关掉或刷新标签只作废它自己的
 */
defineOptions({ name: 'LayoutContentRenderer' })

defineProps<LayoutContentRendererProps>()

const tabbarStore = useTabbarStore()
const appStore = useAppStore()
const pageShell = createPageShells(name => tabbarStore.cachedPageNames.includes(name))
</script>

<template>
  <div class="layout-content-renderer">
    <!--
      v-if：守卫重定向瞬态 Component 为空时不渲染
      KeepAlive include：按标签缓存已打开的页面，include 与缓存键都是标签此刻那份页面的名字（见 page-shell.ts）
      禁加 mode="out-in"：与 KeepAlive 组合有卡死缺陷（缓存页离场时 isLeaving 复位回调丢失
      → 此后所有页面永久空白）。Transition/KeepAlive 内部须严格单子节点，勿夹注释

      css=false：进场交给 WAAPI（见 page-motion.ts）。Vue 的类式过渡要在页面根上增删五次 class，
      而页面根是页内所有浮层的祖先，XiHan.UI 的 Portal 视觉环境桥盯着祖先链的 class，
      改一次就把整张自定义属性表重读一遍——实测一次 class 变更触发 66 次门户同步、12 万次
      getPropertyValue；五次 class 变更让整次切页的主线程阻塞从 217ms 涨到 421ms

      leave 同样走 WAAPI：旧页钉成绝对定位叠在新页上淡出，两页并存期间不把新页往下挤，
      切换不再是旧页一帧消失的硬切。钩子要声明两个形参 Vue 才认它接管收尾（hasExplicitCallback
      看的是形参个数）；淡出取退场档，KeepAlive 的 onDeactivated 只晚这一小段。离场没播完又切回
      同一页时，after-leave / leave-cancelled 撤掉淡出与钉住的样式（见 page-motion.ts）
    -->
    <RouterView v-slot="{ Component, route: currentRoute }">
      <template v-if="Component">
        <Transition
          :css="false"
          appear
          @enter="(el, done) => playPageEnter(el, transitionName, done)"
          @appear="(el, done) => playPageEnter(el, transitionName, done)"
          @leave="(el, done) => playPageLeave(el, transitionName, done)"
          @after-leave="cancelPageLeave"
          @leave-cancelled="cancelPageLeave"
        >
          <KeepAlive :include="tabbarStore.cachedPageNames">
            <component
              :is="pageShell(tabbarStore.pageNameOf(currentRoute.fullPath))"
              :key="tabbarStore.pageNameOf(currentRoute.fullPath)"
            >
              <component :is="Component" />
            </component>
          </KeepAlive>
        </Transition>
      </template>
    </RouterView>

    <!-- 页面切换 Loading：开启后导航期间在内容区居中展示所选加载动画 -->
    <Transition name="xh-loading-fade">
      <div v-if="appStore.transitionLoading && appStore.pageLoading" class="content-loading">
        <PageLoader :name="appStore.loadingName" :size="76" />
      </div>
    </Transition>
  </div>
</template>

<style scoped>
.layout-content-renderer {
  position: relative;
  height: 100%;

  /* 进场动画带 translateX(30px)，落在外层的滚动容器里会横向撑出一条滚动条
     用 clip 而不是 hidden：hidden 会把另一根轴一并变成滚动容器，动到整层的滚动模型 */
  overflow-x: clip;
}

.content-loading {
  position: absolute;
  inset: 0;
  z-index: 6;
  display: grid;
  place-items: center;
  /* 整块罩层不要描边与投影，只取统一的玻璃底色与模糊（ui.css 的 --app-glass-*） */
  background: var(--app-glass-bg);
  -webkit-backdrop-filter: var(--app-glass-backdrop);
  backdrop-filter: var(--app-glass-backdrop);
}

.xh-loading-fade-enter-active,
.xh-loading-fade-leave-active {
  transition: opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.xh-loading-fade-enter-from,
.xh-loading-fade-leave-to {
  opacity: 0;
}
</style>
