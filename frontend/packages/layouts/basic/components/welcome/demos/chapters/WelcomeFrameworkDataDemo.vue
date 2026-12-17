<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { useDemoSteps, WelcomeDemoCard, WelcomeDemoChip, WelcomeDemoScene, WelcomeDemoSwap } from '../kit'

/**
 * 欢迎页演示：多租户与分库、认证与授权、分布式缓存与锁
 */
defineOptions({ name: 'WelcomeFrameworkDataDemo' })

const TENANTS = ['acme', 'globex', 'initech']
const ROWS = [
  { tenant: 'acme', id: 'u_101' },
  { tenant: 'globex', id: 'u_201' },
  { tenant: 'acme', id: 'u_102' },
  { tenant: 'globex', id: 'u_202' },
  { tenant: 'acme', id: 'u_103' },
]
const SCHEMES = [
  { icon: 'lucide:key-round', name: 'API Key' },
  { icon: 'lucide:ticket', name: 'JWT' },
  { icon: 'lucide:id-card', name: 'OpenID Connect' },
]
const GRANTS = [
  { code: 'identity.users.read', allowed: true },
  { code: 'identity.users.create', allowed: true },
  { code: 'identity.users.delete', allowed: false },
]

const steps = useDemoSteps('framework', ['tenancy', 'security', 'caching'])
const phase = ref(0)
const tenant = ref(0)
const scheme = ref(-1)
const granted = ref(0)
/** 第三幕：几个并发请求到了、回源了没有、之后是否命中缓存 */
const waiting = ref(0)
const fetched = ref(false)
const hit = ref(false)

const current = computed(() => TENANTS[tenant.value]!)

const loop = useSequence(async (wait) => {
  phase.value = 0
  for (let n = 0; n < TENANTS.length; n++) {
    tenant.value = n
    await wait(1400)
  }
  phase.value = 1
  scheme.value = -1
  granted.value = 0
  await wait(600)
  for (let n = 0; n < SCHEMES.length; n++) {
    scheme.value = n
    await wait(500)
  }
  for (let n = 1; n <= GRANTS.length; n++) {
    granted.value = n
    await wait(560)
  }
  await wait(1100)
  phase.value = 2
  waiting.value = 0
  fetched.value = false
  hit.value = false
  await wait(600)
  for (let n = 1; n <= 4; n++) {
    waiting.value = n
    await wait(260)
  }
  await wait(600)
  fetched.value = true
  await wait(1100)
  hit.value = true
  await wait(1500)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="tenancy">
          <WelcomeDemoChip icon="lucide:send" :label="`X-Tenant → ${current}`" mono state="on" />
          <div class="tenancy__dbs">
            <WelcomeDemoCard icon="lucide:database" title="shared · tenant_id" :active="current !== 'initech'" :muted="current === 'initech'">
              <div
                v-for="row in ROWS"
                :key="row.id"
                class="tenancy__row"
                :class="{ 'is-hidden': row.tenant !== current }"
              >
                <code>{{ row.tenant }}</code><code>{{ row.id }}</code>
              </div>
            </WelcomeDemoCard>
            <WelcomeDemoCard icon="lucide:database-zap" title="initech · dedicated" tone="info" :active="current === 'initech'" :muted="current !== 'initech'">
              <div class="tenancy__row">
                <code>initech</code><code>u_301</code>
              </div>
              <div class="tenancy__row">
                <code>initech</code><code>u_302</code>
              </div>
            </WelcomeDemoCard>
          </div>
        </div>
      </template>
      <template #p1>
        <div class="auth">
          <div class="auth__schemes">
            <WelcomeDemoCard
              v-for="(item, n) in SCHEMES"
              :key="item.name"
              :icon="item.icon"
              :title="item.name"
              :active="n === scheme"
              :muted="n > scheme"
            />
          </div>
          <WelcomeDemoCard icon="lucide:scale" title="grants + conditions">
            <div v-for="(grant, n) in GRANTS" :key="grant.code" class="auth__grant">
              <code>{{ grant.code }}</code>
              <WelcomeDemoChip
                :icon="grant.allowed ? 'lucide:check' : 'lucide:x'"
                :label="grant.allowed ? 'allow' : 'deny'"
                mono
                :tone="grant.allowed ? 'success' : 'danger'"
                :state="n < granted ? 'on' : 'off'"
              />
            </div>
          </WelcomeDemoCard>
        </div>
      </template>
      <template #p2>
        <div class="cache">
          <div class="cache__requests">
            <WelcomeDemoChip
              v-for="n in 4"
              :key="n"
              :label="`GET user:42 #${n}`"
              mono
              :state="hit ? 'done' : n <= waiting ? 'on' : 'off'"
              tone="info"
            />
          </div>
          <div class="cache__tiers">
            <WelcomeDemoCard icon="lucide:memory-stick" title="L1 · memory" tone="success" :active="hit" />
            <WelcomeDemoCard icon="lucide:layers" title="L2 · distributed" tone="success" :active="hit" />
            <WelcomeDemoCard icon="lucide:database" title="database" tone="warning" :active="fetched && !hit" :muted="hit">
              <WelcomeDemoChip label="1 query" mono tone="warning" :state="fetched ? 'on' : 'off'" />
            </WelcomeDemoCard>
          </div>
          <WelcomeDemoChip icon="lucide:lock" label="lease lock · single flight" mono :state="waiting >= 4 ? 'on' : 'idle'" />
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.tenancy {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-3);
}

.tenancy__dbs {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  align-items: start;
  gap: var(--xh-space-3);
  inline-size: 100%;
}

.tenancy__row {
  display: flex;
  justify-content: space-between;
  max-block-size: var(--xh-space-5);
  overflow: hidden;
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
  transition:
    max-block-size var(--xh-motion-duration-move) var(--xh-motion-ease-enter),
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.tenancy__row.is-hidden {
  max-block-size: 0;
  opacity: 0;
}

.auth {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.auth__schemes {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: var(--xh-space-2);
}

.auth__grant {
  display: flex;
  align-items: center;
  justify-content: space-between;
  color: var(--xh-fg-muted);
  font-family: var(--xh-font-family-mono);
}

.cache {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-3);
}

.cache__requests {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--xh-space-1_5);
}

.cache__tiers {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: var(--xh-space-2);
  inline-size: 100%;
}
</style>
