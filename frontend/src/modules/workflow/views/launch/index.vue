<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!--
  工作流 / 发起中心
  职责：列出当前用户能发起的流程（已发布、绑定了表单、在可发起范围里），按分类分组；点一个填表发起
  接口取自后端契约（workflow-launches.*）；地址带 ?name=<流程编码> 时直接打开那张表（流程定义页的「发起」走这里）
-->
<script setup lang="ts">
import type { WorkflowLaunch } from './launch-groups'
import { XhButton, XhButtonLabel, XhCardContent, XhCardFooter, XhCardHeader, XhCardRoot, XhCardTitle, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, onMounted, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import { Icon, XIconButton, XInput, XPageShell } from '~/components'
import { toast } from '~/composables'
import { workflowLaunches } from '~/contracts'
import { useTabs } from '~/hooks'
import { groupLaunches } from './launch-groups'
import { stashLaunchIntent, takeLaunchIntent } from './launch-intent'
import LaunchFormModal from './LaunchFormModal.vue'

defineOptions({ name: 'WorkflowLaunchView' })

const { t } = useI18n()
const route = useRoute()
const router = useRouter()
const { consumeQuery } = useTabs()
const ownPath = route.path
const loading = ref(false)
const enabled = ref(true)
const launches = shallowRef<WorkflowLaunch[]>([])
const keyword = ref('')
const formVisible = ref(false)
const formName = ref<string | null>(null)

const groups = computed(() => groupLaunches(launches.value, keyword.value))

/** 取当前用户能发起的流程；表单模块关掉时 enabled 为假、列表为空 */
async function load(): Promise<void> {
  loading.value = true
  try {
    const result = await workflowLaunches.list({})
    enabled.value = result.enabled
    launches.value = result.items
  }
  catch (error) {
    toast.danger((error as Error).message || t('workflow.launch.load_failed'))
  }
  finally {
    loading.value = false
  }
}

/** 打开这个流程的填表弹窗 */
function open(name: string): void {
  formName.value = name
  formVisible.value = true
}

/** 发起后去「我发起的」看进度 */
function onStarted(): void {
  void router.push({
    path: '/workflow/approvals',
    query: { tab: 'started' },
  })
}

// 去掉参数后页面按新地址重建：重建出来的实例先取走上一个实例记下的流程
const carried = takeLaunchIntent()
if (carried)
  open(carried)

// 深链参数只用一次：name 打开该流程的发起表单（流程定义页的「发起」）。用完就从地址里去掉，
// 标签停在 /workflow/launch 上，切回来或刷新不会再弹出
watch(() => [
  route.path,
  route.query.name,
] as const, ([path, name]) => {
  if (path !== ownPath || typeof name !== 'string' || !name)
    return
  open(name)
  stashLaunchIntent(name)
  void consumeQuery(['name'])
}, { immediate: true })

onMounted(() => {
  void load()
})
</script>

<template>
  <XPageShell>
    <template #header>
      <div class="launch-toolbar">
        <XInput
          v-model:value="keyword"
          class="launch-toolbar__search"
          clearable
          :placeholder="t('workflow.launch.search_placeholder')"
          :aria-label="t('workflow.launch.search')"
        >
          <template #prefix>
            <Icon icon="lucide:search" width="14" />
          </template>
        </XInput>
        <XIconButton icon="lucide:refresh-cw" :label="t('common.actions.refresh')" :loading="loading" @click="load" />
      </div>
    </template>

    <div class="launch-body">
      <!-- 没有卡片时分三种提示：表单模块关掉了、没有能发起的流程、关键字没匹配上 -->
      <p v-if="!enabled" class="launch-empty">
        {{ t('workflow.launch.disabled') }}
      </p>
      <p v-else-if="!loading && launches.length === 0" class="launch-empty">
        {{ t('workflow.launch.empty') }}
      </p>
      <p v-else-if="!loading && groups.length === 0" class="launch-empty">
        {{ t('workflow.launch.no_match') }}
      </p>
      <section v-for="group in groups" :key="group.category ?? ''" class="launch-group" :aria-label="group.category ?? t('workflow.launch.uncategorized')">
        <h2 class="launch-group__title">
          {{ group.category ?? t('workflow.launch.uncategorized') }}
        </h2>
        <div class="launch-grid">
          <XhCardRoot v-for="item in group.items" :key="item.name" class="launch-card">
            <XhCardHeader>
              <XhCardTitle class="launch-card__title">
                {{ item.title }}
              </XhCardTitle>
            </XhCardHeader>
            <XhCardContent class="launch-card__body">
              <p class="launch-card__description">
                {{ item.description || t('workflow.launch.no_description') }}
              </p>
              <XhTagRoot variant="subtle" tone="neutral" size="sm">
                <XhTagLabel>{{ item.templateName }}</XhTagLabel>
              </XhTagRoot>
            </XhCardContent>
            <XhCardFooter class="launch-card__footer">
              <XhButton tone="brand" variant="subtle" size="sm" @click="open(item.name)">
                <XhButtonLabel>{{ t('workflow.launch.action_start') }}</XhButtonLabel>
              </XhButton>
            </XhCardFooter>
          </XhCardRoot>
        </div>
      </section>
    </div>

    <LaunchFormModal v-model:show="formVisible" :name="formName" @started="onStarted" />
  </XPageShell>
</template>

<style scoped>
.launch-toolbar {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  padding: var(--xh-space-3) var(--xh-space-3) 0;
}

.launch-toolbar__search {
  inline-size: 20rem;
  max-inline-size: 100%;
}

.launch-body {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
  padding: var(--xh-space-3);
}

.launch-empty {
  margin: 0;
  padding-block: var(--xh-space-8);
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-sm);
  text-align: center;
}

.launch-group {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
}

.launch-group__title {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-sm);
  font-weight: var(--xh-font-weight-medium);
}

.launch-grid {
  display: grid;
  gap: var(--xh-space-3);
  grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr));
}

.launch-card {
  display: flex;
  flex-direction: column;
}

.launch-card__title {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.launch-card__body {
  display: flex;
  flex: 1;
  flex-direction: column;
  align-items: flex-start;
  gap: var(--xh-space-2);
}

.launch-card__description {
  display: -webkit-box;
  margin: 0;
  overflow: hidden;
  -webkit-box-orient: vertical;
  -webkit-line-clamp: 2;
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-sm);
}

.launch-card__footer {
  display: flex;
  justify-content: flex-end;
}
</style>
