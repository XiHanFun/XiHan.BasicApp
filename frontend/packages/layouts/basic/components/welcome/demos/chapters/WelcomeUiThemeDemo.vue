<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { useTheme } from '~/hooks'
import { Icon } from '~/iconify'
import { useDemoSteps, WelcomeDemoCard, WelcomeDemoChip, WelcomeDemoScene, WelcomeDemoSwap } from '../kit'

/**
 * 欢迎页演示：八轴视觉环境、三层设计令牌、品牌色一键派生
 *
 * 暗色用真的主题令牌（小卡片自己带暗色标记）；应用本身已是暗色时这一轴跳过
 */
defineOptions({ name: 'WelcomeUiThemeDemo' })

type Axis = 'contrast' | 'density' | 'direction' | 'theme'

const AXES: { axis: Axis, icon: string, values: [string, string] }[] = [
  {
    axis: 'theme',
    icon: 'lucide:moon',
    values: ['light', 'dark'],
  },
  {
    axis: 'density',
    icon: 'lucide:rows-3',
    values: ['comfortable', 'compact'],
  },
  {
    axis: 'contrast',
    icon: 'lucide:contrast',
    values: ['normal', 'more'],
  },
  {
    axis: 'direction',
    icon: 'lucide:pilcrow-right',
    values: ['ltr', 'rtl'],
  },
]
const SEEDS = [
  'var(--xh-fg-info)',
  'var(--xh-fg-success)',
  'var(--xh-fg-warning)',
  'var(--xh-fg-danger)',
]
const SCALE = [
  92,
  84,
  72,
  58,
  44,
  30,
  18,
  8,
  -12,
  -30,
  -48,
]
const SCALE_NAMES = [
  '50',
  '100',
  '200',
  '300',
  '400',
  '500',
  '600',
  '700',
  '800',
  '900',
  '950',
]

const { isDark } = useTheme()
const steps = useDemoSteps('ui', ['environment', 'tokens', 'brand'])
const phase = ref(0)
const flipped = ref(new Set<Axis>())
/** 第二幕：原语换了没有、令牌传到了哪一层 */
const swapped = ref(false)
const reached = ref(0)
const seed = ref(0)

const darkened = computed(() => flipped.value.has('theme') && !isDark.value)

/** 一个轴此刻的取值；应用本身已是暗色时明暗这一轴不切，照实写 dark */
function valueOf(axis: Axis, values: [string, string]): string {
  if (axis === 'theme' && isDark.value)
    return values[1]
  return values[flipped.value.has(axis)
    ? 1
    : 0]
}

/** 由品牌色派生一档：正数往底色调浅，负数往文字色调深 */
function swatch(mix: number): string {
  return mix >= 0
    ? `color-mix(in oklch, ${SEEDS[seed.value]} ${100 - mix}%, var(--xh-bg-surface))`
    : `color-mix(in oklch, ${SEEDS[seed.value]} ${100 + mix}%, var(--xh-fg-default))`
}

const loop = useSequence(async (wait) => {
  phase.value = 0
  flipped.value = new Set()
  await wait(900)
  for (const { axis } of AXES) {
    if (axis === 'theme' && isDark.value)
      continue
    flipped.value = new Set([...flipped.value, axis])
    await wait(950)
  }
  await wait(600)
  phase.value = 1
  swapped.value = false
  reached.value = 0
  await wait(600)
  for (let n = 1; n <= 3; n++) {
    reached.value = n
    await wait(450)
  }
  await wait(500)
  swapped.value = true
  reached.value = 0
  for (let n = 1; n <= 3; n++) {
    reached.value = n
    await wait(450)
  }
  await wait(1000)
  phase.value = 2
  for (let n = 0; n < SEEDS.length; n++) {
    seed.value = n
    await wait(1100)
  }
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="env">
          <div
            class="env__preview"
            :class="{ 'dark': darkened, 'is-compact': flipped.has('density'), 'is-contrast': flipped.has('contrast') }"
            :data-theme="darkened ? 'dark' : undefined"
            :dir="flipped.has('direction') ? 'rtl' : 'ltr'"
          >
            <div class="env__bar">
              <Icon icon="lucide:menu" /><b /><i />
            </div>
            <div class="env__body">
              <span class="env__line" />
              <span class="env__line is-short" />
              <span class="env__action">
                <Icon icon="lucide:arrow-right" />
              </span>
            </div>
          </div>
          <div class="env__axes">
            <WelcomeDemoChip
              v-for="item in AXES"
              :key="item.axis"
              :icon="item.icon"
              :label="`${item.axis}: ${valueOf(item.axis, item.values)}`"
              mono
              tone="success"
              :state="flipped.has(item.axis) ? 'on' : 'idle'"
            />
            <WelcomeDemoChip label="+ brand · motion · transparency · material" mono state="off" />
          </div>
        </div>
      </template>
      <template #p1>
        <div class="tiers" :style="{ '--tier-color': swapped ? 'var(--xh-fg-success)' : 'var(--xh-fg-brand)' }">
          <WelcomeDemoCard icon="lucide:droplet" title="primitive" :active="reached >= 1">
            <span class="tiers__swatch" />
            <code>{{ swapped ? 'green.500' : 'blue.500' }}</code>
          </WelcomeDemoCard>
          <span class="tiers__arrow" :class="{ 'is-on': reached >= 2 }">→</span>
          <WelcomeDemoCard icon="lucide:tag" title="semantic" :active="reached >= 2">
            <span class="tiers__swatch" />
            <code>--xh-bg-brand</code>
          </WelcomeDemoCard>
          <span class="tiers__arrow" :class="{ 'is-on': reached >= 3 }">→</span>
          <WelcomeDemoCard icon="lucide:component" title="component" :active="reached >= 3">
            <span class="tiers__button"><Icon icon="lucide:check" /></span>
            <code>--xh-button-bg</code>
          </WelcomeDemoCard>
        </div>
      </template>
      <template #p2>
        <div class="brand" :style="{ '--brand-seed': SEEDS[seed] }">
          <div class="brand__seed">
            <span class="brand__dot" />
            <WelcomeDemoChip icon="lucide:pipette" label="registerBrand(seed)" mono state="on" />
          </div>
          <div class="brand__scale">
            <span v-for="(mix, n) in SCALE" :key="n" class="brand__step" :style="{ background: swatch(mix) }">
              <small>{{ SCALE_NAMES[n] }}</small>
            </span>
          </div>
          <div class="brand__sample">
            <span class="brand__button"><Icon icon="lucide:sparkles" /></span>
            <span class="brand__tag" />
            <span class="brand__ring" />
          </div>
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.env {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-4);
}

.env__preview {
  --env-pad: var(--xh-space-3);

  inline-size: 72%;
  overflow: hidden;
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-page);
  color: var(--xh-fg-default);
  box-shadow: var(--xh-shadow-md);
  transition:
    background-color var(--xh-motion-duration-move) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-move) var(--xh-motion-ease-enter),
    color var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.env__preview.is-compact {
  --env-pad: var(--xh-space-1_5);
}

.env__preview.is-contrast {
  border-color: var(--xh-fg-default);
}

.env__bar {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  padding: var(--env-pad) var(--xh-space-3);
  border-block-end: 1px solid var(--xh-border-default);
  background-color: var(--xh-bg-surface);
  transition: padding var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.env__bar b {
  inline-size: 30%;
  block-size: var(--xh-space-1_5);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-fg-default);
}

.env__bar i {
  inline-size: var(--xh-space-4);
  block-size: var(--xh-space-4);
  margin-inline-start: auto;
  border-radius: var(--xh-shape-circle);
  background-color: var(--xh-bg-brand);
}

.env__body {
  display: flex;
  flex-direction: column;
  gap: var(--env-pad);
  padding: var(--env-pad) var(--xh-space-3);
  transition:
    padding var(--xh-motion-duration-move) var(--xh-motion-ease-enter),
    gap var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.env__line {
  inline-size: 90%;
  block-size: var(--xh-space-1_5);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}

.env__line.is-short {
  inline-size: 60%;
}

.env__preview.is-contrast .env__line {
  background-color: var(--xh-fg-muted);
}

.env__action {
  display: inline-grid;
  place-items: center;
  align-self: flex-end;
  inline-size: var(--xh-space-8);
  block-size: var(--xh-space-5);
  border-radius: var(--xh-shape-control);
  background-color: var(--xh-bg-brand);
  color: var(--xh-fg-on-brand);
}

.env__axes {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--xh-space-1_5);
}

.tiers {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr) auto minmax(0, 1fr);
  align-items: center;
  gap: var(--xh-space-1_5);
}

.tiers :deep(.demo-card) {
  align-items: center;
}

.tiers code {
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
}

.tiers__swatch {
  inline-size: var(--xh-space-8);
  block-size: var(--xh-space-8);
  border-radius: var(--xh-shape-surface);
  background-color: var(--tier-color);
  transition: background-color var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter);
}

.tiers__arrow {
  color: var(--xh-fg-subtle);
  transition: color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.tiers__arrow.is-on {
  color: var(--tier-color);
}

.tiers__button {
  display: inline-grid;
  place-items: center;
  inline-size: var(--xh-space-8);
  block-size: var(--xh-space-6);
  border-radius: var(--xh-shape-control);
  background-color: var(--tier-color);
  color: var(--xh-fg-on-brand);
  transition: background-color var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter);
}

.brand {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-4);
}

.brand__seed {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
}

.brand__dot {
  inline-size: var(--xh-space-6);
  block-size: var(--xh-space-6);
  border-radius: var(--xh-shape-circle);
  background-color: var(--brand-seed);
  box-shadow:
    0 0 0 2px var(--xh-bg-surface),
    0 0 0 var(--xh-space-1_5) var(--brand-seed);
  transition:
    background-color var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter),
    box-shadow var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter);
}

.brand__scale {
  display: grid;
  grid-template-columns: repeat(11, minmax(0, 1fr));
  gap: var(--xh-space-1);
  inline-size: 100%;
}

.brand__step {
  display: flex;
  align-items: flex-end;
  justify-content: center;
  block-size: var(--xh-space-8);
  border-radius: var(--xh-shape-inset);
  transition: background var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter);
}

.brand__step small {
  padding: 0 var(--xh-space-0_5);
  border-radius: var(--xh-shape-inset);
  background-color: color-mix(in oklab, var(--xh-bg-surface) 80%, transparent);
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
  transform: scale(0.8);
}

.brand__sample {
  display: flex;
  align-items: center;
  gap: var(--xh-space-3);
}

.brand__button {
  display: inline-grid;
  place-items: center;
  inline-size: var(--xh-space-8);
  block-size: var(--xh-space-6);
  border-radius: var(--xh-shape-control);
  background-color: var(--brand-seed);
  color: var(--xh-fg-on-brand);
  transition: background-color var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter);
}

.brand__tag {
  inline-size: var(--xh-space-8);
  block-size: var(--xh-space-4);
  border: 1px solid var(--brand-seed);
  border-radius: var(--xh-shape-pill);
  background-color: color-mix(in oklch, var(--brand-seed) 16%, var(--xh-bg-surface));
  transition:
    background-color var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter);
}

.brand__ring {
  inline-size: var(--xh-space-5);
  block-size: var(--xh-space-5);
  border: 2px solid var(--brand-seed);
  border-block-start-color: transparent;
  border-radius: var(--xh-shape-circle);
  animation: brand-spin 1.2s linear infinite;
}

@keyframes brand-spin {
  to {
    transform: rotate(360deg);
  }
}
</style>
