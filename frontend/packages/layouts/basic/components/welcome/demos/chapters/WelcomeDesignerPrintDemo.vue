<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { Icon } from '~/iconify'
import { useDemoSteps, WelcomeDemoCard, WelcomeDemoChip, WelcomeDemoScene, WelcomeDemoSwap } from '../kit'

/**
 * 欢迎页演示：打印设计器。表格随数据分页并重复表头、带本页小计；装上打印客户端免弹窗直打；按毫米排版
 */
defineOptions({ name: 'WelcomeDesignerPrintDemo' })

/** 一页放得下的明细行数 */
const PER_PAGE = 6
const TOTAL_ROWS = 10
const SIZES = [
  {
    w: '80.0',
    h: '25.0',
    x: 18,
    y: 22,
    width: 46,
    height: 14,
  },
  {
    w: '120.0',
    h: '25.0',
    x: 18,
    y: 22,
    width: 68,
    height: 14,
  },
  {
    w: '120.0',
    h: '40.0',
    x: 18,
    y: 22,
    width: 68,
    height: 22,
  },
]

const steps = useDemoSteps('designers', ['print_paging', 'print_direct', 'print_ruler'])
const phase = ref(0)
const rows = ref(0)
const progress = ref(0)
const printed = ref(false)
const size = ref(0)

const pages = computed(() => [
  Math.min(rows.value, PER_PAGE),
  Math.max(0, rows.value - PER_PAGE),
])

const loop = useSequence(async (wait) => {
  phase.value = 0
  rows.value = 0
  await wait(400)
  for (let n = 1; n <= TOTAL_ROWS; n++) {
    rows.value = n
    await wait(260)
  }
  await wait(1500)
  phase.value = 1
  progress.value = 0
  printed.value = false
  await wait(700)
  for (let n = 1; n <= 4; n++) {
    progress.value = n * 25
    await wait(380)
  }
  printed.value = true
  await wait(1500)
  phase.value = 2
  for (let n = 0; n < SIZES.length; n++) {
    size.value = n
    await wait(1200)
  }
  await wait(300)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="paper">
          <div v-for="(count, page) in pages" :key="page" class="paper__sheet">
            <span class="paper__title" :class="{ 'is-repeat': page > 0 }" />
            <div class="paper__head" :class="{ 'is-repeat': page > 0 && count > 0 }">
              <b /><b /><b />
            </div>
            <div v-for="n in count" :key="n" class="paper__row">
              <i /><i /><i />
            </div>
            <div class="paper__sum" :class="{ 'is-shown': page === 0 ? rows >= PER_PAGE : rows >= TOTAL_ROWS }">
              <code>{{ page === 0 ? 'subtotal' : 'subtotal · total' }}</code>
            </div>
            <small class="paper__no">{{ page + 1 }} / 2</small>
          </div>
        </div>
      </template>
      <template #p1>
        <div class="direct">
          <div class="direct__flow">
            <span class="direct__doc"><Icon icon="lucide:file-text" /></span>
            <span class="direct__bar"><b :style="{ inlineSize: `${progress}%` }" /></span>
            <WelcomeDemoCard icon="lucide:printer" title="Office-01 · default" tone="warning" :active="printed">
              <WelcomeDemoChip
                :icon="printed ? 'lucide:check' : 'lucide:loader'"
                :label="printed ? 'printed' : `spooling ${progress}%`"
                mono
                :tone="printed ? 'success' : 'warning'"
                state="on"
              />
            </WelcomeDemoCard>
          </div>
          <div class="direct__facts">
            <WelcomeDemoChip icon="lucide:monitor-x" label="no print dialog" mono tone="warning" :state="progress > 0 ? 'on' : 'idle'" />
            <WelcomeDemoChip icon="lucide:bookmark" label="printer remembered per template" mono :state="printed ? 'on' : 'idle'" />
            <WelcomeDemoChip icon="lucide:hard-drive-download" label="desktop print client · 127.0.0.1" mono state="done" />
          </div>
        </div>
      </template>
      <template #p2>
        <div class="mm">
          <div class="mm__page">
            <span class="mm__ruler is-top" />
            <span class="mm__ruler is-left" />
            <span class="mm__guide is-h" :style="{ '--guide': SIZES[size]!.y }" />
            <span class="mm__guide is-v" :style="{ '--guide': SIZES[size]!.x }" />
            <span
              class="mm__box"
              :style="{
                '--box-x': SIZES[size]!.x,
                '--box-y': SIZES[size]!.y,
                '--box-w': SIZES[size]!.width,
                '--box-h': SIZES[size]!.height,
              }"
            />
          </div>
          <div class="mm__readout">
            <WelcomeDemoChip icon="lucide:move-horizontal" :label="`W ${SIZES[size]!.w} mm`" mono tone="warning" state="on" />
            <WelcomeDemoChip icon="lucide:move-vertical" :label="`H ${SIZES[size]!.h} mm`" mono tone="warning" state="on" />
            <WelcomeDemoChip icon="lucide:magnet" label="snap" mono state="done" />
            <WelcomeDemoChip icon="lucide:file" label="A4 · 210 × 297 mm" mono state="done" />
          </div>
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.paper {
  display: flex;
  justify-content: center;
  gap: var(--xh-space-4);
}

.paper__sheet {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1);
  inline-size: 34%;
  aspect-ratio: 210 / 297;
  padding: var(--xh-space-3) var(--xh-space-2_5);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-inset);
  background-color: var(--xh-bg-surface);
  box-shadow: var(--xh-shadow-md);
}

.paper__title {
  inline-size: 50%;
  block-size: var(--xh-space-1_5);
  margin-block-end: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-fg-default);
}

.paper__title.is-repeat {
  opacity: 0;
}

.paper__head,
.paper__row {
  display: grid;
  grid-template-columns: 2fr 1fr 1fr;
  gap: var(--xh-space-1);
}

.paper__head b {
  block-size: var(--xh-space-2);
  border-radius: var(--xh-shape-inset);
  background-color: var(--xh-bg-subtle-active);
  transition: background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.paper__head.is-repeat b {
  background-color: color-mix(in oklab, var(--xh-fg-warning) 45%, transparent);
}

.paper__row {
  animation: paper-row var(--xh-motion-duration-enter) var(--xh-motion-ease-enter) backwards;
}

@keyframes paper-row {
  from {
    opacity: 0;
    transform: translateY(calc(var(--xh-space-1) * -1));
  }
}

.paper__row i {
  block-size: var(--xh-space-1);
  margin-block: var(--xh-space-0_5);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}

.paper__sum {
  margin-block-start: auto;
  padding-block-start: var(--xh-space-1);
  border-block-start: 1px solid var(--xh-border-strong);
  color: var(--xh-fg-warning);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
  opacity: 0;
  transition: opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.paper__sum.is-shown {
  opacity: 1;
}

.paper__no {
  position: absolute;
  inset-block-start: var(--xh-space-2);
  inset-inline-end: var(--xh-space-2);
  color: var(--xh-fg-subtle);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
  transform: scale(0.8);
}

.direct {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
}

.direct__flow {
  display: grid;
  grid-template-columns: auto minmax(0, 1fr) minmax(0, 1.4fr);
  align-items: center;
  gap: var(--xh-space-3);
}

.direct__doc {
  display: grid;
  place-items: center;
  inline-size: var(--xh-space-8);
  aspect-ratio: 210 / 297;
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-inset);
  background-color: var(--xh-bg-surface);
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-xl);
}

.direct__bar {
  block-size: var(--xh-space-1);
  overflow: hidden;
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}

.direct__bar b {
  display: block;
  block-size: 100%;
  background-color: var(--xh-fg-warning);
  transition: inline-size var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.direct__facts {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-1_5);
}

.mm {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto;
  align-items: center;
  gap: var(--xh-space-4);
}

.mm__page {
  position: relative;
  justify-self: center;
  inline-size: 72%;
  aspect-ratio: 210 / 297;
  overflow: hidden;
  border: 1px solid var(--xh-border-default);
  background-color: var(--xh-bg-surface);
  box-shadow: var(--xh-shadow-md);
}

.mm__ruler {
  position: absolute;
  background-color: var(--xh-bg-subtle-opaque);
  background-image: repeating-linear-gradient(
    var(--ruler-direction),
    var(--xh-border-strong) 0 1px,
    transparent 1px var(--xh-space-1_5)
  );
}

.mm__ruler.is-top {
  --ruler-direction: to right;

  inset-block-start: 0;
  inset-inline: 0;
  block-size: var(--xh-space-2);
}

.mm__ruler.is-left {
  --ruler-direction: to bottom;

  inset-block: 0;
  inset-inline-start: 0;
  inline-size: var(--xh-space-2);
}

.mm__guide {
  position: absolute;
  border-color: var(--xh-fg-warning);
  border-style: dashed;
  border-width: 0;
  opacity: 0.8;
  transition:
    inset-block-start var(--xh-motion-duration-move) var(--xh-motion-ease-enter),
    inset-inline-start var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.mm__guide.is-h {
  inset-block-start: calc(var(--guide) * 1%);
  inset-inline: 0;
  border-block-start-width: 1px;
}

.mm__guide.is-v {
  inset-block: 0;
  inset-inline-start: calc(var(--guide) * 1%);
  border-inline-start-width: 1px;
}

.mm__box {
  position: absolute;
  inset-block-start: calc(var(--box-y) * 1%);
  inset-inline-start: calc(var(--box-x) * 1%);
  inline-size: calc(var(--box-w) * 1%);
  block-size: calc(var(--box-h) * 1%);
  border: 2px solid var(--xh-fg-warning);
  background-color: color-mix(in oklab, var(--xh-fg-warning) 12%, transparent);
  transition:
    inline-size var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong),
    block-size var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong);
}

.mm__readout {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: var(--xh-space-1_5);
}
</style>
