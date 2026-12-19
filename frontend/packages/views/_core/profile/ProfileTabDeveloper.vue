<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { ApiCallSettings, ApiCredentialItem, ApiCredentialSecret } from '~/types'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot, XhAlertTitle, XhButton, XhButtonIndicator, XhButtonLabel, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhInputGroupRoot, XhSpinner, XhSwitch, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XInput, XSelect, XTooltip } from '~/components'
import { dialog, toast } from '~/composables'
import { Icon } from '~/iconify'
import { ApiError } from '~/request'
import { useAppContext } from '~/stores'
import { formatDate } from '~/utils'
import { useCopyText } from './use-copy-text'

/**
 * 开发者页签：本人的 API 凭证，以及调用时的签名算法与 IP 白名单
 *
 * 凭证密钥只在创建或滚动后显示这一次，离开页面就再也看不到；签名算法与白名单作用于本人全部凭证，验签时服务端读取
 */
defineOptions({ name: 'ProfileTabDeveloper' })

const { apis } = useAppContext()
const { t } = useI18n()
const { copyText } = useCopyText()

// ── API 凭证 ─────────────────────────────────────────────────────
const credentialsLoading = ref(false)
const credentials = ref<ApiCredentialItem[]>([])
/** 一次性密钥（仅创建/滚动后展示，离开页面即不可再见） */
const newSecret = ref<ApiCredentialSecret | null>(null)

const createModalVisible = ref(false)
const createSubmitting = ref(false)
const createName = ref('')

/** 服务端错误取本地化后的 detail（不带错误码前缀），其余取 message */
function messageOf(error: unknown): string | undefined {
  return error instanceof ApiError
    ? error.detail
    : (error as Error | undefined)?.message
}

/** 取本人的 API 凭证 */
async function loadCredentials() {
  credentialsLoading.value = true
  try {
    credentials.value = await apis.getApiCredentialsApi()
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.developer.err_load_failed'))
  }
  finally {
    credentialsLoading.value = false
  }
}

/** 打开新建凭证弹窗 */
function openCreateModal() {
  createName.value = ''
  createModalVisible.value = true
}

/** 新建凭证；密钥只在这次返回，收进 newSecret 显示 */
async function handleCreateCredential() {
  createSubmitting.value = true
  try {
    newSecret.value = await apis.createApiCredentialApi(createName.value.trim() || undefined)
    createModalVisible.value = false
    toast.success(t('component.profile.developer.msg_credential_created'))
    await loadCredentials()
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.developer.err_create_failed'))
  }
  finally {
    createSubmitting.value = false
  }
}

/** 滚动密钥前先确认，新密钥同样只显示这一次 */
function handleRotateSecret(cred: ApiCredentialItem) {
  void dialog.confirm({
    badge: 'warning',
    title: t('component.profile.developer.rotate_title'),
    content: t('component.profile.developer.rotate_content', { name: cred.credentialName }),
    okText: t('component.profile.developer.confirm_rotate'),
    cancelText: t('common.actions.cancel'),
    onOk: async () => {
      try {
        newSecret.value = await apis.rotateApiCredentialSecretApi(cred.basicId)
        toast.success(t('component.profile.developer.msg_secret_rotated'))
        await loadCredentials()
      }
      catch (e) {
        toast.danger(messageOf(e) || t('component.profile.developer.err_rotate_failed'))
      }
    },
  })
}

/** 启用或停用凭证 */
async function handleToggleStatus(cred: ApiCredentialItem, enabled: boolean) {
  try {
    await apis.updateApiCredentialStatusApi(cred.basicId, enabled ? 'Enabled' : 'Disabled')
    toast.success(enabled
      ? t('component.profile.developer.msg_credential_enabled')
      : t('component.profile.developer.msg_credential_disabled'))
    await loadCredentials()
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.developer.err_update_status_failed'))
    // 没改成也重新取一次，让开关回到真实状态
    await loadCredentials()
  }
}

/** 删除凭证前先确认 */
function handleDeleteCredential(cred: ApiCredentialItem) {
  void dialog.confirm({
    badge: 'error',
    tone: 'danger',
    title: t('component.profile.developer.delete_title'),
    content: t('component.profile.developer.delete_content', { name: cred.credentialName, key: cred.appKey }),
    okText: t('component.profile.developer.confirm_delete'),
    cancelText: t('common.actions.cancel'),
    onOk: async () => {
      try {
        await apis.deleteApiCredentialApi(cred.basicId)
        // 删的正是刚显示密钥的那条，一并收起
        if (newSecret.value?.basicId === cred.basicId) {
          newSecret.value = null
        }
        toast.success(t('component.profile.developer.msg_credential_deleted'))
        await loadCredentials()
      }
      catch (e) {
        toast.danger(messageOf(e) || t('component.profile.developer.err_delete_failed'))
      }
    },
  })
}

/** 复制到剪贴板并提示结果 */
function copy(text: string) {
  void copyText(text, t('component.profile.developer.msg_copied'))
}

// ── 调用安全设置（签名算法 + IP 白名单，作用于本人全部凭证，验签时服务端读取） ──
const settingsSaving = ref(false)
const signAlgorithm = ref('HmacSHA256')
const ipWhitelist = ref('')
const signAlgorithmOptions = ref([
  { label: 'HmacSHA256', value: 'HmacSHA256' },
  { label: 'HmacSHA512', value: 'HmacSHA512' },
])

/** 把服务端返回的调用设置填进表单，白名单一行一个 */
function applyOpenApiSettings(settings: ApiCallSettings) {
  signAlgorithm.value = settings.signAlgorithm
  ipWhitelist.value = settings.ipWhitelist.join('\n')
  signAlgorithmOptions.value = settings.algorithms.map(value => ({ label: value, value }))
}

/** 取签名算法与 IP 白名单 */
async function loadOpenApiSettings() {
  try {
    applyOpenApiSettings(await apis.getApiCallSettingsApi())
  }
  catch {
    // 设置缺省即默认值，加载失败不打扰
  }
}

/** 保存签名算法与 IP 白名单，以服务端返回的为准 */
async function handleSaveOpenApiSettings() {
  // 每行一个 IP（v4 / v6）或 CIDR 网段；格式由服务端校验，不合法的那一条随错误文案返回
  settingsSaving.value = true
  try {
    applyOpenApiSettings(await apis.saveApiCallSettingsApi({
      signAlgorithm: signAlgorithm.value,
      ipWhitelist: ipWhitelist.value.split('\n').map(line => line.trim()).filter(Boolean),
    }))
    toast.success(t('component.profile.developer.msg_settings_saved'))
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.developer.err_save_failed'))
  }
  finally {
    settingsSaving.value = false
  }
}

// 凭证与调用设置各取各的，一个失败不影响另一个
onMounted(() => {
  void loadCredentials()
  void loadOpenApiSettings()
})
</script>

<template>
  <div class="pf-tab-body">
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:key" width="16" />
            <span>{{ t('component.profile.developer.section_credentials') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.developer.section_credentials_desc') }}
          </div>
        </div>
        <div class="pf-section__extra">
          <XhButton variant="subtle" size="sm" tone="brand" @click="openCreateModal">
            <span><Icon icon="lucide:plus" /></span>
            {{ t('component.profile.developer.btn_create_credential') }}
          </XhButton>
        </div>
      </div>
      <div class="pf-section__body">
        <XhAlertRoot v-if="newSecret" tone="warning" class="pf-secret-alert">
          <XhAlertIndicator>
            <Icon icon="lucide:triangle-alert" width="16" height="16" />
          </XhAlertIndicator>
          <XhAlertContent>
            <XhAlertTitle>{{ t('component.profile.developer.secret_alert_title') }}</XhAlertTitle>
            <XhAlertDescription>
              <div class="pf-secret-row">
                <span class="pf-secret-label">AppKey</span>
                <XhInputGroupRoot class="pf-secret-group">
                  <XInput :value="newSecret.appKey" read-only size="sm" aria-label="AppKey" />
                  <XhButton variant="subtle" size="sm" icon-only :aria-label="t('common.actions.copy')" @click="copy(newSecret.appKey)">
                    <span><Icon icon="lucide:copy" /></span>
                  </XhButton>
                </XhInputGroupRoot>
              </div>
              <div class="pf-secret-row">
                <span class="pf-secret-label">Secret</span>
                <XhInputGroupRoot class="pf-secret-group">
                  <XInput :value="newSecret.appSecret" read-only size="sm" type="password" aria-label="Secret" />
                  <XhButton variant="subtle" size="sm" icon-only :aria-label="t('common.actions.copy')" @click="copy(newSecret.appSecret)">
                    <span><Icon icon="lucide:copy" /></span>
                  </XhButton>
                </XhInputGroupRoot>
              </div>
            </XhAlertDescription>
          </XhAlertContent>
        </XhAlertRoot>

        <div class="xh-loading-stage" :class="{ 'is-loading': credentialsLoading }">
          <div class="xh-loading-stage__veil">
            <XhSpinner />
          </div>
          <XhEmptyStateRoot v-if="credentials.length === 0 && !credentialsLoading" class="pf-empty">
            <XhEmptyStateIndicator>
              <Icon icon="lucide:inbox" width="28" height="28" />
            </XhEmptyStateIndicator>
            <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
            <XhEmptyStateDescription>{{ t('component.profile.developer.empty_credentials') }}</XhEmptyStateDescription>
          </XhEmptyStateRoot>
          <div v-else class="pf-list">
            <div v-for="cred in credentials" :key="String(cred.basicId)" class="pf-list-item pf-credential">
              <div class="pf-list-body">
                <div class="pf-list-title pf-credential__name">
                  <span>{{ cred.credentialName }}</span>
                  <XhTagRoot variant="subtle" size="sm" :tone="cred.status === 'Enabled' ? 'success' : 'neutral'">
                    <XhTagLabel>
                      {{ cred.status === 'Enabled' ? t('component.profile.developer.tag_enabled') : t('component.profile.developer.tag_disabled') }}
                    </XhTagLabel>
                  </XhTagRoot>
                </div>
                <div class="pf-credential__key">
                  <code>{{ cred.appKey }}</code>
                  <XhButton size="sm" variant="ghost" icon-only :aria-label="t('common.actions.copy')" @click="copy(cred.appKey)">
                    <span><Icon icon="lucide:copy" /></span>
                  </XhButton>
                </div>
                <div class="pf-list-desc">
                  {{ t('component.profile.developer.created_at', { time: formatDate(cred.createdTime) }) }}
                  <template v-if="cred.lastUsedTime">
                    · {{ t('component.profile.developer.last_used', { time: formatDate(cred.lastUsedTime) }) }}
                  </template>
                  <template v-else>
                    · {{ t('component.profile.developer.never_used') }}
                  </template>
                </div>
              </div>
              <div class="pf-credential__actions">
                <XhSwitch
                  :title="t('component.profile.developer.tooltip_toggle_status')"
                  :aria-label="t('component.profile.developer.tooltip_toggle_status')"
                  size="sm"
                  :checked="cred.status === 'Enabled'"
                  @update:checked="(v: boolean) => handleToggleStatus(cred, v)"
                />
                <XTooltip :content="t('component.profile.developer.tooltip_rotate')">
                  <XhButton size="sm" variant="ghost" icon-only :aria-label="t('component.profile.developer.tooltip_rotate')" @click="handleRotateSecret(cred)">
                    <span><Icon icon="lucide:rotate-ccw" /></span>
                  </XhButton>
                </XTooltip>
                <XTooltip :content="t('component.profile.developer.tooltip_delete')">
                  <XhButton size="sm" variant="ghost" tone="danger" icon-only :aria-label="t('component.profile.developer.tooltip_delete')" @click="handleDeleteCredential(cred)">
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
            <span>{{ t('component.profile.developer.section_call_security') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.developer.section_call_security_desc') }}
          </div>
        </div>
      </div>
      <div class="pf-section__body">
        <div class="pf-setting-list">
          <div class="pf-setting-row">
            <div class="pf-setting-row__main">
              <div class="pf-setting-row__label">
                {{ t('component.profile.developer.field_sign_algorithm') }}
              </div>
              <div class="pf-setting-row__desc">
                {{ t('component.profile.developer.field_sign_algorithm_desc') }}
              </div>
            </div>
            <div class="pf-setting-row__control">
              <XSelect v-model:value="signAlgorithm" :options="signAlgorithmOptions" class="pf-field" size="sm" :aria-label="t('component.profile.developer.field_sign_algorithm')" />
            </div>
          </div>
          <div class="pf-setting-row pf-setting-row--block">
            <div class="pf-setting-row__main">
              <div class="pf-setting-row__label">
                {{ t('component.profile.developer.field_ip_whitelist') }}
              </div>
              <div class="pf-setting-row__desc">
                {{ t('component.profile.developer.field_ip_whitelist_desc') }}
              </div>
            </div>
            <XInput
              v-model:value="ipWhitelist"
              type="textarea"
              placeholder="192.168.1.1&#10;10.0.0.0/24"
              :autosize="{ minRows: 3, maxRows: 6 }"
              :aria-label="t('component.profile.developer.field_ip_whitelist')"
            />
          </div>
        </div>
      </div>
      <div class="pf-section__actions">
        <XhButton variant="subtle" tone="brand" size="sm" :loading="settingsSaving" @click="handleSaveOpenApiSettings">
          <XhButtonIndicator />
          <XhButtonLabel>{{ t('component.profile.developer.btn_save_settings') }}</XhButtonLabel>
        </XhButton>
      </div>
    </section>

    <XEditModal
      v-model:show="createModalVisible"
      :title="t('component.profile.developer.create_modal_title')"
      :save-text="t('component.profile.developer.btn_create')"
      :loading="createSubmitting"
      @save="handleCreateCredential"
    >
      <div class="pf-create-form">
        <div class="pf-create-form__tip">
          {{ t('component.profile.developer.create_form_tip') }}
        </div>
        <div class="xh-edit-form-grid">
          <XhFieldRoot class="xh-span-2">
            <XhFieldLabel>{{ t('component.profile.developer.create_name_label') }}</XhFieldLabel>
            <XhFieldControl>
              <XInput v-model:value="createName" :placeholder="t('component.profile.developer.create_name_placeholder')" :max-length="100" show-count @enter="handleCreateCredential" />
            </XhFieldControl>
            <XhFieldErrorText />
          </XhFieldRoot>
        </div>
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
  width: 52px;
  font-size: var(--xh-font-size-xs);
  font-family: var(--xh-font-family-mono);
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

.pf-create-form__tip {
  margin-bottom: 8px;
  font-size: var(--xh-font-size-sm);
  opacity: 0.7;
}
</style>
