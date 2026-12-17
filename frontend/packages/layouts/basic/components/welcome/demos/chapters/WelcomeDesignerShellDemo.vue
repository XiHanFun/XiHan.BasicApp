<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XhKbd } from '@xihan-ui/vue'
import { computed, onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { Icon } from '~/iconify'
import { useDemoSteps, WelcomeDemoChip, WelcomeDemoScene } from '../kit'

/**
 * 欢迎页演示：四款设计器共用的外壳、可回溯的撤销重做、统一的快捷键
 *
 * 同一扇设计器窗口：先轮流换成四款设计器，再翻历史，最后按快捷键
 */
defineOptions({ name: 'WelcomeDesignerShellDemo' })

const DESIGNERS = [
  { icon: 'lucide:workflow', name: 'flow' },
  { icon: 'lucide:blocks', name: 'form' },
  { icon: 'lucide:printer', name: 'print' },
  { icon: 'lucide:chart-pie', name: 'report' },
]
const HISTORY = [
  { icon: 'lucide:plus', name: 'add' },
  { icon: 'lucide:spline', name: 'connect' },
  { icon: 'lucide:move', name: 'move' },
  { icon: 'lucide:scaling', name: 'resize' },
  { icon: 'lucide:trash-2', name: 'delete' },
]
const SHORTCUTS = [
  {
    keys: ['Control', 'Z'],
    label: 'undo',
  },
  {
    keys: ['Control', 'Shift', 'Z'],
    label: 'redo',
  },
  {
    keys: ['Control', 'C'],
    label: 'copy',
  },
  {
    keys: ['Control', 'V'],
    label: 'paste → tab 2',
  },
  {
    keys: ['Control', 'S'],
    label: 'saved',
  },
]

const steps = useDemoSteps('designers', ['shell', 'history', 'shortcuts'])
const phase = ref(0)
const designer = ref(0)
/** 历史停在第几步（含），撤销时往回走 */
const cursor = ref(HISTORY.length - 1)
const shortcut = ref(-1)

/** 画布上的块数跟着历史走：加、连、挪、改大小之后又删掉一块 */
const blocks = computed(() => cursor.value >= 4
  ? 2
  : cursor.value >= 0
    ? 3
    : 0)

const loop = useSequence(async (wait) => {
  phase.value = 0
  cursor.value = HISTORY.length - 1
  shortcut.value = -1
  for (let n = 0; n < DESIGNERS.length; n++) {
    designer.value = n
    await wait(1100)
  }
  designer.value = 0
  phase.value = 1
  await wait(700)
  for (let n = HISTORY.length - 2; n >= 1; n--) {
    cursor.value = n
    await wait(650)
  }
  await wait(500)
  for (let n = 2; n < HISTORY.length; n++) {
    cursor.value = n
    await wait(450)
  }
  await wait(600)
  phase.value = 2
  for (let n = 0; n < SHORTCUTS.length; n++) {
    shortcut.value = n
    await wait(900)
  }
  await wait(500)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <div class="ds">
      <div class="ds__tabs">
        <span
          v-for="(item, n) in DESIGNERS"
          :key="item.name"
          class="ds__tab"
          :class="{ 'is-on': n === designer }"
        >
          <Icon :icon="item.icon" />{{ item.name }}
        </span>
      </div>
      <div class="ds__frame">
        <div class="ds__menu">
          <b v-for="n in 4" :key="n" />
          <span class="ds__tools">
            <Icon icon="lucide:undo-2" /><Icon icon="lucide:redo-2" /><Icon icon="lucide:zoom-in" /><Icon icon="lucide:save" />
          </span>
        </div>
        <div class="ds__body">
          <aside class="ds__palette">
            <i v-for="n in 5" :key="n" />
          </aside>
          <div class="ds__canvas">
            <Transition name="ds-swap" mode="out-in">
              <Icon :key="designer" :icon="DESIGNERS[designer]!.icon" class="ds__mark" />
            </Transition>
            <span v-for="n in 3" :key="n" class="ds__block" :class="{ 'is-gone': n > blocks }" />
          </div>
          <aside class="ds__side">
            <template v-if="phase === 1">
              <div
                v-for="(item, n) in HISTORY"
                :key="item.name"
                class="ds__history"
                :class="{ 'is-current': n === cursor, 'is-undone': n > cursor }"
              >
                <Icon :icon="item.icon" /><code>{{ item.name }}</code>
              </div>
            </template>
            <template v-else>
              <span v-for="n in 4" :key="n" class="ds__field"><b /><i /></span>
            </template>
          </aside>
        </div>
      </div>
      <div class="ds__keys">
        <Transition name="ds-swap" mode="out-in">
          <span v-if="phase === 2 && shortcut >= 0" :key="shortcut" class="ds__combo">
            <XhKbd :keys="SHORTCUTS[shortcut]!.keys" />
            <WelcomeDemoChip :label="SHORTCUTS[shortcut]!.label" mono tone="warning" state="on" />
          </span>
        </Transition>
      </div>
    </div>
  </WelcomeDemoScene>
</template>

<style scoped>
.ds {
  display: flex;
  flex-direction: column;
  justify-content: center;
  gap: var(--xh-space-2);
  block-size: 100%;
}

.ds__tabs {
  display: flex;
  gap: var(--xh-space-1);
}

.ds__tab {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-1);
  padding: var(--xh-space-0_5) var(--xh-space-2);
  border-radius: var(--xh-shape-inset) var(--xh-shape-inset) 0 0;
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
  transition:
    color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.ds__tab.is-on {
  background-color: var(--xh-bg-surface-raised);
  color: var(--xh-fg-warning);
}

.ds__frame {
  overflow: hidden;
  margin-block-start: calc(var(--xh-space-2) * -1);
  border: 1px solid var(--xh-border-default);
  border-radius: 0 var(--xh-shape-surface) var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
  box-shadow: var(--xh-shadow-md);
}

.ds__menu {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  padding: var(--xh-space-1_5) var(--xh-space-2_5);
  border-block-end: 1px solid var(--xh-border-default);
}

.ds__menu b {
  inline-size: var(--xh-space-5);
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}

.ds__tools {
  display: inline-flex;
  gap: var(--xh-space-2);
  margin-inline-start: auto;
  color: var(--xh-fg-muted);
}

.ds__body {
  display: grid;
  grid-template-columns: var(--xh-space-8) minmax(0, 1fr) calc(var(--xh-space-8) * 3.2);
  block-size: calc(var(--xh-space-8) * 5.2);
}

.ds__palette {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1_5);
  padding: var(--xh-space-2);
  border-inline-end: 1px solid var(--xh-border-default);
}

.ds__palette i {
  block-size: var(--xh-space-4);
  border-radius: var(--xh-shape-inset);
  background-color: var(--xh-bg-subtle);
}

.ds__canvas {
  position: relative;
  display: grid;
  place-items: center;
  background-image: radial-gradient(var(--xh-border-default) 1px, transparent 1px);
  background-size: var(--xh-space-3) var(--xh-space-3);
}

.ds__mark {
  color: color-mix(in oklab, var(--xh-fg-warning) 70%, transparent);
  font-size: var(--xh-font-size-4xl);
}

.ds__block {
  position: absolute;
  inline-size: var(--xh-space-8);
  block-size: var(--xh-space-5);
  border: 1px solid var(--xh-fg-warning);
  border-radius: var(--xh-shape-inset);
  background-color: color-mix(in oklab, var(--xh-fg-warning) 14%, var(--xh-bg-surface));
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.ds__block:nth-of-type(1) {
  inset-block-start: 14%;
  inset-inline-start: 10%;
}

.ds__block:nth-of-type(2) {
  inset-block-end: 16%;
  inset-inline-start: 18%;
}

.ds__block:nth-of-type(3) {
  inset-block-start: 22%;
  inset-inline-end: 10%;
}

.ds__block.is-gone {
  opacity: 0;
  transform: scale(0.6);
}

.ds__side {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1);
  padding: var(--xh-space-2);
  border-inline-start: 1px solid var(--xh-border-default);
  font-size: var(--xh-font-size-sm);
}

.ds__field {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1);
  margin-block-end: var(--xh-space-1);
}

.ds__field b {
  inline-size: 40%;
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}

.ds__field i {
  block-size: var(--xh-space-4);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-inset);
}

.ds__history {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1);
  padding: var(--xh-space-0_5) var(--xh-space-1);
  border-radius: var(--xh-shape-inset);
  color: var(--xh-fg-default);
  transition:
    color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    opacity var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.ds__history code {
  font-family: var(--xh-font-family-mono);
}

.ds__history.is-current {
  background-color: color-mix(in oklab, var(--xh-fg-warning) 16%, transparent);
  color: var(--xh-fg-warning);
}

.ds__history.is-undone {
  opacity: 0.4;
}

.ds__keys {
  display: grid;
  place-items: center;
  block-size: var(--xh-space-7);
}

.ds__combo {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-2);
}

.ds-swap-enter-active,
.ds-swap-leave-active {
  transition:
    opacity var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.ds-swap-enter-from,
.ds-swap-leave-to {
  opacity: 0;
  transform: scale(0.9);
}
</style>
