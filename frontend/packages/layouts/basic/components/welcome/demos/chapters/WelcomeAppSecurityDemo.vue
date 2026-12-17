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
 * 欢迎页演示：层层把关的安全防护、按 TraceId 串起来的全链路审计
 */
defineOptions({ name: 'WelcomeAppSecurityDemo' })

const REQUESTS = [
  {
    source: '10.0.4.21',
    path: 'GET /api/users',
    verdict: 'allow',
    icon: 'lucide:check',
    tone: 'success',
  },
  {
    source: '203.0.113.9',
    path: 'POST /api/auth/login ×6',
    verdict: 'throttle',
    icon: 'lucide:timer',
    tone: 'warning',
  },
  {
    source: '198.51.100.7',
    path: 'GET /api/admin',
    verdict: 'block',
    icon: 'lucide:ban',
    tone: 'danger',
  },
  {
    source: '10.0.4.21',
    path: 'DELETE /api/users/u_102',
    verdict: 'step-up',
    icon: 'lucide:fingerprint',
    tone: 'info',
  },
] as const
const TRAIL = [
  { icon: 'lucide:globe', kind: 'access', text: 'PUT /api/users/u_101 · 200 · 18 ms' },
  { icon: 'lucide:play', kind: 'operation', text: 'users.update · lin.xiao' },
  { icon: 'lucide:git-compare', kind: 'change', text: 'phone 138…8000 → 139…6100' },
  { icon: 'lucide:shield-check', kind: 'permission', text: 'grant identity.users.delete' },
]

const steps = useDemoSteps('app', ['protection', 'auditing'])
const phase = ref(0)
const judged = ref(0)
const traced = ref(0)

const loop = useSequence(async (wait) => {
  phase.value = 0
  judged.value = 0
  await wait(500)
  for (let n = 1; n <= REQUESTS.length; n++) {
    judged.value = n
    await wait(900)
  }
  await wait(1200)
  phase.value = 1
  traced.value = 0
  await wait(700)
  for (let n = 1; n <= TRAIL.length; n++) {
    traced.value = n
    await wait(750)
  }
  await wait(1800)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="guard">
          <div
            v-for="(item, n) in REQUESTS"
            :key="item.path"
            class="guard__row"
            :class="{ 'is-shown': n < judged }"
          >
            <code class="guard__source">{{ item.source }}</code>
            <code class="guard__path">{{ item.path }}</code>
            <WelcomeDemoChip :icon="item.icon" :label="item.verdict" mono :tone="item.tone" :state="n < judged ? 'on' : 'off'" />
          </div>
          <div class="guard__layers">
            <WelcomeDemoChip icon="lucide:filter" label="access policies" mono state="done" />
            <WelcomeDemoChip icon="lucide:gauge" label="sign-in throttling" mono state="done" />
            <WelcomeDemoChip icon="lucide:shield-ban" label="auto block" mono state="done" />
          </div>
        </div>
      </template>
      <template #p1>
        <div class="trail">
          <WelcomeDemoChip icon="lucide:fingerprint" label="TraceId 7f3a9c2e…" mono tone="info" state="on" />
          <ol class="trail__list">
            <li v-for="(item, n) in TRAIL" :key="item.kind" :class="{ 'is-shown': n < traced }">
              <span class="trail__icon"><Icon :icon="item.icon" /></span>
              <WelcomeDemoCard :title="item.kind" :active="n === traced - 1">
                <code>{{ item.text }}</code>
              </WelcomeDemoCard>
            </li>
          </ol>
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.guard {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
}

.guard__row {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1.8fr) auto;
  align-items: center;
  gap: var(--xh-space-2);
  padding: var(--xh-space-1_5) var(--xh-space-2_5);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
  opacity: 0.35;
  transform: translateX(calc(var(--xh-space-3) * -1));
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong);
}

.guard__row.is-shown {
  opacity: 1;
  transform: none;
}

.guard__source {
  color: var(--xh-fg-subtle);
}

.guard__path {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.guard__layers {
  display: flex;
  justify-content: center;
  gap: var(--xh-space-1_5);
  margin-block-start: var(--xh-space-2);
}

.trail {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-3);
}

.trail__list {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1_5);
  inline-size: 88%;
  margin: 0;
  padding: 0;
  list-style: none;
}

.trail__list::before {
  content: '';
  position: absolute;
  inset-block: var(--xh-space-3);
  inset-inline-start: calc(var(--xh-space-3) - 1px);
  inline-size: 2px;
  background-color: var(--xh-border-default);
}

.trail__list li {
  position: relative;
  display: grid;
  grid-template-columns: var(--xh-space-6) minmax(0, 1fr);
  align-items: center;
  opacity: 0;
  transform: translateY(var(--xh-space-2));
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.trail__list li.is-shown {
  opacity: 1;
  transform: none;
}

.trail__icon {
  display: grid;
  place-items: center;
  inline-size: var(--xh-space-6);
  block-size: var(--xh-space-6);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-circle);
  background-color: var(--xh-bg-surface);
  color: var(--xh-fg-brand);
}

.trail__list code {
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
}
</style>
