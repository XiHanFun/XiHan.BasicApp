<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { useDemoSteps, WelcomeDemoChip, WelcomeDemoScene, WelcomeDemoSwap } from '../kit'

/**
 * 欢迎页演示：动态背景、程序化界面音效、设计器零件
 */
defineOptions({ name: 'WelcomeUiExpressiveDemo' })

const BG_FACTS = ['WebGL2', 'pause off-screen', 'static fallback']
const SOUNDS = [
  { name: 'tap', icon: 'lucide:pointer', tone: 'info' },
  { name: 'success', icon: 'lucide:circle-check', tone: 'success' },
  { name: 'warning', icon: 'lucide:triangle-alert', tone: 'warning' },
  { name: 'notify', icon: 'lucide:bell', tone: 'brand' },
] as const
const WAVE = [
  30,
  55,
  80,
  62,
  92,
  48,
  70,
  38,
  85,
  58,
  42,
  66,
  34,
  74,
  50,
  28,
]
/** 第三幕：盒子一步步挪动、改大小，属性面板跟着变 */
const BOXES = [
  { x: 24, y: 18, w: 120, h: 64 },
  { x: 60, y: 30, w: 120, h: 64 },
  { x: 60, y: 30, w: 168, h: 88 },
  { x: 24, y: 18, w: 120, h: 64 },
]

const steps = useDemoSteps('ui', ['backgrounds', 'sound', 'designer_kit'])
const phase = ref(0)
const fact = ref(-1)
const sound = ref(-1)
const playing = ref(false)
const move = ref(0)

const box = computed(() => BOXES[move.value]!)

const loop = useSequence(async (wait) => {
  phase.value = 0
  fact.value = -1
  await wait(900)
  for (let n = 0; n < BG_FACTS.length; n++) {
    fact.value = n
    await wait(800)
  }
  await wait(900)
  phase.value = 1
  sound.value = -1
  await wait(500)
  for (let n = 0; n < SOUNDS.length; n++) {
    sound.value = n
    playing.value = true
    await wait(650)
    playing.value = false
    await wait(250)
  }
  await wait(600)
  phase.value = 2
  for (let n = 0; n < BOXES.length; n++) {
    move.value = n
    await wait(1000)
  }
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="bg">
          <div class="bg__canvas">
            <i /><i /><i />
            <span v-for="n in 18" :key="n" class="bg__dot" :style="{ '--dot': n }" />
          </div>
          <div class="bg__facts">
            <WelcomeDemoChip
              v-for="(name, n) in BG_FACTS"
              :key="name"
              :label="name"
              mono
              tone="success"
              :state="n <= fact ? 'on' : 'idle'"
            />
          </div>
        </div>
      </template>
      <template #p1>
        <div class="sound">
          <div class="sound__wave" :class="{ 'is-playing': playing }">
            <i v-for="(value, n) in WAVE" :key="n" :style="{ '--wave': `${value}%`, '--wave-order': n }" />
          </div>
          <div class="sound__names">
            <WelcomeDemoChip
              v-for="(item, n) in SOUNDS"
              :key="item.name"
              :icon="item.icon"
              :label="item.name"
              mono
              :tone="item.tone"
              :state="n === sound ? 'on' : n < sound ? 'done' : 'idle'"
            />
          </div>
          <WelcomeDemoChip icon="lucide:audio-waveform" label="Web Audio · 0 audio files" mono state="done" />
        </div>
      </template>
      <template #p2>
        <div class="kit">
          <div class="kit__canvas">
            <span class="kit__ruler is-top" />
            <span class="kit__ruler is-left" />
            <div class="kit__stage">
              <div
                class="kit__box"
                :style="{
                  '--box-x': box.x / 4,
                  '--box-y': box.y / 4,
                  '--box-w': box.w / 4,
                  '--box-h': box.h / 4,
                }"
              >
                <i /><i /><i /><i />
              </div>
            </div>
            <div class="kit__minimap">
              <b :style="{ '--box-x': box.x / 4, '--box-y': box.y / 4 }" />
            </div>
          </div>
          <div class="kit__panel">
            <div v-for="[name, value] in [['X', box.x], ['Y', box.y], ['W', box.w], ['H', box.h]]" :key="name" class="kit__field">
              <span>{{ name }}</span><code>{{ value }}</code>
            </div>
            <WelcomeDemoChip icon="lucide:undo-2" :label="`history · ${move + 1}`" mono state="done" />
          </div>
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.bg {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-3);
}

.bg__canvas {
  position: relative;
  inline-size: 100%;
  block-size: calc(var(--xh-space-8) * 5);
  overflow: hidden;
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-page);
}

.bg__canvas i {
  position: absolute;
  inline-size: 60%;
  aspect-ratio: 1;
  border-radius: var(--xh-shape-circle);
  filter: blur(var(--xh-space-6));
  opacity: 0.7;
  animation: bg-drift 7s ease-in-out infinite alternate;
}

.bg__canvas i:nth-child(1) {
  inset-block-start: -30%;
  inset-inline-start: -10%;
  background-color: var(--xh-fg-success);
}

.bg__canvas i:nth-child(2) {
  inset-block-end: -40%;
  inset-inline-end: -10%;
  background-color: var(--xh-fg-info);
  animation-duration: 9s;
}

.bg__canvas i:nth-child(3) {
  inset-block-start: 10%;
  inset-inline-start: 35%;
  inline-size: 40%;
  background-color: var(--xh-fg-warning);
  animation-duration: 11s;
}

@keyframes bg-drift {
  to {
    transform: translate(18%, 12%) scale(1.15);
  }
}

.bg__dot {
  position: absolute;
  inset-block-end: -5%;
  inset-inline-start: calc(var(--dot) * 5.4%);
  inline-size: var(--xh-space-1);
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-circle);
  background-color: var(--xh-bg-surface);
  animation: bg-rise 4s linear infinite;
  animation-delay: calc(var(--dot) * -0.37s);
}

@keyframes bg-rise {
  to {
    opacity: 0;
    transform: translateY(calc(var(--xh-space-8) * -5));
  }
}

.bg__facts {
  display: flex;
  gap: var(--xh-space-1_5);
}

.sound {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-4);
}

.sound__wave {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1);
  block-size: calc(var(--xh-space-8) * 2.6);
}

.sound__wave i {
  inline-size: var(--xh-space-1_5);
  block-size: 12%;
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-fg-success);
  transition: block-size var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong);
  transition-delay: calc(var(--xh-motion-duration-micro) * 0.12 * var(--wave-order));
}

.sound__wave.is-playing i {
  block-size: var(--wave);
}

.sound__names {
  display: flex;
  gap: var(--xh-space-1_5);
}

.kit {
  display: grid;
  grid-template-columns: minmax(0, 1fr) calc(var(--xh-space-8) * 3.4);
  gap: var(--xh-space-2);
}

.kit__canvas {
  position: relative;
  block-size: calc(var(--xh-space-8) * 6);
  overflow: hidden;
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
}

.kit__ruler {
  position: absolute;
  background-color: var(--xh-bg-subtle-opaque);
  background-image: repeating-linear-gradient(
    var(--ruler-direction),
    var(--xh-border-strong) 0 1px,
    transparent 1px var(--xh-space-2)
  );
}

.kit__ruler.is-top {
  --ruler-direction: to right;

  inset-block-start: 0;
  inset-inline: var(--xh-space-3) 0;
  block-size: var(--xh-space-3);
}

.kit__ruler.is-left {
  --ruler-direction: to bottom;

  inset-block: var(--xh-space-3) 0;
  inset-inline-start: 0;
  inline-size: var(--xh-space-3);
}

.kit__stage {
  position: absolute;
  inset: var(--xh-space-3) 0 0 var(--xh-space-3);
  background-image: radial-gradient(var(--xh-border-default) 1px, transparent 1px);
  background-size: var(--xh-space-3) var(--xh-space-3);
}

.kit__box {
  position: absolute;
  inset-block-start: calc(var(--xh-space-1) * var(--box-y));
  inset-inline-start: calc(var(--xh-space-1) * var(--box-x));
  inline-size: calc(var(--xh-space-1) * var(--box-w));
  block-size: calc(var(--xh-space-1) * var(--box-h));
  border: 2px solid var(--xh-fg-brand);
  border-radius: var(--xh-shape-inset);
  background-color: color-mix(in oklab, var(--xh-fg-brand) 12%, transparent);
  transition:
    inset-block-start var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong),
    inset-inline-start var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong),
    inline-size var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong),
    block-size var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong);
}

.kit__box i {
  position: absolute;
  inline-size: var(--xh-space-1_5);
  block-size: var(--xh-space-1_5);
  border: 1px solid var(--xh-fg-brand);
  background-color: var(--xh-bg-surface);
}

.kit__box i:nth-child(1) {
  inset-block-start: calc(var(--xh-space-1) * -1);
  inset-inline-start: calc(var(--xh-space-1) * -1);
}

.kit__box i:nth-child(2) {
  inset-block-start: calc(var(--xh-space-1) * -1);
  inset-inline-end: calc(var(--xh-space-1) * -1);
}

.kit__box i:nth-child(3) {
  inset-block-end: calc(var(--xh-space-1) * -1);
  inset-inline-start: calc(var(--xh-space-1) * -1);
}

.kit__box i:nth-child(4) {
  inset-block-end: calc(var(--xh-space-1) * -1);
  inset-inline-end: calc(var(--xh-space-1) * -1);
}

.kit__minimap {
  position: absolute;
  inset-block-end: var(--xh-space-1_5);
  inset-inline-end: var(--xh-space-1_5);
  inline-size: calc(var(--xh-space-8) * 1.6);
  block-size: var(--xh-space-8);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-inset);
  background-color: var(--xh-bg-surface);
}

.kit__minimap b {
  position: absolute;
  inset-block-start: calc(var(--xh-space-0_5) * var(--box-y) / 4);
  inset-inline-start: calc(var(--xh-space-0_5) * var(--box-x) / 4);
  inline-size: 34%;
  block-size: 34%;
  border-radius: var(--xh-shape-inset);
  background-color: color-mix(in oklab, var(--xh-fg-brand) 40%, transparent);
  transition:
    inset-block-start var(--xh-motion-duration-move) var(--xh-motion-ease-enter),
    inset-inline-start var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.kit__panel {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1_5);
  padding: var(--xh-space-2);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
  font-size: var(--xh-font-size-sm);
}

.kit__field {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: var(--xh-space-0_5) var(--xh-space-1_5);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-inset);
  color: var(--xh-fg-muted);
}

.kit__field code {
  color: var(--xh-fg-default);
  font-family: var(--xh-font-family-mono);
  font-variant-numeric: tabular-nums;
}
</style>
