<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { useDemoSteps, WelcomeDemoCard, WelcomeDemoChip, WelcomeDemoScene, WelcomeDemoSwap } from '../kit'

/**
 * 欢迎页演示：框架的微内核、能力图谱与执行管道
 *
 * 内核只装四样契约、能力包按需引用；启动前按图谱求解，缺能力当场报出；一次调用依次走过十一个阶段
 */
defineOptions({ name: 'WelcomeFrameworkKernelDemo' })

const CONTRACTS = [
  'Host',
  'CapabilityGraph',
  'Pipeline',
  'Operations',
]
const PACKAGES = [
  'Security',
  'MultiTenancy',
  'Caching',
  'Messaging',
  'Workflow',
  'AI',
]
const GRAPH = [
  {
    from: 'Identity',
    needs: ['Security', 'Caching'],
    ok: true,
  },
  {
    from: 'Tenancy',
    needs: ['Persistence'],
    ok: true,
  },
  {
    from: 'Workflow',
    needs: ['Messaging', 'Scheduling'],
    ok: true,
  },
  {
    from: 'Reporting',
    needs: ['Charts'],
    ok: false,
  },
]
const STAGES = [
  'Ingress',
  'Observe',
  'Resilience',
  'Authenticate',
  'Tenant',
  'Authorize',
  'Validate',
  'Idempotency',
  'Transaction',
  'Handle',
  'Egress',
]

const steps = useDemoSteps('framework', ['microkernel', 'capability_graph', 'pipeline'])
const phase = ref(0)
/** 第一幕：内核里亮起几样契约、引用了几个能力包 */
const contracts = ref(0)
const referenced = ref(0)
/** 第二幕：求解到第几条依赖 */
const resolved = ref(0)
/** 第三幕：请求走到第几个阶段 */
const stage = ref(-1)

const loop = useSequence(async (wait) => {
  phase.value = 0
  contracts.value = 0
  referenced.value = 0
  await wait(500)
  for (let n = 1; n <= CONTRACTS.length; n++) {
    contracts.value = n
    await wait(320)
  }
  for (let n = 1; n <= 3; n++) {
    referenced.value = n
    await wait(520)
  }
  await wait(1100)
  phase.value = 1
  resolved.value = 0
  await wait(700)
  for (let n = 1; n <= GRAPH.length; n++) {
    resolved.value = n
    await wait(650)
  }
  await wait(1500)
  phase.value = 2
  stage.value = -1
  await wait(700)
  for (let n = 0; n <= STAGES.length; n++) {
    stage.value = n
    await wait(280)
  }
  await wait(1600)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="kernel">
          <WelcomeDemoCard class="kernel__core" icon="lucide:cpu" title="XiHan.Framework.Kernel" active>
            <div class="kernel__chips">
              <WelcomeDemoChip
                v-for="(name, n) in CONTRACTS"
                :key="name"
                :label="name"
                mono
                :state="n < contracts ? 'on' : 'off'"
              />
            </div>
          </WelcomeDemoCard>
          <div class="kernel__packages">
            <WelcomeDemoChip
              v-for="(name, n) in PACKAGES"
              :key="name"
              :label="`+ ${name}`"
              icon="lucide:package"
              mono
              tone="info"
              :state="n < referenced ? 'on' : 'off'"
            />
          </div>
        </div>
      </template>
      <template #p1>
        <div class="graph">
          <div
            v-for="(row, n) in GRAPH"
            :key="row.from"
            class="graph__row"
            :class="{ 'is-shown': n < resolved }"
          >
            <WelcomeDemoChip :label="row.from" mono state="done" />
            <span class="graph__arrow">→</span>
            <WelcomeDemoChip
              v-for="need in row.needs"
              :key="need"
              :label="need"
              mono
              :tone="row.ok ? 'success' : 'danger'"
              :state="n < resolved ? 'on' : 'idle'"
            />
            <WelcomeDemoChip
              class="graph__verdict"
              :icon="row.ok ? 'lucide:check' : 'lucide:x'"
              :label="row.ok ? 'resolved' : 'missing'"
              mono
              :tone="row.ok ? 'success' : 'danger'"
              :state="n < resolved ? 'on' : 'off'"
            />
          </div>
          <div class="graph__fail" :class="{ 'is-shown': resolved >= GRAPH.length }">
            <WelcomeDemoChip icon="lucide:octagon-alert" label="startup aborted: capability 'Charts' missing" mono tone="danger" state="on" />
          </div>
        </div>
      </template>
      <template #p2>
        <div class="pipe">
          <WelcomeDemoChip
            class="pipe__request"
            icon="lucide:send"
            label="POST /api/users"
            mono
            :state="stage >= 0 ? 'on' : 'idle'"
          />
          <ol class="pipe__stages">
            <li v-for="(name, n) in STAGES" :key="name">
              <WelcomeDemoChip
                :label="`${n + 1}. ${name}`"
                mono
                :state="n < stage ? 'done' : n === stage ? 'on' : 'idle'"
              />
            </li>
          </ol>
          <WelcomeDemoChip
            class="pipe__response"
            icon="lucide:check"
            label="201 Created"
            mono
            tone="success"
            :state="stage >= STAGES.length ? 'on' : 'off'"
          />
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.kernel {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-5);
}

.kernel__core {
  inline-size: 78%;
}

.kernel__chips,
.kernel__packages {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--xh-space-1_5);
}

.kernel__packages {
  inline-size: 92%;
}

.graph {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2_5);
}

.graph__row {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1_5);
  opacity: 0.35;
  transition: opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.graph__row.is-shown {
  opacity: 1;
}

.graph__arrow {
  color: var(--xh-fg-subtle);
}

.graph__verdict {
  margin-inline-start: auto;
}

.graph__fail {
  display: flex;
  justify-content: center;
  margin-block-start: var(--xh-space-2);
  opacity: 0;
  transform: translateY(var(--xh-space-2));
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.graph__fail.is-shown {
  opacity: 1;
  transform: none;
}

.pipe {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-3);
}

.pipe__stages {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: var(--xh-space-1_5);
  inline-size: 100%;
  margin: 0;
  padding: 0;
  list-style: none;
}

.pipe__stages :deep(.demo-chip) {
  justify-content: center;
  inline-size: 100%;
}
</style>
