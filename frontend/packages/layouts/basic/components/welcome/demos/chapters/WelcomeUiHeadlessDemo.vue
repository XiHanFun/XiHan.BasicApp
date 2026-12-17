<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { CodeLine } from '../kit'
import { onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { Icon } from '~/iconify'
import { useDemoSteps, WelcomeDemoCard, WelcomeDemoChip, WelcomeDemoCode, WelcomeDemoScene, WelcomeDemoSwap } from '../kit'

/**
 * 欢迎页演示：框架无关的无头内核、三端同一份合同、零第三方运行时依赖
 *
 * 一台开关状态机来回切换；Vue、React、Web Components 三端的开关跟着同步翻转
 */
defineOptions({ name: 'WelcomeUiHeadlessDemo' })

const TARGETS = [
  { icon: 'simple-icons:vuedotjs', name: 'Vue' },
  { icon: 'simple-icons:react', name: 'React' },
  { icon: 'simple-icons:webcomponentsdotorg', name: 'Web Components' },
]
const MANIFEST: CodeLine[] = [
  [
    ['', '{'],
  ],
  [
    ['str', '  "name"'],
    ['', ': '],
    ['str', '"@xihan-ui/vue"'],
    ['', ','],
  ],
  [
    ['str', '  "dependencies"'],
    ['', ': { '],
    ['str', '"@xihan-ui/headless"'],
    ['', ' },'],
  ],
  [
    ['str', '  "peerDependencies"'],
    ['', ': { '],
    ['str', '"vue"'],
    ['', ' }'],
  ],
  [
    ['', '}'],
  ],
]
const IN_HOUSE = [
  'dates',
  'positioning',
  'highlighting',
  'icons',
  'xlsx',
]

const steps = useDemoSteps('ui', ['headless', 'parity', 'zero_deps'])
const phase = ref(0)
const on = ref(false)
const fired = ref(0)
const checked = ref(0)

const loop = useSequence(async (wait) => {
  phase.value = 0
  on.value = false
  fired.value = 0
  await wait(700)
  for (let n = 1; n <= 4; n++) {
    on.value = !on.value
    fired.value = n
    await wait(900)
  }
  phase.value = 1
  await wait(800)
  for (let n = 0; n < 4; n++) {
    on.value = !on.value
    await wait(850)
  }
  phase.value = 2
  checked.value = 0
  await wait(800)
  for (let n = 1; n <= IN_HOUSE.length; n++) {
    checked.value = n
    await wait(380)
  }
  await wait(1600)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="machine">
          <div class="machine__states">
            <WelcomeDemoCard icon="lucide:circle" title="unchecked" :active="!on" :muted="on" />
            <WelcomeDemoChip icon="lucide:arrow-left-right" :label="`TOGGLE ×${fired}`" mono tone="info" state="on" />
            <WelcomeDemoCard icon="lucide:circle-check" title="checked" tone="success" :active="on" :muted="!on" />
          </div>
          <WelcomeDemoChip label="connectSwitch(machine) → { root, thumb, input }" mono state="done" />
          <WelcomeDemoChip label="role=&quot;switch&quot; · aria-checked · Space / Enter" mono tone="success" :state="fired > 0 ? 'on' : 'idle'" />
        </div>
      </template>
      <template #p1>
        <div class="parity">
          <WelcomeDemoCard v-for="target in TARGETS" :key="target.name" :title="target.name" active>
            <template #extra>
              <Icon :icon="target.icon" class="parity__logo" />
            </template>
            <span class="switch" :class="{ 'is-on': on }"><i /></span>
            <code class="parity__state">aria-checked="{{ on }}"</code>
          </WelcomeDemoCard>
          <WelcomeDemoChip class="parity__suite" icon="lucide:check-check" label="shared conformance suite" mono tone="success" state="on" />
        </div>
      </template>
      <template #p2>
        <div class="deps">
          <WelcomeDemoCode :lines="MANIFEST" />
          <div class="deps__chips">
            <WelcomeDemoChip
              v-for="(name, n) in IN_HOUSE"
              :key="name"
              :label="name"
              icon="lucide:check"
              mono
              tone="success"
              :state="n < checked ? 'on' : 'off'"
            />
          </div>
          <WelcomeDemoChip icon="lucide:package-check" label="third-party runtime deps: 0" mono tone="success" :state="checked >= IN_HOUSE.length ? 'on' : 'idle'" />
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.machine {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-4);
}

.machine__states {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr);
  align-items: center;
  gap: var(--xh-space-2);
  inline-size: 100%;
}

.parity {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: var(--xh-space-2);
}

.parity > :deep(.demo-card) {
  align-items: center;
  padding-block: var(--xh-space-4);
}

.parity__logo {
  margin-inline-start: auto;
  color: var(--xh-fg-muted);
}

.parity__state {
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
}

.parity__suite {
  grid-column: 1 / -1;
  justify-self: center;
  margin-block-start: var(--xh-space-2);
}

/* 三端渲染出来的同一枚开关 */
.switch {
  position: relative;
  display: block;
  inline-size: var(--xh-space-8);
  block-size: var(--xh-space-4);
  margin-block: var(--xh-space-2);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
  transition: background-color var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.switch i {
  position: absolute;
  inset-block-start: var(--xh-space-0_5);
  inset-inline-start: var(--xh-space-0_5);
  inline-size: var(--xh-space-3);
  block-size: var(--xh-space-3);
  border-radius: var(--xh-shape-circle);
  background-color: var(--xh-bg-surface);
  box-shadow: var(--xh-shadow-sm);
  transition: transform var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong);
}

.switch.is-on {
  background-color: var(--xh-bg-brand);
}

.switch.is-on i {
  transform: translateX(calc(var(--xh-space-8) - var(--xh-space-4)));
}

.deps {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-3);
}

.deps > :first-child {
  inline-size: 88%;
}

.deps__chips {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--xh-space-1_5);
}
</style>
