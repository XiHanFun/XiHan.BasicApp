<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { CodeLine } from '../kit'
import { onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { DemoCard, DemoChip, DemoCode, DemoScene, DemoSwap, useDemoSteps } from '../kit'

/**
 * 欢迎页演示：审批工作流引擎、带发件箱的可靠消息、集群定时任务
 */
defineOptions({ name: 'WelcomeFrameworkAsyncDemo' })

const NODES = [
  { icon: 'lucide:play', name: 'Start' },
  { icon: 'lucide:users', name: 'Countersign 2/2' },
  { icon: 'lucide:split', name: 'Gateway' },
  { icon: 'lucide:user-check', name: 'Finance' },
  { icon: 'lucide:flag', name: 'End' },
]
const ACTIONS = [
  'add signer',
  'transfer',
  'return to starter',
  'simulate',
]
const TX: CodeLine[] = [
  [
    ['kw', 'BEGIN'],
  ],
  [
    ['kw', '  UPDATE '],
    ['type', 'orders'],
    ['', ' SET status = '],
    ['str', '\'paid\''],
  ],
  [
    ['kw', '  INSERT INTO '],
    ['type', 'outbox'],
    ['', ' ('],
    ['str', '\'order.paid\''],
    ['', ')'],
  ],
  [
    ['kw', 'COMMIT'],
  ],
]
const NODES_IN_CLUSTER = ['node-1', 'node-2', 'node-3']

const steps = useDemoSteps('framework', ['workflow', 'messaging', 'scheduling'])
const phase = ref(0)
const node = ref(-1)
const action = ref(-1)
const txLines = ref(0)
/** 第二幕：消息走到哪了 */
const delivery = ref<'delivered' | 'pending' | 'queued' | 'retry'>('pending')
const ticks = ref(0)
const leader = ref(-1)

const loop = useSequence(async (wait) => {
  phase.value = 0
  node.value = -1
  action.value = -1
  await wait(400)
  for (let n = 0; n < NODES.length; n++) {
    node.value = n
    await wait(480)
  }
  for (let n = 0; n < ACTIONS.length; n++) {
    action.value = n
    await wait(380)
  }
  await wait(900)
  phase.value = 1
  txLines.value = 0
  delivery.value = 'pending'
  await wait(500)
  for (let n = 1; n <= TX.length; n++) {
    txLines.value = n
    await wait(380)
  }
  delivery.value = 'queued'
  await wait(800)
  delivery.value = 'retry'
  await wait(900)
  delivery.value = 'delivered'
  await wait(1300)
  phase.value = 2
  ticks.value = 0
  leader.value = -1
  await wait(700)
  leader.value = 1
  for (let n = 1; n <= 3; n++) {
    ticks.value = n
    await wait(900)
  }
  await wait(700)
})

onMounted(loop.start)
</script>

<template>
  <DemoScene :steps="steps" :phase="phase">
    <DemoSwap :phase="phase">
      <template #p0>
        <div class="flow">
          <div class="flow__nodes">
            <template v-for="(item, n) in NODES" :key="item.name">
              <span v-if="n > 0" class="flow__link" :class="{ 'is-on': n <= node }" />
              <DemoChip
                :icon="item.icon"
                :label="item.name"
                mono
                :tone="n === NODES.length - 1 ? 'success' : 'brand'"
                :state="n < node ? 'done' : n === node ? 'on' : 'idle'"
              />
            </template>
          </div>
          <div class="flow__actions">
            <DemoChip
              v-for="(name, n) in ACTIONS"
              :key="name"
              :label="name"
              mono
              tone="info"
              :state="n <= action ? 'on' : 'off'"
            />
          </div>
        </div>
      </template>
      <template #p1>
        <div class="outbox">
          <DemoCard icon="lucide:database" title="one transaction" :active="txLines >= TX.length">
            <DemoCode :lines="TX" :shown="txLines" />
          </DemoCard>
          <div class="outbox__route">
            <DemoChip icon="lucide:inbox" label="outbox" mono :state="txLines >= TX.length ? 'done' : 'idle'" />
            <span>→</span>
            <DemoChip
              icon="lucide:send"
              label="order.paid"
              mono
              :tone="delivery === 'retry' ? 'warning' : 'info'"
              :state="delivery === 'pending' ? 'off' : 'on'"
            />
            <span>→</span>
            <DemoChip
              :icon="delivery === 'retry' ? 'lucide:rotate-cw' : 'lucide:check'"
              :label="delivery === 'retry' ? 'retry 1/5' : 'delivered'"
              mono
              :tone="delivery === 'retry' ? 'warning' : 'success'"
              :state="delivery === 'retry' || delivery === 'delivered' ? 'on' : 'off'"
            />
          </div>
        </div>
      </template>
      <template #p2>
        <div class="cluster">
          <DemoChip icon="lucide:calendar-clock" label="cron: 0 */5 * * * *" mono state="on" />
          <div class="cluster__nodes">
            <DemoCard
              v-for="(name, n) in NODES_IN_CLUSTER"
              :key="name"
              icon="lucide:server"
              :title="name"
              :active="n === leader"
              :muted="leader >= 0 && n !== leader"
            >
              <DemoChip
                v-if="n === leader"
                icon="lucide:crown"
                label="leader"
                mono
                tone="warning"
                state="on"
              />
              <code class="cluster__runs">{{ n === leader ? `runs: ${ticks}` : 'standby' }}</code>
            </DemoCard>
          </div>
        </div>
      </template>
    </DemoSwap>
  </DemoScene>
</template>

<style scoped>
.flow {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-5);
}

.flow__nodes {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: center;
  row-gap: var(--xh-space-2);
}

.flow__link {
  inline-size: var(--xh-space-4);
  block-size: 2px;
  background-color: var(--xh-border-default);
  transition: background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.flow__link.is-on {
  background-color: var(--xh-fg-brand);
}

.flow__actions {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--xh-space-1_5);
}

.outbox {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
}

.outbox__route {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: var(--xh-space-1_5);
  color: var(--xh-fg-subtle);
}

.cluster {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-4);
}

.cluster__nodes {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: var(--xh-space-2);
  inline-size: 100%;
}

.cluster__runs {
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
}
</style>
