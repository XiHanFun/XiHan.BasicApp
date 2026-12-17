<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { Icon } from '~/iconify'
import { useDemoSteps, WelcomeDemoCard, WelcomeDemoChip, WelcomeDemoScene, WelcomeDemoSwap } from '../kit'

/**
 * 欢迎页演示：近一百五十个组件、数据可视化、企业级数据表格
 */
defineOptions({ name: 'WelcomeUiComponentsDemo' })

const FAMILIES = [
  'general',
  'layout',
  'navigation',
  'input',
  'display',
  'charts',
  'feedback',
  'overlay',
  'chat',
]
const BARS = [42, 68, 55, 86, 61, 74, 93]
const ROWS = Array.from({ length: 14 }, (_, n) => ({
  id: `#${(1024 + n * 37).toString()}`,
  depth: n % 4 === 1 || n % 4 === 2
    ? 1
    : 0,
  status: n % 3,
}))
const STATUS = [
  { label: 'active', tone: 'success' },
  { label: 'pending', tone: 'warning' },
  { label: 'archived', tone: 'info' },
] as const

const steps = useDemoSteps('ui', ['components', 'charts', 'table'])
const phase = ref(0)
const family = ref(-1)
const grown = ref(false)
const scrolled = ref(0)

const loop = useSequence(async (wait) => {
  phase.value = 0
  family.value = -1
  await wait(400)
  for (let n = 0; n < FAMILIES.length; n++) {
    family.value = n
    await wait(330)
  }
  await wait(900)
  phase.value = 1
  grown.value = false
  await wait(600)
  grown.value = true
  await wait(3200)
  phase.value = 2
  scrolled.value = 0
  await wait(700)
  for (let n = 1; n <= 6; n++) {
    scrolled.value = n
    await wait(520)
  }
  await wait(900)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="kit">
          <div class="kit__board">
            <span class="kit__button"><Icon icon="lucide:plus" /><b /></span>
            <span class="kit__switch"><i /></span>
            <span class="kit__input"><Icon icon="lucide:search" /><b /></span>
            <span class="kit__check"><Icon icon="lucide:check" /></span>
            <span class="kit__slider"><b /><i /></span>
            <span class="kit__progress"><b /></span>
            <span class="kit__avatars"><i /><i /><i /></span>
            <span class="kit__segment"><b><Icon icon="lucide:list" /></b><span><Icon icon="lucide:layout-grid" /></span><span><Icon icon="lucide:calendar" /></span></span>
          </div>
          <div class="kit__families">
            <WelcomeDemoChip
              v-for="(name, n) in FAMILIES"
              :key="name"
              :label="name"
              mono
              tone="success"
              :state="n === family ? 'on' : n < family ? 'done' : 'off'"
            />
          </div>
        </div>
      </template>
      <template #p1>
        <div class="viz" :class="{ 'is-grown': grown }">
          <WelcomeDemoCard icon="lucide:chart-column" title="bar" active>
            <div class="viz__bars">
              <i v-for="(value, n) in BARS" :key="n" :style="{ '--viz-value': `${value}%`, '--viz-order': n }" />
            </div>
          </WelcomeDemoCard>
          <WelcomeDemoCard icon="lucide:chart-pie" title="donut">
            <div class="viz__donut" />
          </WelcomeDemoCard>
          <div class="viz__kinds">
            <WelcomeDemoChip v-for="kind in ['line', 'area', 'scatter', 'radar', 'funnel', 'gauge', 'heatmap', 'treemap']" :key="kind" :label="kind" mono :state="grown ? 'done' : 'off'" />
          </div>
        </div>
      </template>
      <template #p2>
        <div class="grid">
          <div class="grid__head">
            <span><Icon icon="lucide:arrow-down-up" />id</span><span>status</span><span>owner</span>
          </div>
          <div class="grid__body">
            <div class="grid__rows" :style="{ '--grid-scroll': scrolled }">
              <div v-for="row in ROWS" :key="row.id" class="grid__row" :class="{ 'is-child': row.depth > 0 }">
                <span><Icon :icon="row.depth > 0 ? 'lucide:corner-down-right' : 'lucide:chevron-down'" />{{ row.id }}</span>
                <WelcomeDemoChip :label="STATUS[row.status]!.label" mono :tone="STATUS[row.status]!.tone" state="done" />
                <span class="grid__owner"><i /><b /></span>
              </div>
            </div>
          </div>
          <WelcomeDemoChip icon="lucide:rows-3" label="100,000 rows · virtual scroll" mono tone="success" state="on" />
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.kit {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
}

.kit__board {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  align-items: center;
  justify-items: center;
  gap: var(--xh-space-4) var(--xh-space-3);
  padding: var(--xh-space-4);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
}

.kit__button {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-1);
  padding: var(--xh-space-1) var(--xh-space-2_5);
  border-radius: var(--xh-shape-control);
  background-color: var(--xh-bg-brand);
  color: var(--xh-fg-on-brand);
  font-size: var(--xh-font-size-sm);
}

.kit__switch {
  position: relative;
  inline-size: var(--xh-space-7);
  block-size: var(--xh-space-4);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-brand);
}

.kit__switch i {
  position: absolute;
  inset-block-start: var(--xh-space-0_5);
  inset-inline-end: var(--xh-space-0_5);
  inline-size: var(--xh-space-3);
  block-size: var(--xh-space-3);
  border-radius: var(--xh-shape-circle);
  background-color: var(--xh-bg-surface);
}

.kit__input {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1);
  inline-size: 100%;
  padding: var(--xh-space-1) var(--xh-space-1_5);
  border: 1px solid var(--xh-border-strong);
  border-radius: var(--xh-shape-control);
  color: var(--xh-fg-subtle);
}

.kit__input b {
  inline-size: 2px;
  block-size: var(--xh-space-3);
  background-color: var(--xh-bg-brand);
  animation: kit-caret 1s steps(2, jump-none) infinite;
}

@keyframes kit-caret {
  50% {
    opacity: 0;
  }
}

.kit__check {
  display: grid;
  place-items: center;
  inline-size: var(--xh-space-4);
  block-size: var(--xh-space-4);
  border-radius: var(--xh-shape-inset);
  background-color: var(--xh-bg-brand);
  color: var(--xh-fg-on-brand);
}

.kit__slider {
  position: relative;
  display: block;
  inline-size: 100%;
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}

.kit__slider b {
  position: absolute;
  inset-block: 0;
  inset-inline-start: 0;
  inline-size: 60%;
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-brand);
}

.kit__slider i {
  position: absolute;
  inset-block-start: 50%;
  inset-inline-start: 60%;
  inline-size: var(--xh-space-3);
  block-size: var(--xh-space-3);
  border: 2px solid var(--xh-bg-brand);
  border-radius: var(--xh-shape-circle);
  background-color: var(--xh-bg-surface);
  transform: translate(-50%, -50%);
}

.kit__progress {
  display: block;
  inline-size: 100%;
  block-size: var(--xh-space-1_5);
  overflow: hidden;
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}

.kit__progress b {
  display: block;
  inline-size: 72%;
  block-size: 100%;
  background-color: var(--xh-fg-success);
}

.kit__avatars {
  display: flex;
}

.kit__avatars i {
  inline-size: var(--xh-space-5);
  block-size: var(--xh-space-5);
  margin-inline-start: calc(var(--xh-space-1_5) * -1);
  border: 2px solid var(--xh-bg-surface);
  border-radius: var(--xh-shape-circle);
  background-color: var(--xh-fg-info);
}

.kit__avatars i:nth-child(2) {
  background-color: var(--xh-fg-warning);
}

.kit__avatars i:nth-child(3) {
  background-color: var(--xh-fg-success);
}

.kit__segment {
  display: flex;
  padding: var(--xh-space-0_5);
  border-radius: var(--xh-shape-control);
  background-color: var(--xh-bg-subtle);
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-sm);
}

.kit__button b {
  inline-size: var(--xh-space-6);
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: color-mix(in oklab, var(--xh-fg-on-brand) 80%, transparent);
}

.kit__segment > * {
  display: inline-flex;
  padding: var(--xh-space-0_5) var(--xh-space-1_5);
  border-radius: var(--xh-shape-inset);
}

.kit__segment b {
  background-color: var(--xh-bg-surface);
  color: var(--xh-fg-default);
  font-weight: var(--xh-font-weight-semibold);
}

.kit__families {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--xh-space-1_5);
}

.viz {
  display: grid;
  grid-template-columns: minmax(0, 1.6fr) minmax(0, 1fr);
  gap: var(--xh-space-3);
}

.viz__bars {
  display: flex;
  align-items: flex-end;
  gap: var(--xh-space-1_5);
  block-size: calc(var(--xh-space-8) * 3);
}

.viz__bars i {
  flex: 1;
  block-size: 4%;
  border-radius: var(--xh-shape-inset) var(--xh-shape-inset) 0 0;
  background-color: var(--xh-fg-brand);
  transition: block-size var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter-strong);
  transition-delay: calc(var(--xh-motion-duration-micro) * 0.5 * var(--viz-order));
}

.viz.is-grown .viz__bars i {
  block-size: var(--viz-value);
}

.viz__bars i:nth-child(even) {
  background-color: color-mix(in oklab, var(--xh-fg-brand) 55%, var(--xh-bg-surface));
}

.viz__donut {
  aspect-ratio: 1;
  inline-size: 78%;
  margin: var(--xh-space-2) auto;
  border-radius: var(--xh-shape-circle);
  background: conic-gradient(
    var(--xh-fg-brand) 0 38%,
    var(--xh-fg-success) 38% 64%,
    var(--xh-fg-warning) 64% 84%,
    var(--xh-fg-info) 84% 100%
  );
  mask-image: radial-gradient(circle, transparent 46%, var(--xh-fg-default) 47%);
  transform: rotate(-90deg) scale(0.6);
  opacity: 0;
  transition:
    transform var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter-strong),
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.viz.is-grown .viz__donut {
  transform: none;
  opacity: 1;
}

.viz__kinds {
  display: flex;
  flex-wrap: wrap;
  grid-column: 1 / -1;
  justify-content: center;
  gap: var(--xh-space-1);
}

.grid {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-2_5);
}

.grid__head,
.grid__row {
  display: grid;
  grid-template-columns: minmax(0, 1.2fr) minmax(0, 1fr) minmax(0, 1fr);
  align-items: center;
  gap: var(--xh-space-2);
  inline-size: 100%;
  padding-inline: var(--xh-space-3);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
}

.grid__head {
  padding-block: var(--xh-space-1_5);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface) var(--xh-shape-surface) 0 0;
  background-color: var(--xh-bg-subtle-opaque);
  color: var(--xh-fg-muted);
}

.grid__head span,
.grid__row > span:first-child {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-1);
}

.grid__body {
  inline-size: 100%;
  block-size: calc(var(--xh-space-8) * 4);
  overflow: hidden;
  margin-block-start: calc(var(--xh-space-2_5) * -1);
  border: 1px solid var(--xh-border-default);
  border-block-start: 0;
  border-radius: 0 0 var(--xh-shape-surface) var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
}

.grid__rows {
  transform: translateY(calc(var(--xh-space-7) * var(--grid-scroll) * -1));
  transition: transform var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.grid__row {
  block-size: var(--xh-space-7);
  border-block-end: 1px solid var(--xh-border-subtle);
}

.grid__row.is-child > span:first-child {
  padding-inline-start: var(--xh-space-3);
  color: var(--xh-fg-muted);
}

.grid__owner {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1);
}

.grid__owner i {
  inline-size: var(--xh-space-3);
  block-size: var(--xh-space-3);
  border-radius: var(--xh-shape-circle);
  background-color: var(--xh-bg-subtle-active);
}

.grid__owner b {
  inline-size: 60%;
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}
</style>
