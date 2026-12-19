<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { MyOAuthAppItem, MyOAuthAppSecret, OAuthConsentItem } from '~/types'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot, XhAlertTitle, XhAvatarFallback, XhAvatarImage, XhAvatarRoot, XhButton, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhInputGroupRoot, XhSpinner, XhSwitch, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XInput, XSelect, XTooltip } from '~/components'
import { dialog, toast } from '~/composables'
import { Icon } from '~/iconify'
import { ApiError } from '~/request'
import { useAppContext } from '~/stores'
import { formatDate } from '~/utils'
import { useCopyText } from './use-copy-text'

/**
 * OAuth 应用页签：本人创建的 OAuth 客户端，以及本人授权过的第三方应用
 *
 * 机密客户端的密钥只在创建或重置后显示这一次，离开页面就再也看不到
 */
defineOptions({ name: 'ProfileTabOAuth' })

const { apis } = useAppContext()
const { t } = useI18n()
const { copyText } = useCopyText()

const loading = ref(false)
const apps = ref<MyOAuthAppItem[]>([])
/** 一次性客户端密钥（仅创建/重置机密客户端后展示，离开页面即不可再见） */
const newSecret = ref<MyOAuthAppSecret | null>(null)

const modalVisible = ref(false)
const submitting = ref(false)
/** null = 新建；否则为编辑中的应用主键 */
const editingId = ref<number | string | null>(null)
const form = reactive({
  appName: '',
  clientType: 'Confidential' as 'Confidential' | 'Public',
  homepage: '',
  appDescription: '',
  redirectUris: '',
  logo: '',
})
const clientTypeOptions = [
  {
    label: t('component.profile.oauth.type_confidential'),
    value: 'Confidential',
  },
  {
    label: t('component.profile.oauth.type_public'),
    value: 'Public',
  },
]

/** 服务端错误取本地化后的 detail（不带错误码前缀），其余取 message */
function messageOf(error: unknown): string | undefined {
  return error instanceof ApiError
    ? error.detail
    : (error as Error | undefined)?.message
}

/** 取本人创建的 OAuth 应用 */
async function loadApps() {
  loading.value = true
  try {
    apps.value = await apis.getMyOAuthAppsApi()
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.oauth.err_load_failed'))
  }
  finally {
    loading.value = false
  }
}

/** 打开新建弹窗，清空上一次填的 */
function openCreate() {
  editingId.value = null
  form.appName = ''
  form.clientType = 'Confidential'
  form.homepage = ''
  form.appDescription = ''
  form.redirectUris = ''
  form.logo = ''
  modalVisible.value = true
}

/** 打开编辑弹窗，带出这个应用现有的资料 */
function openEdit(app: MyOAuthAppItem) {
  editingId.value = app.basicId
  form.appName = app.appName
  form.clientType = app.clientType
  form.homepage = app.homepage ?? ''
  form.appDescription = app.appDescription ?? ''
  form.redirectUris = app.redirectUris ?? ''
  form.logo = app.logo ?? ''
  modalVisible.value = true
}

/** 保存新建或编辑，返回是否成功；失败时弹窗留着让用户改 */
async function handleSubmit() {
  // 应用名与回调地址必填，缺了不发请求
  if (!form.appName.trim()) {
    toast.danger(t('component.profile.oauth.err_name_required'))
    return false
  }
  if (!form.redirectUris.trim()) {
    toast.danger(t('component.profile.oauth.err_callback_required'))
    return false
  }

  submitting.value = true
  try {
    // 新建会带回一次性的客户端凭据，收进 newSecret 显示；编辑不换凭据，也不能改客户端类型
    if (editingId.value == null) {
      newSecret.value = await apis.createMyOAuthAppApi({
        appName: form.appName.trim(),
        clientType: form.clientType,
        homepage: form.homepage.trim() || undefined,
        appDescription: form.appDescription.trim() || undefined,
        redirectUris: form.redirectUris.trim(),
        logo: form.logo.trim() || undefined,
      })
      toast.success(t('component.profile.oauth.msg_created'))
    }
    else {
      await apis.updateMyOAuthAppApi({
        basicId: editingId.value,
        appName: form.appName.trim(),
        homepage: form.homepage.trim() || undefined,
        appDescription: form.appDescription.trim() || undefined,
        redirectUris: form.redirectUris.trim(),
        logo: form.logo.trim() || undefined,
      })
      toast.success(t('component.profile.oauth.msg_updated'))
    }
    modalVisible.value = false
    await loadApps()
    return true
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.oauth.err_save_failed'))
    return false
  }
  finally {
    submitting.value = false
  }
}

/** 重置客户端密钥，先确认；新密钥同样只显示这一次 */
function handleRegenerate(app: MyOAuthAppItem) {
  void dialog.confirm({
    badge: 'warning',
    title: t('component.profile.oauth.regenerate_title'),
    content: t('component.profile.oauth.regenerate_content', { name: app.appName }),
    okText: t('component.profile.oauth.confirm_regenerate'),
    cancelText: t('common.actions.cancel'),
    onOk: async () => {
      try {
        newSecret.value = await apis.regenerateMyOAuthAppSecretApi(app.basicId)
        toast.success(t('component.profile.oauth.msg_secret_regenerated'))
        await loadApps()
      }
      catch (e) {
        toast.danger(messageOf(e) || t('component.profile.oauth.err_save_failed'))
      }
    },
  })
}

/** 启用或停用应用 */
async function handleToggleStatus(app: MyOAuthAppItem, enabled: boolean) {
  try {
    await apis.updateMyOAuthAppStatusApi(app.basicId, enabled ? 'Enabled' : 'Disabled')
    toast.success(enabled
      ? t('component.profile.oauth.msg_enabled')
      : t('component.profile.oauth.msg_disabled'))
    await loadApps()
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.oauth.err_save_failed'))
    // 没改成也重取一次，让开关回到服务端的真实状态
    await loadApps()
  }
}

/** 删除应用，先确认 */
function handleDelete(app: MyOAuthAppItem) {
  void dialog.confirm({
    badge: 'error',
    tone: 'danger',
    title: t('component.profile.oauth.delete_title'),
    content: t('component.profile.oauth.delete_content', { name: app.appName }),
    okText: t('component.profile.oauth.confirm_delete'),
    cancelText: t('common.actions.cancel'),
    onOk: async () => {
      try {
        await apis.deleteMyOAuthAppApi(app.basicId)
        // 删的正是刚显示密钥的那个应用，密钥一并收起
        if (newSecret.value?.basicId === app.basicId) {
          newSecret.value = null
        }
        toast.success(t('component.profile.oauth.msg_deleted'))
        await loadApps()
      }
      catch (e) {
        toast.danger(messageOf(e) || t('component.profile.oauth.err_delete_failed'))
      }
    },
  })
}

/** 已授权的第三方应用（本人同意过的 OAuth 客户端） */
const consentsLoading = ref(false)
const consents = ref<OAuthConsentItem[]>([])

/** 应用名缺省时显示 ClientId */
function consentName(consent: OAuthConsentItem): string {
  return consent.appName || consent.clientId
}

/** 取本人授权过的第三方应用 */
async function loadConsents() {
  consentsLoading.value = true
  try {
    consents.value = await apis.getOAuthConsentsApi()
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.oauth.err_consents_load_failed'))
  }
  finally {
    consentsLoading.value = false
  }
}

/** 撤销给第三方应用的授权，先确认 */
function handleRevoke(consent: OAuthConsentItem) {
  void dialog.confirm({
    badge: 'error',
    tone: 'danger',
    title: t('component.profile.oauth.revoke_title'),
    content: t('component.profile.oauth.revoke_content', {
      name: consentName(consent),
    }),
    okText: t('component.profile.oauth.confirm_revoke'),
    cancelText: t('common.actions.cancel'),
    onOk: async () => {
      try {
        await apis.revokeOAuthConsentApi(consent.clientId)
        toast.success(t('component.profile.oauth.msg_revoked'))
        await loadConsents()
      }
      catch (e) {
        toast.danger(messageOf(e) || t('component.profile.oauth.err_revoke_failed'))
      }
    },
  })
}

/** 复制到剪贴板并提示结果 */
function copy(text: string) {
  void copyText(text, t('component.profile.oauth.msg_copied'))
}

// 自己的应用与授权过的应用各取各的，一个失败不影响另一个
onMounted(() => {
  void loadApps()
  void loadConsents()
})
</script>

<template>
  <div class="pf-tab-body">
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:blocks" width="16" />
            <span>{{ t('component.profile.oauth.section') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.oauth.section_desc') }}
          </div>
        </div>
        <div class="pf-section__extra">
          <XhButton variant="subtle" size="sm" tone="brand" @click="openCreate">
            <span><Icon icon="lucide:plus" /></span>
            {{ t('component.profile.oauth.btn_create') }}
          </XhButton>
        </div>
      </div>
      <div class="pf-section__body">
        <XhAlertRoot v-if="newSecret" tone="warning" class="pf-secret-alert">
          <XhAlertIndicator>
            <Icon icon="lucide:triangle-alert" width="16" height="16" />
          </XhAlertIndicator>
          <XhAlertContent>
            <XhAlertTitle>{{ t('component.profile.oauth.secret_alert_title') }}</XhAlertTitle>
            <XhAlertDescription>
              <div class="pf-secret-row">
                <span class="pf-secret-label">Client ID</span>
                <XhInputGroupRoot class="pf-secret-group">
                  <XInput :value="newSecret.clientId" read-only size="sm" aria-label="Client ID" />
                  <XhButton variant="subtle" size="sm" icon-only :aria-label="t('common.actions.copy')" @click="copy(newSecret.clientId)">
                    <span><Icon icon="lucide:copy" /></span>
                  </XhButton>
                </XhInputGroupRoot>
              </div>
              <div v-if="newSecret.clientType === 'Confidential' && newSecret.clientSecret" class="pf-secret-row">
                <span class="pf-secret-label">Secret</span>
                <XhInputGroupRoot class="pf-secret-group">
                  <XInput :value="newSecret.clientSecret" read-only size="sm" type="password" aria-label="Secret" />
                  <XhButton variant="subtle" size="sm" icon-only :aria-label="t('common.actions.copy')" @click="copy(newSecret.clientSecret)">
                    <span><Icon icon="lucide:copy" /></span>
                  </XhButton>
                </XhInputGroupRoot>
              </div>
              <div v-else class="pf-secret-public-hint">
                {{ t('component.profile.oauth.secret_alert_public') }}
              </div>
            </XhAlertDescription>
          </XhAlertContent>
        </XhAlertRoot>

        <div class="xh-loading-stage" :class="{ 'is-loading': loading }">
          <div class="xh-loading-stage__veil">
            <XhSpinner />
          </div>
          <XhEmptyStateRoot v-if="apps.length === 0 && !loading" class="pf-empty">
            <XhEmptyStateIndicator>
              <Icon icon="lucide:inbox" width="28" height="28" />
            </XhEmptyStateIndicator>
            <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
            <XhEmptyStateDescription>{{ t('component.profile.oauth.empty') }}</XhEmptyStateDescription>
          </XhEmptyStateRoot>
          <div v-else class="pf-list">
            <div v-for="app in apps" :key="String(app.basicId)" class="pf-list-item pf-credential">
              <div class="pf-list-body">
                <div class="pf-list-title pf-credential__name">
                  <span>{{ app.appName }}</span>
                  <XhTagRoot variant="subtle" size="sm" :tone="app.clientType === 'Public' ? 'info' : 'neutral'">
                    <XhTagLabel>
                      {{ app.clientType === 'Public' ? t('component.profile.oauth.tag_public') : t('component.profile.oauth.tag_confidential') }}
                    </XhTagLabel>
                  </XhTagRoot>
                  <XhTagRoot variant="subtle" size="sm" :tone="app.status === 'Enabled' ? 'success' : 'neutral'">
                    <XhTagLabel>
                      {{ app.status === 'Enabled' ? t('component.profile.oauth.tag_enabled') : t('component.profile.oauth.tag_disabled') }}
                    </XhTagLabel>
                  </XhTagRoot>
                </div>
                <div class="pf-credential__key">
                  <code>{{ app.clientId }}</code>
                  <XhButton size="sm" variant="ghost" icon-only :aria-label="t('common.actions.copy')" @click="copy(app.clientId)">
                    <span><Icon icon="lucide:copy" /></span>
                  </XhButton>
                </div>
                <div v-if="app.redirectUris" class="pf-list-desc pf-oauth__callback">
                  {{ t('component.profile.oauth.callback_label') }}: {{ app.redirectUris }}
                </div>
                <div class="pf-list-desc">
                  {{ t('component.profile.oauth.created_at', { time: formatDate(app.createdTime) }) }}
                </div>
              </div>
              <div class="pf-credential__actions">
                <XhSwitch
                  :title="t('component.profile.oauth.tooltip_toggle')"
                  :aria-label="t('component.profile.oauth.tooltip_toggle')"
                  size="sm"
                  :checked="app.status === 'Enabled'"
                  @update:checked="(v: boolean) => handleToggleStatus(app, v)"
                />
                <XTooltip :content="t('component.profile.oauth.tooltip_edit')">
                  <XhButton size="sm" variant="ghost" icon-only :aria-label="t('component.profile.oauth.tooltip_edit')" @click="openEdit(app)">
                    <span><Icon icon="lucide:pencil" /></span>
                  </XhButton>
                </XTooltip>
                <XTooltip :content="t('component.profile.oauth.tooltip_regenerate')">
                  <XhButton size="sm" variant="ghost" icon-only :aria-label="t('component.profile.oauth.tooltip_regenerate')" @click="handleRegenerate(app)">
                    <span><Icon icon="lucide:rotate-ccw" /></span>
                  </XhButton>
                </XTooltip>
                <XTooltip :content="t('component.profile.oauth.tooltip_delete')">
                  <XhButton size="sm" variant="ghost" tone="danger" icon-only :aria-label="t('component.profile.oauth.tooltip_delete')" @click="handleDelete(app)">
                    <span><Icon icon="lucide:trash-2" /></span>
                  </XhButton>
                </XTooltip>
              </div>
            </div>
          </div>
        </div>
      </div>
    </section>

    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:shield-check" width="16" />
            <span>{{ t('component.profile.oauth.consents_section') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.oauth.consents_section_desc') }}
          </div>
        </div>
      </div>
      <div class="pf-section__body">
        <div class="xh-loading-stage" :class="{ 'is-loading': consentsLoading }">
          <div class="xh-loading-stage__veil">
            <XhSpinner />
          </div>
          <XhEmptyStateRoot v-if="consents.length === 0 && !consentsLoading" class="pf-empty">
            <XhEmptyStateIndicator>
              <Icon icon="lucide:inbox" width="28" height="28" />
            </XhEmptyStateIndicator>
            <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
            <XhEmptyStateDescription>{{ t('component.profile.oauth.consents_empty') }}</XhEmptyStateDescription>
          </XhEmptyStateRoot>
          <div v-else class="pf-list">
            <div v-for="consent in consents" :key="consent.clientId" class="pf-list-item pf-credential">
              <!-- src / alt 是根部件的属性；没有 Logo 或加载失败时显示应用名首字母 -->
              <XhAvatarRoot class="shrink-0" size="lg" tone="brand" :src="consent.logo || undefined" :alt="consentName(consent)">
                <XhAvatarImage />
                <XhAvatarFallback>{{ consentName(consent).charAt(0).toUpperCase() }}</XhAvatarFallback>
              </XhAvatarRoot>
              <div class="pf-list-body">
                <div class="pf-list-title pf-credential__name">
                  <span>{{ consentName(consent) }}</span>
                  <XhTagRoot v-for="scope in consent.scopes" :key="scope" variant="subtle" size="sm" tone="neutral">
                    <XhTagLabel>{{ scope }}</XhTagLabel>
                  </XhTagRoot>
                </div>
                <div class="pf-list-desc">
                  {{ t('component.profile.oauth.consents_granted_at', { time: formatDate(consent.grantedTime) }) }}
                </div>
              </div>
              <div class="pf-credential__actions">
                <XTooltip :content="t('component.profile.oauth.tooltip_revoke')">
                  <XhButton size="sm" variant="ghost" tone="danger" icon-only :aria-label="t('component.profile.oauth.tooltip_revoke')" @click="handleRevoke(consent)">
                    <span><Icon icon="lucide:unlink" /></span>
                  </XhButton>
                </XTooltip>
              </div>
            </div>
          </div>
        </div>
      </div>
    </section>

    <XEditModal
      v-model:show="modalVisible"
      :width="520"
      :title="editingId == null ? t('component.profile.oauth.create_title') : t('component.profile.oauth.edit_title')"
      :save-text="t('component.profile.oauth.btn_submit')"
      :loading="submitting"
      @save="handleSubmit"
    >
      <div class="xh-edit-form-grid">
        <XhFieldRoot>
          <XhFieldLabel>{{ t('component.profile.oauth.field_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.appName" :placeholder="t('component.profile.oauth.field_name_ph')" :max-length="100" />
          </XhFieldControl>
          <XhFieldErrorText />
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('component.profile.oauth.field_type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.clientType" :options="clientTypeOptions" :disabled="editingId != null" />
          </XhFieldControl>
          <XhFieldErrorText />
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('component.profile.oauth.field_callback') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="form.redirectUris"
              type="textarea"
              :placeholder="t('component.profile.oauth.field_callback_ph')"
              :autosize="{ minRows: 2, maxRows: 4 }"
              :max-length="2000"
            />
          </XhFieldControl>
          <XhFieldErrorText />
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('component.profile.oauth.field_homepage') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.homepage" placeholder="https://example.com" :max-length="200" />
          </XhFieldControl>
          <XhFieldErrorText />
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('component.profile.oauth.field_logo') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.logo" placeholder="https://example.com/logo.png" :max-length="500" />
          </XhFieldControl>
          <XhFieldErrorText />
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('component.profile.oauth.field_desc') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="form.appDescription"
              type="textarea"
              :placeholder="t('component.profile.oauth.field_desc_ph')"
              :autosize="{ minRows: 2, maxRows: 3 }"
              :max-length="500"
            />
          </XhFieldControl>
          <XhFieldErrorText />
        </XhFieldRoot>
      </div>
    </XEditModal>
  </div>
</template>

<style src="./profile-shared.css" />

<style scoped>
.pf-secret-alert {
  margin-bottom: 16px;
}

.pf-secret-row {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2_5);
  margin-top: 8px;
}

.pf-secret-label {
  flex-shrink: 0;
  width: 68px;
  font-size: var(--xh-font-size-xs);
  font-family: var(--xh-font-family-mono);
  opacity: 0.75;
}

.pf-secret-public-hint {
  margin-top: 8px;
  font-size: var(--xh-font-size-xs);
  opacity: 0.75;
}

.pf-credential {
  align-items: center;
}

.pf-credential__name {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
}

.pf-credential__key {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1);
  margin: 2px 0;
}

.pf-credential__key code {
  font-size: var(--xh-font-size-xs);
  font-family: var(--xh-font-family-mono);
  opacity: 0.85;
}

.pf-credential__actions {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  flex-shrink: 0;
}

.pf-oauth__callback {
  word-break: break-all;
}
</style>
