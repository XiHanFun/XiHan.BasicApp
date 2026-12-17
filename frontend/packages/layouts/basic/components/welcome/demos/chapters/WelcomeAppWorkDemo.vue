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
 * 欢迎页演示：审批中心与 AI 助手
 *
 * 对话里的话用骨架条代替，只演示流式出字、引用知识库与调用工具的过程
 */
defineOptions({ name: 'WelcomeAppWorkDemo' })

const NODES = [
  { icon: 'lucide:send', name: 'submit' },
  { icon: 'lucide:user-check', name: 'manager' },
  { icon: 'lucide:users', name: 'finance' },
  { icon: 'lucide:flag', name: 'done' },
]
const ACTIONS = [
  { icon: 'lucide:check', name: 'approve' },
  { icon: 'lucide:undo-2', name: 'return' },
  { icon: 'lucide:arrow-right-left', name: 'transfer' },
  { icon: 'lucide:user-plus', name: 'add signer' },
  { icon: 'lucide:bell-ring', name: 'urge' },
]
const ANSWER = [92, 78, 86, 54]

const steps = useDemoSteps('app', ['approvals', 'ai'])
const phase = ref(0)
const node = ref(0)
const action = ref(-1)
/** 第二幕：问了没有、答到第几行、调工具与引用到哪一步 */
const asked = ref(false)
const answered = ref(0)
const tool = ref<'called' | 'done' | 'idle'>('idle')

const loop = useSequence(async (wait) => {
  phase.value = 0
  node.value = 0
  action.value = -1
  await wait(700)
  for (let n = 0; n < ACTIONS.length; n++) {
    action.value = n
    if (n === 0)
      node.value = 1
    await wait(620)
  }
  node.value = 3
  await wait(1200)
  phase.value = 1
  asked.value = false
  answered.value = 0
  tool.value = 'idle'
  await wait(500)
  asked.value = true
  await wait(800)
  tool.value = 'called'
  await wait(1000)
  tool.value = 'done'
  for (let n = 1; n <= ANSWER.length; n++) {
    answered.value = n
    await wait(450)
  }
  await wait(1600)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="approval">
          <div class="approval__flow">
            <template v-for="(item, n) in NODES" :key="item.name">
              <span v-if="n > 0" class="approval__link" :class="{ 'is-on': n <= node }" />
              <WelcomeDemoChip
                :icon="item.icon"
                :label="item.name"
                mono
                :tone="n === NODES.length - 1 ? 'success' : 'brand'"
                :state="n < node ? 'done' : n === node ? 'on' : 'idle'"
              />
            </template>
          </div>
          <WelcomeDemoCard icon="lucide:file-text" title="leave-request #2026-118" active>
            <span class="approval__line" />
            <span class="approval__line is-short" />
            <div class="approval__actions">
              <WelcomeDemoChip
                v-for="(item, n) in ACTIONS"
                :key="item.name"
                :icon="item.icon"
                :label="item.name"
                mono
                tone="info"
                :state="n === action ? 'on' : n < action ? 'done' : 'idle'"
              />
            </div>
          </WelcomeDemoCard>
        </div>
      </template>
      <template #p1>
        <div class="chat">
          <div class="chat__bubble is-user" :class="{ 'is-shown': asked }">
            <span /><span class="is-short" />
          </div>
          <div class="chat__tool" :class="{ 'is-shown': tool !== 'idle' }">
            <WelcomeDemoChip icon="lucide:book-open" label="kb · employee-handbook" mono tone="info" state="done" />
            <WelcomeDemoChip
              :icon="tool === 'done' ? 'lucide:check' : 'lucide:loader'"
              label="tool · workflow.tasks.list"
              mono
              :tone="tool === 'done' ? 'success' : 'warning'"
              state="on"
            />
          </div>
          <div class="chat__bubble is-bot" :class="{ 'is-shown': answered > 0 }">
            <Icon icon="lucide:bot-message-square" class="chat__avatar" />
            <span
              v-for="(width, n) in ANSWER"
              :key="n"
              class="chat__words"
              :class="{ 'is-typed': n < answered }"
              :style="{ '--words': `${width}%` }"
            />
          </div>
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.approval {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-4);
}

.approval > :last-child {
  inline-size: 92%;
}

.approval__flow {
  display: flex;
  align-items: center;
}

.approval__link {
  inline-size: var(--xh-space-5);
  block-size: 2px;
  background-color: var(--xh-border-default);
  transition: background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.approval__link.is-on {
  background-color: var(--xh-fg-brand);
}

.approval__line {
  inline-size: 80%;
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}

.approval__line.is-short {
  inline-size: 50%;
}

.approval__actions {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-1);
  margin-block-start: var(--xh-space-1_5);
}

.chat {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.chat__bubble {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1_5);
  padding: var(--xh-space-2_5) var(--xh-space-3);
  border-radius: var(--xh-shape-surface);
  opacity: 0;
  transform: translateY(var(--xh-space-2));
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.chat__bubble.is-shown {
  opacity: 1;
  transform: none;
}

.chat__bubble.is-user {
  align-self: flex-end;
  inline-size: 52%;
  background-color: var(--xh-bg-brand);
}

.chat__bubble.is-user span {
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: color-mix(in oklab, var(--xh-fg-on-brand) 75%, transparent);
}

.chat__bubble.is-user .is-short {
  inline-size: 60%;
}

.chat__bubble.is-bot {
  position: relative;
  align-self: flex-start;
  inline-size: 76%;
  padding-inline-start: calc(var(--xh-space-8) + var(--xh-space-1));
  border: 1px solid var(--xh-border-default);
  background-color: var(--xh-bg-surface-raised);
}

.chat__avatar {
  position: absolute;
  inset-block-start: var(--xh-space-2_5);
  inset-inline-start: var(--xh-space-3);
  color: var(--xh-fg-brand);
  font-size: var(--xh-font-size-xl);
}

.chat__words {
  inline-size: 0;
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
  transition: inline-size var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter);
}

.chat__words.is-typed {
  inline-size: var(--words);
}

.chat__tool {
  display: flex;
  justify-content: center;
  gap: var(--xh-space-1_5);
  opacity: 0;
  transition: opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.chat__tool.is-shown {
  opacity: 1;
}
</style>
