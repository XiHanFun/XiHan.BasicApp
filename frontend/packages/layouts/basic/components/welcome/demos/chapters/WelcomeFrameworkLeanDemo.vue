<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { CodeLine } from '../kit'
import { onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { useDemoSteps, WelcomeDemoCard, WelcomeDemoChip, WelcomeDemoCode, WelcomeDemoScene, WelcomeDemoSwap } from '../kit'

/**
 * 欢迎页演示：零反射与 AOT、零依赖的默认实现、三级隔离的插件
 */
defineOptions({ name: 'WelcomeFrameworkLeanDemo' })

const PUBLISH: CodeLine[] = [
  [
    ['com', '$ '],
    ['fn', 'dotnet publish'],
    ['', ' -c Release -p:PublishAot=true'],
  ],
  [
    ['', '  Source generators → registrations, JSON schemas'],
  ],
  [
    ['', '  Reflection in kernel: '],
    ['num', '0'],
  ],
  [
    ['', '  Trimming assemblies…'],
  ],
  [
    ['str', '  ✓ Published native executable'],
  ],
]
const PROVIDERS = [
  { capability: 'Cache', fallback: 'InMemory', provider: 'Redis' },
  { capability: 'Queue', fallback: 'InProcess', provider: 'RabbitMQ' },
  { capability: 'Storage', fallback: 'FileSystem', provider: 'S3' },
  { capability: 'Vectors', fallback: 'InMemory', provider: 'Qdrant' },
]
const RINGS = [
  { name: 'In-process', icon: 'lucide:box', plugin: 'audit-export' },
  { name: 'Wasm', icon: 'lucide:shield', plugin: 'price-rules' },
  { name: 'Out-of-process', icon: 'lucide:container', plugin: 'crm-sync' },
]

const steps = useDemoSteps('framework', ['aot', 'defaults', 'plugins'])
const phase = ref(0)
const lines = ref(0)
const swapped = ref(0)
/** 第三幕：进程外那个插件的状态 */
const crash = ref<'down' | 'restarted' | 'running'>('running')

const loop = useSequence(async (wait) => {
  phase.value = 0
  lines.value = 0
  await wait(400)
  for (let n = 1; n <= PUBLISH.length; n++) {
    lines.value = n
    await wait(560)
  }
  await wait(1200)
  phase.value = 1
  swapped.value = 0
  await wait(900)
  for (let n = 1; n <= PROVIDERS.length; n++) {
    swapped.value = n
    await wait(620)
  }
  await wait(1200)
  phase.value = 2
  crash.value = 'running'
  await wait(1300)
  crash.value = 'down'
  await wait(1400)
  crash.value = 'restarted'
  await wait(1600)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="aot">
          <WelcomeDemoCode :lines="PUBLISH" :shown="lines" :mark="lines - 1" />
          <div class="aot__badges">
            <WelcomeDemoChip icon="lucide:zap" label="Native AOT" mono tone="warning" :state="lines >= PUBLISH.length ? 'on' : 'idle'" />
            <WelcomeDemoChip icon="lucide:scan-eye" label="0 reflection" mono tone="success" :state="lines >= 3 ? 'on' : 'idle'" />
          </div>
        </div>
      </template>
      <template #p1>
        <div class="providers">
          <div v-for="(row, n) in PROVIDERS" :key="row.capability" class="providers__row">
            <span class="providers__name">{{ row.capability }}</span>
            <WelcomeDemoChip :label="row.fallback" mono :state="n < swapped ? 'off' : 'done'" tone="success" />
            <span class="providers__arrow" :class="{ 'is-on': n < swapped }">→</span>
            <WelcomeDemoChip :label="row.provider" icon="lucide:package-plus" mono tone="info" :state="n < swapped ? 'on' : 'off'" />
          </div>
          <code class="providers__hint">+ package + appsettings.json</code>
        </div>
      </template>
      <template #p2>
        <div class="rings">
          <WelcomeDemoCard icon="lucide:server" title="Host" tone="success" active>
            <WelcomeDemoChip icon="lucide:heart-pulse" label="healthy" mono tone="success" state="on" />
          </WelcomeDemoCard>
          <div class="rings__levels">
            <WelcomeDemoCard
              v-for="(ring, n) in RINGS"
              :key="ring.name"
              :icon="ring.icon"
              :title="ring.name"
              :tone="n === 2 && crash === 'down' ? 'danger' : 'info'"
              :active="n === 2"
            >
              <WelcomeDemoChip
                :label="ring.plugin"
                icon="lucide:puzzle"
                mono
                :tone="n === 2 && crash === 'down' ? 'danger' : 'success'"
                :state="n === 2 && crash === 'down' ? 'on' : 'done'"
              />
              <small v-if="n === 2" class="rings__state">{{ crash }}</small>
            </WelcomeDemoCard>
          </div>
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.aot {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.aot__badges {
  display: flex;
  justify-content: center;
  gap: var(--xh-space-2);
}

.providers {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2_5);
  padding-inline: var(--xh-space-4);
}

.providers__row {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1.2fr) auto minmax(0, 1.2fr);
  align-items: center;
  gap: var(--xh-space-2);
}

.providers__name {
  font-weight: var(--xh-font-weight-semibold);
}

.providers__arrow {
  color: var(--xh-fg-subtle);
  transition: color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.providers__arrow.is-on {
  color: var(--xh-fg-info);
}

.providers__hint {
  align-self: center;
  margin-block-start: var(--xh-space-2);
  color: var(--xh-fg-subtle);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
}

.rings {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-4);
}

.rings > :first-child {
  inline-size: 46%;
}

.rings__levels {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: var(--xh-space-2);
  inline-size: 100%;
}

.rings__state {
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
}
</style>
