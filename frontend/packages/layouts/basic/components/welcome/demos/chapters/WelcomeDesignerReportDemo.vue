<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { Icon } from '~/iconify'
import { useDemoSteps, WelcomeDemoCard, WelcomeDemoChip, WelcomeDemoScene } from '../kit'

/**
 * 欢迎页演示：报表设计器。交叉表随拖随出、自动算小计合计；图表配指标卡组成看板；点一下图表联动筛选其它卡片
 */
defineOptions({ name: 'WelcomeDesignerReportDemo' })

const QUARTERS = ['Q1', 'Q2', 'Q3', 'Q4']
const PIVOT = [
  {
    group: 'east',
    key: 'east/sh',
    values: [128, 142, 165, 171],
  },
  {
    group: 'east',
    key: 'east/hz',
    values: [96, 104, 118, 126],
  },
  {
    group: 'east',
    key: 'Σ east',
    values: [224, 246, 283, 297],
    subtotal: true,
  },
  {
    group: 'west',
    key: 'west/cd',
    values: [88, 97, 112, 109],
  },
  {
    group: 'west',
    key: 'Σ west',
    values: [88, 97, 112, 109],
    subtotal: true,
  },
  {
    group: 'total',
    key: 'Σ total',
    values: [312, 343, 395, 406],
    total: true,
  },
]
const BARS = [312, 343, 395, 406]
const SLICES = [38, 27, 21, 14]

const steps = useDemoSteps('designers', ['report_pivot', 'report_charts', 'report_linking'])
const phase = ref(0)
const filled = ref(0)
const shown = ref(0)
/** 第三幕：点中的那一季；-1 即没有筛选 */
const picked = ref(-1)

const kpi = computed(() => picked.value < 0
  ? BARS.reduce((sum, value) => sum + value, 0)
  : BARS[picked.value]!)

const loop = useSequence(async (wait) => {
  phase.value = 0
  filled.value = 0
  shown.value = 0
  picked.value = -1
  await wait(400)
  for (let n = 1; n <= PIVOT.length; n++) {
    filled.value = n
    await wait(420)
  }
  await wait(1300)
  phase.value = 1
  for (let n = 1; n <= 4; n++) {
    shown.value = n
    await wait(500)
  }
  await wait(1200)
  phase.value = 2
  await wait(800)
  picked.value = 2
  await wait(1800)
  picked.value = 0
  await wait(1500)
  picked.value = -1
  await wait(500)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <Transition name="rd-swap" mode="out-in">
      <div v-if="phase === 0" key="pivot" class="pivot">
        <div class="pivot__row is-head">
          <span><Icon icon="lucide:rows-3" /> / <Icon icon="lucide:columns-3" /></span>
          <span v-for="name in QUARTERS" :key="name">{{ name }}</span>
        </div>
        <div
          v-for="(row, n) in PIVOT"
          :key="row.key"
          class="pivot__row"
          :class="{ 'is-shown': n < filled, 'is-subtotal': row.subtotal, 'is-total': row.total }"
        >
          <span>{{ row.key }}</span>
          <span v-for="(value, m) in row.values" :key="m">{{ value }}</span>
        </div>
      </div>
      <div v-else key="board" class="board">
        <WelcomeDemoCard icon="lucide:sigma" title="revenue" :active="picked >= 0" :muted="shown < 1">
          <b class="board__kpi">{{ kpi.toLocaleString() }}</b>
          <WelcomeDemoChip :label="picked < 0 ? 'all quarters' : `filter: ${QUARTERS[picked]}`" mono tone="warning" :state="picked >= 0 ? 'on' : 'idle'" />
        </WelcomeDemoCard>
        <WelcomeDemoCard icon="lucide:chart-column" title="by quarter" :muted="shown < 2" class="board__bars-card">
          <div class="board__bars">
            <span
              v-for="(value, n) in BARS"
              :key="n"
              class="board__bar"
              :class="{ 'is-dim': picked >= 0 && picked !== n, 'is-picked': picked === n }"
              :style="{ '--bar': `${(value / 420) * 100}%` }"
            >
              <Icon v-if="picked === n" icon="lucide:mouse-pointer-click" class="board__cursor" />
            </span>
          </div>
        </WelcomeDemoCard>
        <WelcomeDemoCard icon="lucide:chart-pie" title="by channel" :muted="shown < 3">
          <div class="board__pie" :class="{ 'is-filtered': picked >= 0 }" :style="{ '--slice-a': `${SLICES[0]}%`, '--slice-b': `${SLICES[0]! + SLICES[1]!}%`, '--slice-c': `${SLICES[0]! + SLICES[1]! + SLICES[2]!}%` }" />
        </WelcomeDemoCard>
        <WelcomeDemoCard icon="lucide:trending-up" title="trend" :muted="shown < 4">
          <svg class="board__spark" viewBox="0 0 100 30" preserveAspectRatio="none">
            <polyline :points="picked < 0 ? '0,24 20,20 40,22 60,12 80,14 100,6' : '0,26 20,18 40,24 60,16 80,10 100,12'" />
          </svg>
        </WelcomeDemoCard>
      </div>
    </Transition>
  </WelcomeDemoScene>
</template>

<style scoped>
.pivot {
  display: flex;
  flex-direction: column;
  justify-content: center;
  block-size: 100%;
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
}

.pivot__row {
  display: grid;
  grid-template-columns: minmax(0, 1.4fr) repeat(4, minmax(0, 1fr));
  align-items: center;
  block-size: var(--xh-space-7);
  padding-inline: var(--xh-space-2);
  border-block-end: 1px solid var(--xh-border-subtle);
  font-variant-numeric: tabular-nums;
  opacity: 0;
  transform: translateX(calc(var(--xh-space-2) * -1));
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.pivot__row > span:not(:first-child) {
  text-align: end;
}

.pivot__row.is-head,
.pivot__row.is-shown {
  opacity: 1;
  transform: none;
}

.pivot__row.is-head {
  border-radius: var(--xh-shape-inset) var(--xh-shape-inset) 0 0;
  background-color: var(--xh-bg-subtle-opaque);
  color: var(--xh-fg-muted);
}

.pivot__row.is-head > span:first-child {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-0_5);
}

.pivot__row.is-subtotal {
  background-color: color-mix(in oklab, var(--xh-fg-warning) 10%, transparent);
  color: var(--xh-fg-warning);
}

.pivot__row.is-total {
  background-color: color-mix(in oklab, var(--xh-fg-warning) 22%, transparent);
  font-weight: var(--xh-font-weight-semibold);
}

.board {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1.4fr);
  gap: var(--xh-space-2);
  align-content: center;
  block-size: 100%;
}

.board__kpi {
  font-size: var(--xh-font-size-2xl);
  font-variant-numeric: tabular-nums;
}

.board__bars {
  display: flex;
  align-items: flex-end;
  gap: var(--xh-space-2);
  block-size: calc(var(--xh-space-8) * 2.2);
}

.board__bar {
  position: relative;
  flex: 1;
  block-size: var(--bar);
  border-radius: var(--xh-shape-inset) var(--xh-shape-inset) 0 0;
  background-color: var(--xh-fg-warning);
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.board__bar.is-dim {
  opacity: 0.3;
}

.board__bar.is-picked {
  background-color: var(--xh-fg-brand);
}

.board__cursor {
  position: absolute;
  inset-block-start: 30%;
  inset-inline-start: 50%;
  color: var(--xh-fg-default);
  font-size: var(--xh-font-size-lg);
}

.board__pie {
  aspect-ratio: 1;
  inline-size: 52%;
  margin-inline: auto;
  border-radius: var(--xh-shape-circle);
  background: conic-gradient(
    var(--xh-fg-warning) 0 var(--slice-a),
    var(--xh-fg-info) var(--slice-a) var(--slice-b),
    var(--xh-fg-success) var(--slice-b) var(--slice-c),
    var(--xh-fg-danger) var(--slice-c) 100%
  );
  transition: transform var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong);
}

.board__pie.is-filtered {
  transform: rotate(40deg) scale(0.9);
}

.board__spark {
  inline-size: 100%;
  block-size: var(--xh-space-8);
}

.board__spark polyline {
  fill: none;
  stroke: var(--xh-fg-warning);
  stroke-width: 2;
  vector-effect: non-scaling-stroke;
}

.rd-swap-enter-active,
.rd-swap-leave-active {
  transition:
    opacity var(--xh-motion-duration-slide) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-slide) var(--xh-motion-ease-enter);
}

.rd-swap-enter-from {
  opacity: 0;
  transform: translateX(var(--xh-space-6));
}

.rd-swap-leave-to {
  opacity: 0;
  transform: translateX(calc(var(--xh-space-6) * -1));
}
</style>
