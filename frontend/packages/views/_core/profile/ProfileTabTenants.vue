<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { AppTenantSwitcherItem } from '~/types'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhSpinner, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { XUserAvatar } from '~/components'
import { toast } from '~/composables'
import { Icon } from '~/iconify'
import { ApiError } from '~/request'
import { useAppContext, useAuthStore } from '~/stores'
import { formatDate } from '~/utils'

/**
 * 我的租户页签：本人能进入的租户与在其中的身份，可从这里切换租户
 *
 * 切换与控制中心同一条路：服务端续接会话后整页重建
 */
defineOptions({ name: 'ProfileTabTenants' })

const { apis } = useAppContext()
const authStore = useAuthStore()
const { t } = useI18n()

/**
 * 身份标签：所有者、注册地、运维支持、普通成员
 * 所有者由 isOwner 给出、先于注册地；注册地没有成员类型，其余只有 Member / Support
 * 后端没有枚举元数据，同控制中心用本地文案，键静态写出供 i18n 门禁核对
 */
function memberTypeLabel(tenant: AppTenantSwitcherItem) {
  if (tenant.isOwner) {
    return t('component.profile.tenants.member_type.owner')
  }
  if (tenant.isHome) {
    return t('component.profile.tenants.home_tenant')
  }
  return tenant.memberType === 'Support'
    ? t('component.profile.tenants.member_type.support')
    : t('component.profile.tenants.member_type.member')
}

const loading = ref(false)
/** 取到过列表才为真：没取到之前不出空态 */
const loaded = ref(false)
const switching = ref(false)
const tenants = ref<AppTenantSwitcherItem[]>([])

/** 服务端错误取本地化后的 detail（不带错误码前缀），其余取 message */
function messageOf(error: unknown): string | undefined {
  return error instanceof ApiError
    ? error.detail
    : (error as Error | undefined)?.message
}

/** 取本人能进入的租户 */
async function loadTenants() {
  loading.value = true
  try {
    tenants.value = await apis.tenantApi.myAvailableTenants()
    loaded.value = true
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.tenants.err_load_failed'))
  }
  finally {
    loading.value = false
  }
}

/** 切换租户，同控制中心：服务端续接会话后整页重建 */
async function switchTo(tenantId: string) {
  // 一次只切一个：切到一半再点别的不理
  if (switching.value) {
    return
  }
  switching.value = true
  try {
    await authStore.switchTenant(tenantId)
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.tenants.err_switch_failed'))
    // 只有失败才放开按钮；成功后整页重建，放开反而能连点
    switching.value = false
  }
}

/** 身份 → 标签语气（所有者、注册地、运维支持各自高亮，与控制中心一致） */
function memberTagType(tenant: AppTenantSwitcherItem) {
  if (tenant.isOwner) {
    return 'warning'
  }
  if (tenant.isHome) {
    return 'brand'
  }
  if (tenant.memberType === 'Support') {
    return 'info'
  }
  return 'neutral'
}

onMounted(loadTenants)
</script>

<template>
  <div class="pf-tab-body">
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:building-2" width="16" />
            <span>{{ t('component.profile.tenants.section_title') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.tenants.section_desc') }}
          </div>
        </div>
        <div class="pf-section__extra">
          <XhButton size="sm" variant="ghost" icon-only :aria-label="t('common.actions.refresh')" @click="loadTenants">
            <Icon icon="lucide:refresh-cw" />
          </XhButton>
        </div>
      </div>
      <div class="pf-section__body">
        <div class="xh-loading-stage" :class="{ 'is-loading': loading }">
          <div class="xh-loading-stage__veil">
            <XhSpinner />
          </div>
          <div class="pf-list">
            <XhEmptyStateRoot v-if="tenants.length === 0 && loaded">
              <XhEmptyStateIndicator>
                <Icon icon="lucide:inbox" width="28" height="28" />
              </XhEmptyStateIndicator>
              <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
              <XhEmptyStateDescription>{{ t('component.profile.tenants.empty') }}</XhEmptyStateDescription>
            </XhEmptyStateRoot>
            <div
              v-for="tenant in tenants"
              :key="tenant.tenantId"
              class="pf-list-item"
              :class="{ 'pf-list-item--active': tenant.isCurrent }"
            >
              <div class="pf-list-icon pf-tenant-logo" :class="{ 'pf-list-icon--active': tenant.isCurrent }">
                <XUserAvatar
                  :name="tenant.tenantName"
                  :size="32"
                  :round="false"
                />
              </div>
              <div class="pf-list-body">
                <div class="pf-list-title">
                  {{ tenant.tenantName }}
                  <XhTagRoot v-if="tenant.isCurrent" variant="subtle" tone="success" size="sm">
                    <XhTagLabel>
                      {{ t('component.profile.tenants.tag_current') }}
                    </XhTagLabel>
                  </XhTagRoot>
                </div>
                <div class="pf-list-desc">
                  {{ memberTypeLabel(tenant) }}
                  · {{ t('component.profile.tenants.joined_at', { time: formatDate(tenant.joinedTime, 'YYYY-MM-DD') }) }}
                </div>
              </div>
              <div class="pf-tenant-actions">
                <XhTagRoot variant="subtle" :tone="memberTagType(tenant)" size="sm">
                  <XhTagLabel>
                    {{ memberTypeLabel(tenant) }}
                  </XhTagLabel>
                </XhTagRoot>
                <XhButton
                  v-if="!tenant.isCurrent"
                  size="sm"
                  variant="subtle"
                  :loading="switching"
                  @click="switchTo(tenant.tenantId)"
                >
                  <XhButtonIndicator />
                  <XhButtonLabel>{{ t('component.profile.tenants.btn_switch') }}</XhButtonLabel>
                </XhButton>
              </div>
            </div>
          </div>
        </div>
      </div>
    </section>
  </div>
</template>

<style src="./profile-shared.css" />

<style scoped>
.pf-tenant-logo {
  overflow: hidden;
  font-size: var(--xh-font-size-sm);
  font-weight: 600;
}

.pf-tenant-actions {
  display: flex;
  flex-shrink: 0;
  gap: var(--xh-space-2);
  align-items: center;
}
</style>
