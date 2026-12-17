<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { Icon } from '~/iconify'
import { useDemoSteps, WelcomeDemoCard, WelcomeDemoChip, WelcomeDemoScene, WelcomeDemoSwap } from '../kit'

/**
 * 欢迎页演示：多租户、精细权限、字段安全
 */
defineOptions({ name: 'WelcomeAppAccessDemo' })

const TENANTS = [
  {
    name: 'platform',
    edition: 'platform',
    users: 6,
    quota: 0,
    rows: ['tenant · acme', 'tenant · globex', 'edition · pro'],
  },
  {
    name: 'acme',
    edition: 'pro',
    users: 42,
    quota: 50,
    rows: ['user · lin.xiao', 'user · chen.yu', 'dept · sales'],
  },
  {
    name: 'globex',
    edition: 'free',
    users: 4,
    quota: 5,
    rows: ['user · ana.ruiz', 'role · owner', 'dept · ops'],
  },
]
const MATRIX = [
  {
    code: 'identity.users.read',
    cells: ['grant', 'grant'],
  },
  {
    code: 'identity.users.update',
    cells: ['grant', 'none'],
  },
  {
    code: 'identity.users.delete',
    cells: ['grant', 'deny'],
  },
  {
    code: 'auditing.logs.export',
    cells: ['none', 'grant'],
  },
] as const
const FIELDS = [
  { name: 'userName', plain: 'lin.xiao', masked: 'lin.xiao' },
  { name: 'phone', plain: '138 0013 8000', masked: '138 **** 8000' },
  { name: 'email', plain: 'lin@acme.test', masked: 'l**@acme.test' },
  { name: 'idNumber', plain: '3101 0119 9001 0112', masked: '••••••••' },
  { name: 'salary', plain: '28,000', masked: '#a81f…' },
]

const steps = useDemoSteps('app', ['tenancy', 'permissions', 'field_security'])
const phase = ref(0)
const tenant = ref(0)
const filled = ref(0)
const extras = ref(0)
/** 第三幕：以哪个角色查看 */
const auditor = ref(false)

const current = computed(() => TENANTS[tenant.value]!)

const loop = useSequence(async (wait) => {
  phase.value = 0
  for (let n = 0; n < TENANTS.length; n++) {
    tenant.value = n
    await wait(1300)
  }
  phase.value = 1
  filled.value = 0
  extras.value = 0
  await wait(500)
  for (let n = 1; n <= MATRIX.length; n++) {
    filled.value = n
    await wait(480)
  }
  for (let n = 1; n <= 2; n++) {
    extras.value = n
    await wait(600)
  }
  await wait(900)
  phase.value = 2
  auditor.value = false
  await wait(1500)
  auditor.value = true
  await wait(2400)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="tenant">
          <div class="tenant__switch">
            <WelcomeDemoChip
              v-for="(item, n) in TENANTS"
              :key="item.name"
              :icon="n === 0 ? 'lucide:globe' : 'lucide:building-2'"
              :label="item.name"
              mono
              :state="n === tenant ? 'on' : 'idle'"
            />
          </div>
          <WelcomeDemoCard icon="lucide:database" :title="current.name" active>
            <Transition name="tenant-rows" mode="out-in">
              <div :key="current.name" class="tenant__rows">
                <code v-for="row in current.rows" :key="row">{{ row }}</code>
              </div>
            </Transition>
            <div class="tenant__meta">
              <WelcomeDemoChip icon="lucide:gem" :label="`edition: ${current.edition}`" mono tone="info" state="done" />
              <span v-if="current.quota" class="tenant__quota">
                <b :style="{ inlineSize: `${(current.users / current.quota) * 100}%` }" />
              </span>
              <code v-if="current.quota">{{ current.users }} / {{ current.quota }}</code>
            </div>
          </WelcomeDemoCard>
        </div>
      </template>
      <template #p1>
        <div class="matrix">
          <div class="matrix__row is-head">
            <span />
            <span><Icon icon="lucide:shield" /> admin</span>
            <span><Icon icon="lucide:shield-half" /> auditor</span>
          </div>
          <div v-for="(row, n) in MATRIX" :key="row.code" class="matrix__row" :class="{ 'is-shown': n < filled }">
            <code>{{ row.code }}</code>
            <span v-for="(cell, m) in row.cells" :key="m" class="matrix__cell" :class="`is-${cell}`">
              <Icon v-if="cell !== 'none'" :icon="cell === 'grant' ? 'lucide:check' : 'lucide:ban'" />
            </span>
          </div>
          <div class="matrix__extras">
            <WelcomeDemoChip icon="lucide:git-merge" label="auditor inherits viewer" mono tone="info" :state="extras >= 1 ? 'on' : 'off'" />
            <WelcomeDemoChip icon="lucide:clock" label="delegated until 12-31" mono tone="warning" :state="extras >= 2 ? 'on' : 'off'" />
          </div>
        </div>
      </template>
      <template #p2>
        <div class="fields">
          <div class="fields__roles">
            <WelcomeDemoChip icon="lucide:shield" label="view as admin" mono :state="auditor ? 'idle' : 'on'" />
            <WelcomeDemoChip icon="lucide:shield-half" label="view as auditor" mono tone="warning" :state="auditor ? 'on' : 'idle'" />
          </div>
          <WelcomeDemoCard icon="lucide:user" title="users/u_101">
            <div v-for="field in FIELDS" :key="field.name" class="fields__row">
              <code class="fields__name">{{ field.name }}</code>
              <Transition name="tenant-rows" mode="out-in">
                <code :key="auditor ? 'masked' : 'plain'" class="fields__value" :class="{ 'is-masked': auditor && field.masked !== field.plain }">
                  {{ auditor ? field.masked : field.plain }}
                </code>
              </Transition>
            </div>
          </WelcomeDemoCard>
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.tenant {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-3);
}

.tenant > :last-child {
  inline-size: 86%;
}

.tenant__switch {
  display: flex;
  gap: var(--xh-space-1_5);
}

.tenant__rows {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1);
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
}

.tenant__meta {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  margin-block-start: var(--xh-space-1);
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
}

.tenant__quota {
  flex: 1;
  block-size: var(--xh-space-1);
  overflow: hidden;
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}

.tenant__quota b {
  display: block;
  block-size: 100%;
  background-color: var(--xh-fg-brand);
  transition: inline-size var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.tenant-rows-enter-active,
.tenant-rows-leave-active {
  transition:
    opacity var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.tenant-rows-enter-from,
.tenant-rows-leave-to {
  opacity: 0;
  transform: translateY(var(--xh-space-1));
}

.matrix {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1);
}

.matrix__row {
  display: grid;
  grid-template-columns: minmax(0, 2fr) repeat(2, minmax(0, 1fr));
  align-items: center;
  gap: var(--xh-space-2);
  padding: var(--xh-space-1) var(--xh-space-2);
  border-radius: var(--xh-shape-inset);
  font-size: var(--xh-font-size-sm);
  opacity: 0;
  transition: opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.matrix__row code {
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
}

.matrix__row.is-head,
.matrix__row.is-shown {
  opacity: 1;
}

.matrix__row.is-head {
  background-color: var(--xh-bg-subtle-opaque);
  color: var(--xh-fg-muted);
}

.matrix__row.is-head span {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: var(--xh-space-1);
}

.matrix__cell {
  display: grid;
  place-items: center;
  justify-self: center;
  inline-size: var(--xh-space-6);
  block-size: var(--xh-space-5);
  border-radius: var(--xh-shape-inset);
  background-color: var(--xh-bg-subtle);
}

.matrix__cell.is-grant {
  background-color: color-mix(in oklab, var(--xh-fg-success) 16%, transparent);
  color: var(--xh-fg-success);
}

.matrix__cell.is-deny {
  background-color: color-mix(in oklab, var(--xh-fg-danger) 16%, transparent);
  color: var(--xh-fg-danger);
}

.matrix__extras {
  display: flex;
  justify-content: center;
  gap: var(--xh-space-1_5);
  margin-block-start: var(--xh-space-2);
}

.fields {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-3);
}

.fields > :last-child {
  inline-size: 86%;
}

.fields__roles {
  display: flex;
  gap: var(--xh-space-1_5);
}

.fields__row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding-block: var(--xh-space-0_5);
  border-block-end: 1px solid var(--xh-border-subtle);
  font-family: var(--xh-font-family-mono);
}

.fields__name {
  color: var(--xh-fg-subtle);
}

.fields__value.is-masked {
  color: var(--xh-fg-warning);
}
</style>
