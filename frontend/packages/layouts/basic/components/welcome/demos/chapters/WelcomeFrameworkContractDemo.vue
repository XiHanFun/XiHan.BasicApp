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
 * 欢迎页演示：一份操作契约发布到多种协议、直接当 AI 工具调用、失败按调用方的语言说话
 *
 * 演示里的报错是几种语言的原文，本来就不随界面语言翻译
 */
defineOptions({ name: 'WelcomeFrameworkContractDemo' })

const CODE: CodeLine[] = [
  [
    ['', '['],
    ['type', 'Operation'],
    ['', '('],
    ['str', '"users.create"'],
    ['', ','],
  ],
  [
    ['', '  Expose = '],
    ['type', 'Expose'],
    ['', '.Http | '],
    ['type', 'Expose'],
    ['', '.Grpc | '],
    ['type', 'Expose'],
    ['', '.Mcp,'],
  ],
  [
    ['', '  Permission = '],
    ['str', '"identity.users.create"'],
    ['', ')]'],
  ],
  [
    ['kw', 'public sealed class '],
    ['type', 'CreateUser'],
  ],
  [
    ['', '  : '],
    ['type', 'IOperation'],
    ['', '<'],
    ['type', 'CreateUserRequest'],
    ['', ', '],
    ['type', 'UserDto'],
    ['', '>'],
  ],
]
const ENDPOINTS = [
  { icon: 'lucide:globe', protocol: 'HTTP', target: 'POST /api/users' },
  { icon: 'lucide:network', protocol: 'gRPC', target: 'Users.Create' },
  { icon: 'lucide:bot', protocol: 'MCP', target: 'tool users.create' },
  { icon: 'lucide:terminal', protocol: 'CLI', target: 'xihan users create' },
]
const TOOL: CodeLine[] = [
  [
    ['com', '// model → tool call'],
  ],
  [
    ['fn', 'users.create'],
    ['', '({ '],
  ],
  [
    ['', '  userName: '],
    ['str', '"lin.xiao"'],
    ['', ','],
  ],
  [
    ['', '  email: '],
    ['str', '"lin@acme.test"'],
  ],
  [
    ['', '})'],
  ],
]
const GUARDS = ['Authenticate', 'Authorize', 'Validate']
const MESSAGES = [
  { locale: 'zh-CN', text: '用户名“lin.xiao”已被占用' },
  { locale: 'en-US', text: 'User name “lin.xiao” is already taken' },
  { locale: 'ja-JP', text: 'ユーザー名「lin.xiao」は既に使われています' },
  { locale: 'de-DE', text: 'Benutzername „lin.xiao“ ist bereits vergeben' },
]

const steps = useDemoSteps('framework', ['protocols', 'ai_tools', 'errors'])
const phase = ref(0)
const lines = ref(0)
const published = ref(0)
const toolLines = ref(0)
const guarded = ref(0)
const done = ref(false)
const message = ref(0)

const loop = useSequence(async (wait) => {
  phase.value = 0
  lines.value = 0
  published.value = 0
  await wait(400)
  for (let n = 1; n <= CODE.length; n++) {
    lines.value = n
    await wait(260)
  }
  for (let n = 1; n <= ENDPOINTS.length; n++) {
    published.value = n
    await wait(420)
  }
  await wait(1300)
  phase.value = 1
  toolLines.value = 0
  guarded.value = 0
  done.value = false
  await wait(600)
  for (let n = 1; n <= TOOL.length; n++) {
    toolLines.value = n
    await wait(220)
  }
  for (let n = 1; n <= GUARDS.length; n++) {
    guarded.value = n
    await wait(420)
  }
  done.value = true
  await wait(1500)
  phase.value = 2
  for (let n = 0; n < MESSAGES.length; n++) {
    message.value = n
    await wait(1100)
  }
  await wait(400)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="contract">
          <WelcomeDemoCode :lines="CODE" :shown="lines" />
          <div class="contract__outs">
            <WelcomeDemoCard
              v-for="(out, n) in ENDPOINTS"
              :key="out.protocol"
              :icon="out.icon"
              :title="out.protocol"
              :active="n === published - 1"
              :muted="n >= published"
            >
              <code class="contract__target">{{ out.target }}</code>
            </WelcomeDemoCard>
          </div>
        </div>
      </template>
      <template #p1>
        <div class="tool">
          <WelcomeDemoCard icon="lucide:bot" title="MCP" tone="info" active>
            <WelcomeDemoCode :lines="TOOL" :shown="toolLines" />
          </WelcomeDemoCard>
          <div class="tool__guards">
            <WelcomeDemoChip
              v-for="(name, n) in GUARDS"
              :key="name"
              :label="name"
              icon="lucide:shield-check"
              mono
              tone="success"
              :state="n < guarded ? 'on' : 'idle'"
            />
          </div>
          <WelcomeDemoChip icon="lucide:check" label="201 · { id: &quot;u_7f3a&quot; }" mono tone="success" :state="done ? 'on' : 'off'" />
        </div>
      </template>
      <template #p2>
        <div class="error">
          <WelcomeDemoCard icon="lucide:circle-alert" title="409 Conflict" tone="danger" active>
            <code class="error__code">IDENTITY_CONFLICT_101</code>
            <Transition name="error-text" mode="out-in">
              <div :key="message" class="error__text">
                <WelcomeDemoChip :label="`Accept-Language: ${MESSAGES[message]!.locale}`" mono tone="info" state="on" />
                <p>{{ MESSAGES[message]!.text }}</p>
              </div>
            </Transition>
          </WelcomeDemoCard>
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.contract {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.contract__outs {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: var(--xh-space-2);
}

.contract__target,
.error__code {
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
}

.tool {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-3);
}

.tool > :first-child {
  inline-size: 80%;
}

.tool__guards {
  display: flex;
  gap: var(--xh-space-1_5);
}

.error {
  display: flex;
  justify-content: center;
}

.error > * {
  inline-size: 86%;
}

.error__text {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: var(--xh-space-2);
  margin-block-start: var(--xh-space-1);
}

.error__text p {
  margin: 0;
  color: var(--xh-fg-default);
  font-size: var(--xh-font-size-md);
}

.error-text-enter-active,
.error-text-leave-active {
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.error-text-enter-from,
.error-text-leave-to {
  opacity: 0;
  transform: translateY(var(--xh-space-1));
}
</style>
