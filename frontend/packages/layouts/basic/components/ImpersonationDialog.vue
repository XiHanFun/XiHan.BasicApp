<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ImpersonationCandidate, ImpersonationTenantOption } from '~/types'
import {
  XhButton,
  XhDialogBody,
  XhDialogCloseTrigger,
  XhDialogContent,
  XhDialogFooter,
  XhDialogHeader,
  XhDialogRoot,
  XhDialogTitle,
  XhEmptyStateDescription,
  XhEmptyStateIndicator,
  XhEmptyStateRoot,
  XhEmptyStateTitle,
  XhSpinner,
} from '@xihan-ui/vue'
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { dialogWidthStyle, XInput, XSelect } from '~/components'
import { Icon } from '~/iconify'
import { useAuthStore, useUserStore } from '~/stores'

/**
 * 模仿登录对话框：检索可模仿的账号，选中即以其身份重建会话
 *
 * 由顶栏用户菜单打开，服务端判定能发起时才有那一项；平台侧先选范围（平台账号或某个租户的成员），租户侧固定本租户
 */
defineOptions({ name: 'ImpersonationDialog' })

const show = defineModel<boolean>('show', { default: false })

const { t } = useI18n()
const authStore = useAuthStore()
const userStore = useUserStore()

/** 平台范围的选项值：模仿平台账号 */
const PLATFORM_SCOPE = 'platform'

const keyword = ref('')
const reason = ref('')
/** 平台里发起时要先选范围：平台账号，或某个租户的成员；租户里固定为本租户 */
const isPlatform = computed(() => userStore.userInfo?.isPlatform ?? false)
const scope = ref<string>(PLATFORM_SCOPE)
const tenants = ref<ImpersonationTenantOption[]>([])
const tenantsLoading = ref(false)
const scopeOptions = computed(() => [
  {
    label: t('header.impersonation.scope_platform'),
    value: PLATFORM_SCOPE,
  },
  ...tenants.value.map(tenant => ({ label: tenant.tenantName, value: tenant.tenantId })),
])
/** 当前要检索的租户：平台里取选中的租户，租户里取本租户 */
const targetTenantId = computed(() => {
  if (!isPlatform.value) {
    return userStore.userInfo?.tenantId ?? undefined
  }
  return scope.value === PLATFORM_SCOPE
    ? undefined
    : scope.value
})
const loading = ref(false)
const candidates = ref<ImpersonationCandidate[]>([])
const errorMessage = ref('')

let searchTimer: ReturnType<typeof setTimeout> | null = null
// 候选查询按最新一笔收敛：慢响应回来时不覆盖新结果
let requestSeq = 0

/** 展示名：昵称 → 真名 → 用户名 */
function displayName(candidate: ImpersonationCandidate) {
  return candidate.nickName || candidate.realName || candidate.userName
}

/** 按关键字与范围检索可模仿的账号 */
async function loadCandidates() {
  const seq = ++requestSeq
  loading.value = true
  errorMessage.value = ''
  try {
    const items = await authStore.impersonationCandidates({
      keyword: keyword.value.trim() || undefined,
      tenantId: targetTenantId.value,
    })
    // 等待期间又查过一次，这次的结果作废
    if (seq !== requestSeq) {
      return
    }
    // 自己不出现在候选里：服务端也会拒，先在这里省掉一次无效往返
    candidates.value = items.filter(item => item.basicId !== userStore.userInfo?.basicId)
  }
  catch (error) {
    if (seq !== requestSeq) {
      return
    }
    candidates.value = []
    errorMessage.value = (error as Error)?.message || t('header.impersonation.load_failed')
  }
  finally {
    if (seq === requestSeq) {
      loading.value = false
    }
  }
}

/** 输入停下 300 毫秒后再检索 */
function scheduleSearch() {
  if (searchTimer) {
    clearTimeout(searchTimer)
  }
  searchTimer = setTimeout(() => {
    searchTimer = null
    void loadCandidates()
  }, 300)
}

/** 以选中的账号开始模仿；成功会整页重建，失败才留在这里提示 */
async function start(candidate: ImpersonationCandidate) {
  errorMessage.value = ''
  try {
    await authStore.startImpersonation({
      targetUserId: candidate.basicId,
      // 平台选了租户就进该租户；租户里不传，沿用当前租户
      tenantId: isPlatform.value
        ? (targetTenantId.value ?? null)
        : undefined,
      reason: reason.value.trim() || null,
    })
  }
  catch (error) {
    errorMessage.value = (error as Error)?.message || t('header.impersonation.start_failed')
  }
}

/** 平台侧取可选的租户；取不到只提示，仍可选平台账号 */
async function loadTenants() {
  tenantsLoading.value = true
  try {
    tenants.value = await authStore.impersonationTenants()
  }
  catch (error) {
    tenants.value = []
    errorMessage.value = (error as Error)?.message || t('header.impersonation.load_failed')
  }
  finally {
    tenantsLoading.value = false
  }
}

/** 换了范围（平台账号或某个租户）就重新检索 */
function onScopeChange(value: string | number | Array<string | number> | null) {
  scope.value = value === null || Array.isArray(value)
    ? PLATFORM_SCOPE
    : String(value)
  void loadCandidates()
}

// 每次打开都从头来：清空输入，范围回到平台账号，重新取租户与候选
watch(show, (open) => {
  if (!open) {
    return
  }
  keyword.value = ''
  reason.value = ''
  errorMessage.value = ''
  scope.value = PLATFORM_SCOPE
  if (isPlatform.value) {
    void loadTenants()
  }
  // 上一行置空 keyword 会触发下面那个 watch 排一次防抖查，这里撤掉它，只留本次直查
  if (searchTimer) {
    clearTimeout(searchTimer)
    searchTimer = null
  }
  void loadCandidates()
})

watch(keyword, scheduleSearch)

// 卸载：撤掉还没跑的检索
onBeforeUnmount(() => {
  if (searchTimer) {
    clearTimeout(searchTimer)
    searchTimer = null
  }
})
</script>

<template>
  <XhDialogRoot v-model:open="show">
    <XhDialogContent :style="dialogWidthStyle(420)">
      <XhDialogHeader>
        <XhDialogTitle>{{ t('header.impersonation.title') }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger />

      <XhDialogBody>
        <div class="flex flex-col gap-3">
          <p class="impersonation-hint">
            {{ t('header.impersonation.hint') }}
          </p>

          <XSelect
            v-if="isPlatform"
            :value="scope"
            :options="scopeOptions"
            :loading="tenantsLoading"
            :aria-label="t('header.impersonation.scope_label')"
            @update:value="onScopeChange"
          />
          <XInput
            v-model:value="keyword"
            clearable
            :placeholder="t('header.impersonation.search_placeholder')"
          />
          <XInput
            v-model:value="reason"
            :max-length="200"
            :placeholder="t('header.impersonation.reason_placeholder')"
          />

          <p v-if="errorMessage" class="impersonation-error">
            {{ errorMessage }}
          </p>

          <div class="impersonation-list">
            <div v-if="loading" class="impersonation-loading">
              <XhSpinner />
            </div>
            <template v-else-if="candidates.length">
              <button
                v-for="candidate in candidates"
                :key="candidate.basicId"
                type="button"
                class="impersonation-item"
                :disabled="authStore.impersonationLoading"
                @click="start(candidate)"
              >
                <span>{{ displayName(candidate) }}</span>
                <span class="impersonation-item-account">{{ candidate.userName }}</span>
              </button>
            </template>
            <XhEmptyStateRoot v-else class="impersonation-empty">
              <XhEmptyStateIndicator>
                <Icon icon="lucide:user-round-search" width="24" height="24" />
              </XhEmptyStateIndicator>
              <XhEmptyStateTitle>{{ t('header.impersonation.empty_title') }}</XhEmptyStateTitle>
              <XhEmptyStateDescription>{{ t('header.impersonation.empty_description') }}</XhEmptyStateDescription>
            </XhEmptyStateRoot>
          </div>
        </div>
      </XhDialogBody>

      <XhDialogFooter>
        <XhButton size="sm" variant="ghost" @click="show = false">
          {{ t('common.actions.cancel') }}
        </XhButton>
      </XhDialogFooter>
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style scoped>
.impersonation-hint {
  margin: 0;
  font-size: var(--xh-font-size-xs);
  line-height: 1.5;
  color: var(--xh-fg-muted);
}

.impersonation-error {
  margin: 0;
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-danger);
}

.impersonation-list {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-0_5);
  max-height: 260px;
  overflow-y: auto;
}

.impersonation-loading {
  display: flex;
  justify-content: center;
  padding: var(--xh-space-4) 0;
}

.impersonation-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--xh-space-2);
  padding: var(--xh-space-1_5) var(--xh-space-3);
  font-size: var(--xh-font-size-xs);
  line-height: normal;
  color: var(--xh-fg-default);
  text-align: left;
  cursor: pointer;
  background: transparent;
  border: none;
  border-radius: var(--xh-shape-control);
  transition: background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.impersonation-item:hover:not(:disabled) {
  background: var(--xh-bg-subtle-hover);
}

.impersonation-item:disabled {
  cursor: not-allowed;
  opacity: 0.6;
}

.impersonation-item-account {
  color: var(--xh-fg-muted);
}

.impersonation-empty {
  padding: var(--xh-space-3) 0;
}
</style>
