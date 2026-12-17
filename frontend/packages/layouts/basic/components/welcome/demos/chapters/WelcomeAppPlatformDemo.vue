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
 * 欢迎页演示：操作即契约、多库与自动升级、插件与开放平台
 */
defineOptions({ name: 'WelcomeAppPlatformDemo' })

const BACKEND: CodeLine[] = [
  [
    ['', '['],
    ['type', 'Operation'],
    ['', '('],
    ['str', '"users.create"'],
    ['', ','],
  ],
  [
    ['', '  Expose = Http | Grpc | Mcp,'],
  ],
  [
    ['', '  Permission = '],
    ['str', '"identity.users.create"'],
    ['', ')]'],
  ],
]
const FRONTEND: CodeLine[] = [
  [
    ['kw', 'import '],
    ['', '{ users } '],
    ['kw', 'from '],
    ['str', '\'~/contracts\''],
  ],
  [
    ['kw', 'await '],
    ['', 'users.'],
    ['fn', 'create'],
    ['', '({ userName })'],
  ],
]
const DATABASES = [
  { icon: 'simple-icons:postgresql', name: 'PostgreSQL' },
  { icon: 'simple-icons:mysql', name: 'MySQL' },
  { icon: 'simple-icons:microsoftsqlserver', name: 'SQL Server' },
]
const SCHEMA = [
  'create table sys_user',
  'add column sys_user.passkey_id',
  'create index ux_sys_user_user_name',
  'record step · 6.0.0',
]
const PLUGIN_STEPS = [
  { icon: 'lucide:badge-check', label: 'verify signature' },
  { icon: 'lucide:list-checks', label: 'approve grants' },
  { icon: 'lucide:download', label: 'install' },
  { icon: 'lucide:container', label: 'run out-of-process' },
]

const steps = useDemoSteps('app', ['contract', 'database', 'plugins'])
const phase = ref(0)
const generated = ref(false)
const database = ref(0)
const applied = ref(0)
const installed = ref(0)

const loop = useSequence(async (wait) => {
  phase.value = 0
  generated.value = false
  await wait(1300)
  generated.value = true
  await wait(2300)
  phase.value = 1
  applied.value = 0
  for (let n = 0; n < DATABASES.length; n++) {
    database.value = n
    await wait(500)
  }
  for (let n = 1; n <= SCHEMA.length; n++) {
    applied.value = n
    await wait(480)
  }
  await wait(1100)
  phase.value = 2
  installed.value = 0
  await wait(700)
  for (let n = 1; n <= PLUGIN_STEPS.length; n++) {
    installed.value = n
    await wait(620)
  }
  await wait(1400)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="contract">
          <WelcomeDemoCard icon="simple-icons:dotnet" title="backend · operation" active>
            <WelcomeDemoCode :lines="BACKEND" />
          </WelcomeDemoCard>
          <div class="contract__bridge">
            <WelcomeDemoChip icon="lucide:file-json" label="contracts export → openapi.json" mono :state="generated ? 'done' : 'on'" />
            <Icon icon="lucide:arrow-down" />
          </div>
          <WelcomeDemoCard icon="simple-icons:typescript" title="frontend · generated client" tone="success" :active="generated" :muted="!generated">
            <WelcomeDemoCode :lines="FRONTEND" :shown="generated ? FRONTEND.length : 0" />
          </WelcomeDemoCard>
        </div>
      </template>
      <template #p1>
        <div class="db">
          <div class="db__engines">
            <WelcomeDemoCard
              v-for="(item, n) in DATABASES"
              :key="item.name"
              :icon="item.icon"
              :title="item.name"
              :active="n === database"
            />
          </div>
          <WelcomeDemoCard icon="lucide:history" title="schema upgrade" tone="success">
            <div v-for="(line, n) in SCHEMA" :key="line" class="db__step" :class="{ 'is-done': n < applied }">
              <Icon :icon="n < applied ? 'lucide:check' : 'lucide:circle-dashed'" />
              <code>{{ line }}</code>
            </div>
          </WelcomeDemoCard>
        </div>
      </template>
      <template #p2>
        <div class="plugin">
          <WelcomeDemoCard icon="lucide:package" title="crm-sync.xhplugin" :active="installed >= PLUGIN_STEPS.length">
            <div class="plugin__steps">
              <WelcomeDemoChip
                v-for="(item, n) in PLUGIN_STEPS"
                :key="item.label"
                :icon="item.icon"
                :label="item.label"
                mono
                tone="success"
                :state="n < installed ? 'on' : 'idle'"
              />
            </div>
          </WelcomeDemoCard>
          <div class="plugin__open">
            <WelcomeDemoChip icon="lucide:key-square" label="OAuth 2.0 / OIDC" mono tone="info" state="done" />
            <WelcomeDemoChip icon="lucide:webhook" label="signed webhooks" mono tone="info" state="done" />
            <WelcomeDemoChip icon="lucide:file-key" label="signed open API" mono tone="info" state="done" />
          </div>
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.contract {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
}

.contract__bridge {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: var(--xh-space-2);
  color: var(--xh-fg-subtle);
}

.db {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.db__engines {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: var(--xh-space-2);
}

.db__step {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1_5);
  color: var(--xh-fg-subtle);
  font-family: var(--xh-font-family-mono);
  transition: color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.db__step.is-done {
  color: var(--xh-fg-default);
}

.db__step.is-done svg {
  color: var(--xh-fg-success);
}

.plugin {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-4);
}

.plugin > :first-child {
  inline-size: 88%;
}

.plugin__steps {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: var(--xh-space-1_5);
}

.plugin__open {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--xh-space-1_5);
}
</style>
