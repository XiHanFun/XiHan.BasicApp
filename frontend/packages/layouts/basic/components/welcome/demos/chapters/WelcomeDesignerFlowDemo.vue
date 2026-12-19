<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { CodeLine } from '../kit'
import { onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { Icon } from '~/iconify'
import { useDemoSteps, WelcomeDemoChip, WelcomeDemoCode, WelcomeDemoScene } from '../kit'

/**
 * 欢迎页演示：流程设计器。拖出节点连成审批流并自动布局；节点与引擎活动一一对应、发布即可运行；实例按节点状态着色
 */
defineOptions({ name: 'WelcomeDesignerFlowDemo' })

const NODES = [
  { icon: 'lucide:play', type: 'Start', offset: -2 },
  { icon: 'lucide:user-check', type: 'Task', offset: 3 },
  { icon: 'lucide:split', type: 'Gateway', offset: -3 },
  { icon: 'lucide:users', type: 'Task', offset: 2 },
  { icon: 'lucide:flag', type: 'End', offset: -1 },
]
const DEFINITION: CodeLine[] = [
  [
    ['', '{ '],
    ['str', '"type"'],
    ['', ': '],
    ['str', '"StartEvent"'],
    ['', ' },'],
  ],
  [
    ['', '{ '],
    ['str', '"type"'],
    ['', ': '],
    ['str', '"UserTask"'],
    ['', ', '],
    ['str', '"assignee"'],
    ['', ': '],
    ['str', '"manager"'],
    ['', ' },'],
  ],
  [
    ['', '{ '],
    ['str', '"type"'],
    ['', ': '],
    ['str', '"ExclusiveGateway"'],
    ['', ', '],
    ['str', '"when"'],
    ['', ': '],
    ['str', '"days > 3"'],
    ['', ' },'],
  ],
  [
    ['', '{ '],
    ['str', '"type"'],
    ['', ': '],
    ['str', '"UserTask"'],
    ['', ', '],
    ['str', '"assignee"'],
    ['', ': '],
    ['str', '"role:hr"'],
    ['', ' },'],
  ],
  [
    ['', '{ '],
    ['str', '"type"'],
    ['', ': '],
    ['str', '"EndEvent"'],
    ['', ' }'],
  ],
]

const steps = useDemoSteps('designers', ['flow_canvas', 'flow_engine', 'flow_trace'])
const phase = ref(0)
const placed = ref(0)
const laidOut = ref(false)
const mapped = ref(-1)
const published = ref(false)
/** 第三幕：实例走到第几个节点 */
const reached = ref(-1)

/** 第 n 个节点的着色：第二幕只标出正在对应定义的那个，第三幕按实例走到哪分已完成、当前与未到 */
function stateOf(n: number): 'current' | 'done' | 'idle' | 'pending' {
  if (phase.value < 2) {
    return phase.value === 1 && n === mapped.value
      ? 'current'
      : 'idle'
  }
  if (n < reached.value)
    return 'done'
  return n === reached.value
    ? 'current'
    : 'pending'
}

const loop = useSequence(async (wait) => {
  phase.value = 0
  placed.value = 0
  laidOut.value = false
  mapped.value = -1
  published.value = false
  reached.value = -1
  await wait(400)
  for (let n = 1; n <= NODES.length; n++) {
    placed.value = n
    await wait(480)
  }
  await wait(500)
  laidOut.value = true
  await wait(1400)
  phase.value = 1
  for (let n = 0; n < NODES.length; n++) {
    mapped.value = n
    await wait(560)
  }
  published.value = true
  await wait(1300)
  phase.value = 2
  for (let n = 0; n <= 3; n++) {
    reached.value = n
    await wait(900)
  }
  await wait(1200)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <div class="flow">
      <div class="flow__canvas" :class="{ 'is-laid': laidOut }">
        <template v-for="(node, n) in NODES" :key="n">
          <span v-if="n > 0" class="flow__edge" :class="{ 'is-drawn': n < placed, 'is-done': phase === 2 && n <= reached }" />
          <span
            class="flow__node"
            :class="[`is-${stateOf(n)}`, { 'is-placed': n < placed }]"
            :style="{ '--node-offset': node.offset }"
          >
            <Icon :icon="node.icon" />
            <small>{{ node.type }}</small>
          </span>
        </template>
      </div>
      <div class="flow__panel">
        <template v-if="phase === 0">
          <WelcomeDemoChip icon="lucide:mouse-pointer-2" label="drag · connect" mono tone="warning" :state="placed > 0 ? 'on' : 'idle'" />
          <WelcomeDemoChip icon="lucide:layout-template" label="auto layout" mono tone="warning" :state="laidOut ? 'on' : 'idle'" />
        </template>
        <template v-else-if="phase === 1">
          <WelcomeDemoCode :lines="DEFINITION" :mark="mapped" />
          <WelcomeDemoChip icon="lucide:rocket" label="published · v3" mono tone="success" :state="published ? 'on' : 'off'" />
        </template>
        <template v-else>
          <WelcomeDemoChip icon="lucide:circle-check" label="done" mono tone="success" state="done" />
          <WelcomeDemoChip icon="lucide:loader" label="in progress" mono state="on" />
          <WelcomeDemoChip icon="lucide:circle-dashed" label="pending" mono state="idle" />
        </template>
      </div>
    </div>
  </WelcomeDemoScene>
</template>

<style scoped>
.flow {
  display: flex;
  flex-direction: column;
  justify-content: center;
  gap: var(--xh-space-4);
  block-size: 100%;
}

.flow__canvas {
  display: flex;
  align-items: center;
  justify-content: center;
  padding: var(--xh-space-5) var(--xh-space-2);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
  background-image: radial-gradient(var(--xh-border-default) 1px, transparent 1px);
  background-size: var(--xh-space-3) var(--xh-space-3);
}

.flow__node {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-0_5);
  padding: var(--xh-space-1_5);
  border: 1px solid var(--xh-border-strong);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface);
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-md);
  opacity: 0;
  transform: translateY(calc(var(--xh-space-2) * var(--node-offset))) scale(0.6);
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong),
    border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.flow__node small {
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
  transform: scale(0.85);
}

.flow__node.is-placed {
  opacity: 1;
  transform: translateY(calc(var(--xh-space-2) * var(--node-offset)));
}

.flow__canvas.is-laid .flow__node.is-placed {
  transform: none;
}

.flow__node.is-current {
  border-color: var(--xh-fg-brand);
  background-color: color-mix(in oklab, var(--xh-fg-brand) 14%, var(--xh-bg-surface));
  color: var(--xh-fg-brand);
  box-shadow: 0 0 0 2px color-mix(in oklab, var(--xh-fg-brand) 25%, transparent);
}

.flow__node.is-done {
  border-color: var(--xh-fg-success);
  color: var(--xh-fg-success);
}

.flow__node.is-pending {
  opacity: 0.45;
}

.flow__edge {
  flex: 1;
  max-inline-size: var(--xh-space-5);
  block-size: 2px;
  background-color: var(--xh-border-strong);
  transform: scaleX(0);
  transform-origin: left center;
  transition:
    transform var(--xh-motion-duration-move) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.flow__edge.is-drawn {
  transform: none;
}

.flow__edge.is-done {
  background-color: var(--xh-fg-success);
}

.flow__panel {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: center;
  gap: var(--xh-space-2);
  min-block-size: calc(var(--xh-space-8) * 3.4);
}

.flow__panel > :deep(.demo-code) {
  inline-size: 100%;
}
</style>
