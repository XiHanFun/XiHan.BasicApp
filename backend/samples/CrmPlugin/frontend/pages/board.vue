<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!-- 示例插件的脚本页面：客户看板。经 plugin-kit 构建成插件包里的 web/board.js，Vue 与组件库用宿主的那一份 -->
<script setup lang="ts">
import { usePlugin } from '@xihan-basicapp/plugin-runtime'
import { computed, onMounted, ref } from 'vue'

interface Customer {
  id: string
  name: string
  email?: string | null
}

const plugin = usePlugin()
const customers = ref<Customer[]>([])
const loading = ref(false)
const failure = ref<string | null>(null)

const reachable = computed(() => customers.value.filter(customer => customer.email).length)

async function load(): Promise<void> {
  loading.value = true
  failure.value = null
  try {
    customers.value = (await plugin.invoke<{ items?: Customer[] }>('crm-customers.list', {})).items ?? []
  }
  catch (error) {
    failure.value = error instanceof Error
      ? error.message
      : String(error)
  }
  finally {
    loading.value = false
  }
}

onMounted(load)
</script>

<template>
  <section class="crm-board">
    <header class="crm-board__header">
      <div>
        <h2 class="crm-board__title">
          {{ plugin.t('board.title') }}
        </h2>
        <p class="crm-board__summary">
          {{ plugin.t('board.summary', { total: customers.length, reachable }) }}
        </p>
      </div>
      <XhButton variant="outline" size="sm" :loading="loading" @click="load">
        {{ plugin.t('board.refresh') }}
      </XhButton>
    </header>

    <p v-if="failure" class="crm-board__failure" role="alert">
      {{ failure }}
    </p>
    <XhEmptyStateRoot v-else-if="!loading && customers.length === 0">
      <XhEmptyStateTitle>{{ plugin.t('board.empty') }}</XhEmptyStateTitle>
    </XhEmptyStateRoot>
    <ul v-else class="crm-board__cards">
      <li v-for="customer in customers" :key="customer.id">
        <XhCardRoot>
          <XhCardHeader>
            <XhCardTitle>{{ customer.name }}</XhCardTitle>
            <XhCardDescription>{{ customer.email || plugin.t('board.no_email') }}</XhCardDescription>
          </XhCardHeader>
        </XhCardRoot>
      </li>
    </ul>
  </section>
</template>

<style scoped>
.crm-board {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
  padding: var(--xh-space-5);
}

.crm-board__header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: var(--xh-space-3);
}

.crm-board__title {
  margin: 0;
  font-size: var(--xh-font-size-lg);
  font-weight: var(--xh-font-weight-semibold);
}

.crm-board__summary {
  margin: var(--xh-space-1) 0 0;
  color: var(--xh-fg-muted);
}

.crm-board__failure {
  margin: 0;
  color: var(--xh-fg-danger);
}

.crm-board__cards {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr));
  gap: var(--xh-space-3);
  margin: 0;
  padding: 0;
  list-style: none;
}
</style>
