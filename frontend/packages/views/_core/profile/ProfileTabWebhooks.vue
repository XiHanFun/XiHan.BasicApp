<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { MyWebhookSubscriptionItem, MyWebhookSubscriptionSecret, WebhookEventTypeItem } from '~/types'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot, XhAlertTitle, XhButton, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhFieldControl, XhFieldLabel, XhFieldRoot, XhInputGroupRoot, XhSpinner, XhSwitch, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { XCombobox, XEditModal, XFieldLabel, XInput, XNumberInput, XTooltip } from '~/components'
import { dialog, toast } from '~/composables'
import { Icon } from '~/iconify'
import { ApiError } from '~/request'
import { useAppContext } from '~/stores'
import { formatDate, webhookEventLabels, webhookEventNamesText, webhookEventTypesHint } from '~/utils'
import { useCopyText } from './use-copy-text'

/**
 * 个人中心「Webhook 订阅」：本人在当前一侧的订阅，新建即启用
 *
 * 签名密钥只在新建与重置后显示一次；连续失败达到阈值被自动停用的，修好接收方后打开开关即恢复
 */
defineOptions({ name: 'ProfileTabWebhooks' })

const { apis } = useAppContext()
const { t } = useI18n()
const { copyText } = useCopyText()

/** 失败阈值的取值范围与缺省值（与后端一致） */
const THRESHOLD = { min: 1, max: 1000, initial: 10 } as const

const loading = ref(false)
const subscriptions = ref<MyWebhookSubscriptionItem[]>([])
const eventTypes = ref<WebhookEventTypeItem[]>([])
/** 一次性签名密钥（新建或重置后展示，离开页面即不可再见） */
const newSecret = ref<MyWebhookSubscriptionSecret | null>(null)

const modalVisible = ref(false)
const submitting = ref(false)
/** null = 新建；否则为编辑中的订阅 */
const editingId = ref<string | null>(null)
const form = reactive({
  name: '',
  url: '',
  eventTypes: [] as string[],
  successText: '',
  failureThreshold: THRESHOLD.initial as null | number,
  remark: '',
})

/** 事件选项：标签是当前语言的名称，主题作副文本，按两者都能筛 */
const eventOptions = computed(() => eventTypes.value.map(item => ({
  label: item.name,
  value: item.type,
  description: item.type,
})))

/** 卡片上的事件：显示名称、悬停看主题，下线了的事件照旧显示主题 */
function eventsOf(subscription: MyWebhookSubscriptionItem): { text: string, hint: string } {
  const labels = webhookEventLabels(subscription.eventTypes, eventTypes.value)
  return {
    text: webhookEventNamesText(labels),
    hint: webhookEventTypesHint(labels),
  }
}

/** 服务端错误取本地化后的 detail（不带错误码前缀），其余取 message */
function messageOf(error: unknown): string | undefined {
  return error instanceof ApiError
    ? error.detail
    : (error as Error | undefined)?.message
}

/** http / https 的完整地址，不带用户信息与片段；内网与回环由后端按出站策略再核对 */
function isWebhookUrl(value: string): boolean {
  try {
    const url = new URL(value.trim())
    return (url.protocol === 'http:' || url.protocol === 'https:') && !url.username && !url.password && !url.hash
  }
  catch {
    return false
  }
}

/** 订阅状态 → 标签；被系统自动停用的用危险色，本人停用的用中性色 */
function statusTag(status: MyWebhookSubscriptionItem['status']): { label: string, tone: 'danger' | 'neutral' | 'success' } {
  switch (status) {
    case 'Enabled': return {
      label: t('component.profile.webhooks.tag_enabled'),
      tone: 'success',
    }
    case 'AutoDisabled': return {
      label: t('component.profile.webhooks.tag_auto_disabled'),
      tone: 'danger',
    }
    default: return {
      label: t('component.profile.webhooks.tag_disabled'),
      tone: 'neutral',
    }
  }
}

/** 取本人在当前一侧的订阅 */
async function loadSubscriptions() {
  loading.value = true
  try {
    subscriptions.value = await apis.getMyWebhookSubscriptionsApi()
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.webhooks.err_load_failed'))
  }
  finally {
    loading.value = false
  }
}

/** 取可订阅的事件清单，供弹窗里选、卡片上显示名称 */
async function loadEventTypes() {
  try {
    eventTypes.value = await apis.getWebhookEventTypesApi()
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.webhooks.err_events_load_failed'))
  }
}

/** 打开新建弹窗，清空上一次填的 */
function openCreate() {
  editingId.value = null
  form.name = ''
  form.url = ''
  form.eventTypes = []
  form.successText = ''
  form.failureThreshold = THRESHOLD.initial
  form.remark = ''
  modalVisible.value = true
}

/** 打开编辑弹窗，带出这条订阅现有的内容 */
function openEdit(subscription: MyWebhookSubscriptionItem) {
  editingId.value = subscription.id
  form.name = subscription.name
  form.url = subscription.url
  form.eventTypes = [...subscription.eventTypes]
  form.successText = subscription.successText ?? ''
  form.failureThreshold = subscription.failureThreshold
  form.remark = subscription.remark ?? ''
  modalVisible.value = true
}

/** 表单的第一处问题；都好为空 */
function problemOf(): string | null {
  if (!form.name.trim())
    return t('component.profile.webhooks.err_name_required')
  if (!isWebhookUrl(form.url))
    return t('component.profile.webhooks.err_url_invalid')
  if (form.eventTypes.length === 0)
    return t('component.profile.webhooks.err_events_required')
  const threshold = form.failureThreshold
  if (threshold === null || !Number.isInteger(threshold) || threshold < THRESHOLD.min || threshold > THRESHOLD.max)
    return t('component.profile.webhooks.err_threshold_invalid', { min: THRESHOLD.min, max: THRESHOLD.max })
  return null
}

/** 保存新建或编辑，返回是否成功；失败时弹窗留着让用户改 */
async function handleSubmit() {
  const problem = problemOf()
  if (problem) {
    toast.danger(problem)
    return false
  }

  const input = {
    name: form.name.trim(),
    url: form.url.trim(),
    eventTypes: [...form.eventTypes],
    successText: form.successText || null,
    failureThreshold: form.failureThreshold ?? THRESHOLD.initial,
    remark: form.remark.trim() || null,
  }
  submitting.value = true
  try {
    // 新建会带回一次性的签名密钥，收进 newSecret 显示；编辑不换密钥
    if (editingId.value === null) {
      newSecret.value = await apis.createMyWebhookSubscriptionApi(input)
      toast.success(t('component.profile.webhooks.msg_created'))
    }
    else {
      await apis.updateMyWebhookSubscriptionApi(editingId.value, input)
      toast.success(t('component.profile.webhooks.msg_updated'))
    }
    modalVisible.value = false
    await loadSubscriptions()
    return true
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.webhooks.err_save_failed'))
    return false
  }
  finally {
    submitting.value = false
  }
}

/** 重置签名密钥，先确认；新密钥同样只显示这一次 */
function handleRegenerate(subscription: MyWebhookSubscriptionItem) {
  void dialog.confirm({
    badge: 'warning',
    title: t('component.profile.webhooks.regenerate_title'),
    content: t('component.profile.webhooks.regenerate_content', { name: subscription.name }),
    okText: t('component.profile.webhooks.confirm_regenerate'),
    cancelText: t('common.actions.cancel'),
    onOk: async () => {
      try {
        newSecret.value = await apis.resetMyWebhookSubscriptionSecretApi(subscription.id)
        toast.success(t('component.profile.webhooks.msg_secret_regenerated'))
      }
      catch (e) {
        toast.danger(messageOf(e) || t('component.profile.webhooks.err_save_failed'))
      }
    },
  })
}

/** 启用或停用订阅；被自动停用的重新启用也走这里 */
async function handleToggleStatus(subscription: MyWebhookSubscriptionItem, enabled: boolean) {
  try {
    await apis.updateMyWebhookSubscriptionStatusApi(subscription.id, enabled)
    toast.success(enabled
      ? t('component.profile.webhooks.msg_enabled')
      : t('component.profile.webhooks.msg_disabled'))
  }
  catch (e) {
    toast.danger(messageOf(e) || t('component.profile.webhooks.err_save_failed'))
  }
  // 成不成都重取，让开关与连续失败次数回到服务端的真实状态
  await loadSubscriptions()
}

/** 删除订阅，先确认 */
function handleDelete(subscription: MyWebhookSubscriptionItem) {
  void dialog.confirm({
    badge: 'error',
    tone: 'danger',
    title: t('component.profile.webhooks.delete_title'),
    content: t('component.profile.webhooks.delete_content', { name: subscription.name }),
    okText: t('component.profile.webhooks.confirm_delete'),
    cancelText: t('common.actions.cancel'),
    onOk: async () => {
      try {
        await apis.deleteMyWebhookSubscriptionApi(subscription.id)
        // 删的正是刚显示密钥的那条，密钥一并收起
        if (newSecret.value?.id === subscription.id) {
          newSecret.value = null
        }
        toast.success(t('component.profile.webhooks.msg_deleted'))
        await loadSubscriptions()
      }
      catch (e) {
        toast.danger(messageOf(e) || t('component.profile.webhooks.err_delete_failed'))
      }
    },
  })
}

/** 复制到剪贴板并提示结果 */
function copy(text: string) {
  void copyText(text, t('component.profile.webhooks.msg_copied'))
}

// 订阅与事件清单各取各的，一个失败不影响另一个
onMounted(() => {
  void loadSubscriptions()
  void loadEventTypes()
})
</script>

<template>
  <div class="pf-tab-body">
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:send" width="16" />
            <span>{{ t('component.profile.webhooks.section') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.webhooks.section_desc') }}
          </div>
        </div>
        <div class="pf-section__extra">
          <XhButton variant="subtle" size="sm" tone="brand" @click="openCreate">
            <span><Icon icon="lucide:plus" /></span>
            {{ t('component.profile.webhooks.btn_create') }}
          </XhButton>
        </div>
      </div>
      <div class="pf-section__body">
        <XhAlertRoot v-if="newSecret" tone="warning" class="pf-webhook-secret">
          <XhAlertIndicator>
            <Icon icon="lucide:triangle-alert" width="16" height="16" />
          </XhAlertIndicator>
          <XhAlertContent>
            <XhAlertTitle>{{ t('component.profile.webhooks.secret_alert_title') }}</XhAlertTitle>
            <XhAlertDescription>
              <XhInputGroupRoot class="pf-webhook-secret__group">
                <XInput :value="newSecret.secret" read-only size="sm" type="password" :aria-label="t('component.profile.webhooks.secret_label')" />
                <XhButton variant="subtle" size="sm" icon-only :aria-label="t('common.actions.copy')" @click="copy(newSecret.secret)">
                  <span><Icon icon="lucide:copy" /></span>
                </XhButton>
              </XhInputGroupRoot>
              <div class="pf-webhook-secret__hint">
                {{ t('component.profile.webhooks.secret_alert_desc') }}
              </div>
            </XhAlertDescription>
          </XhAlertContent>
        </XhAlertRoot>

        <div class="xh-loading-stage" :class="{ 'is-loading': loading }">
          <div class="xh-loading-stage__veil">
            <XhSpinner />
          </div>
          <XhEmptyStateRoot v-if="subscriptions.length === 0 && !loading" class="pf-empty">
            <XhEmptyStateIndicator>
              <Icon icon="lucide:inbox" width="28" height="28" />
            </XhEmptyStateIndicator>
            <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
            <XhEmptyStateDescription>{{ t('component.profile.webhooks.empty') }}</XhEmptyStateDescription>
          </XhEmptyStateRoot>
          <div v-else class="pf-list">
            <div v-for="subscription in subscriptions" :key="subscription.id" class="pf-list-item pf-webhook">
              <div class="pf-list-body">
                <div class="pf-list-title pf-webhook__name">
                  <span>{{ subscription.name }}</span>
                  <XhTagRoot variant="subtle" size="sm" :tone="statusTag(subscription.status).tone">
                    <XhTagLabel>{{ statusTag(subscription.status).label }}</XhTagLabel>
                  </XhTagRoot>
                </div>
                <code class="pf-webhook__url">{{ subscription.url }}</code>
                <div class="pf-list-desc pf-webhook__events" :title="eventsOf(subscription).hint || undefined">
                  {{ eventsOf(subscription).text }}
                </div>
                <div v-if="subscription.status === 'AutoDisabled'" class="pf-list-desc pf-webhook__warning">
                  {{ t('component.profile.webhooks.auto_disabled_hint', { count: subscription.failureThreshold, time: subscription.autoDisabledTime ? formatDate(subscription.autoDisabledTime) : '-' }) }}
                </div>
                <div class="pf-list-desc">
                  {{ t('component.profile.webhooks.failures', { count: subscription.consecutiveFailures, threshold: subscription.failureThreshold }) }}
                  · {{ t('component.profile.webhooks.created_at', { time: formatDate(subscription.createdTime) }) }}
                </div>
              </div>
              <div class="pf-webhook__actions">
                <XhSwitch
                  :title="t('component.profile.webhooks.tooltip_toggle')"
                  :aria-label="t('component.profile.webhooks.tooltip_toggle')"
                  size="sm"
                  :checked="subscription.status === 'Enabled'"
                  @update:checked="(v: boolean) => handleToggleStatus(subscription, v)"
                />
                <XTooltip :content="t('component.profile.webhooks.tooltip_edit')">
                  <XhButton size="sm" variant="ghost" icon-only :aria-label="t('component.profile.webhooks.tooltip_edit')" @click="openEdit(subscription)">
                    <span><Icon icon="lucide:pencil" /></span>
                  </XhButton>
                </XTooltip>
                <XTooltip :content="t('component.profile.webhooks.tooltip_regenerate')">
                  <XhButton size="sm" variant="ghost" icon-only :aria-label="t('component.profile.webhooks.tooltip_regenerate')" @click="handleRegenerate(subscription)">
                    <span><Icon icon="lucide:rotate-ccw" /></span>
                  </XhButton>
                </XTooltip>
                <XTooltip :content="t('component.profile.webhooks.tooltip_delete')">
                  <XhButton size="sm" variant="ghost" tone="danger" icon-only :aria-label="t('component.profile.webhooks.tooltip_delete')" @click="handleDelete(subscription)">
                    <span><Icon icon="lucide:trash-2" /></span>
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
      :title="editingId === null ? t('component.profile.webhooks.create_title') : t('component.profile.webhooks.edit_title')"
      :save-text="t('component.profile.webhooks.btn_submit')"
      :loading="submitting"
      @save="handleSubmit"
    >
      <div class="xh-edit-form-grid">
        <XhFieldRoot required>
          <XhFieldLabel>{{ t('component.profile.webhooks.field_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.name" :placeholder="t('component.profile.webhooks.field_name_ph')" :max-length="100" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot required>
          <XFieldLabel :help="t('component.profile.webhooks.help_threshold')">
            {{ t('component.profile.webhooks.field_threshold') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.failureThreshold" :precision="0" :min="THRESHOLD.min" :max="THRESHOLD.max" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2" required>
          <XFieldLabel :help="t('component.profile.webhooks.help_url')">
            {{ t('component.profile.webhooks.field_url') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.url" placeholder="https://example.com/webhooks" :max-length="2000" autocomplete="off" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2" required>
          <XFieldLabel :help="t('component.profile.webhooks.help_events')">
            {{ t('component.profile.webhooks.field_events') }}
          </XFieldLabel>
          <XhFieldControl>
            <XCombobox v-model:value="form.eventTypes" multiple clearable :options="eventOptions" :placeholder="t('component.profile.webhooks.field_events_ph')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XFieldLabel :help="t('component.profile.webhooks.help_success_text')">
            {{ t('component.profile.webhooks.field_success_text') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.successText" :placeholder="t('component.profile.webhooks.field_success_text_ph')" :max-length="256" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('component.profile.webhooks.field_remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" type="textarea" :rows="2" :max-length="500" />
          </XhFieldControl>
        </XhFieldRoot>
      </div>
    </XEditModal>
  </div>
</template>

<style src="./profile-shared.css" />

<style scoped>
.pf-webhook-secret {
  margin-block-end: var(--xh-space-4);
}

.pf-webhook-secret__group {
  margin-block-start: var(--xh-space-2);
}

.pf-webhook-secret__hint {
  margin-block-start: var(--xh-space-2);
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-muted);
}

.pf-webhook {
  align-items: center;
}

.pf-webhook__name {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
}

.pf-webhook__url {
  display: block;
  margin-block: var(--xh-space-0_5);
  font-size: var(--xh-font-size-xs);
  font-family: var(--xh-font-family-mono);
  word-break: break-all;
  color: var(--xh-fg-muted);
}

.pf-webhook__events {
  overflow-wrap: anywhere;
}

.pf-webhook__warning {
  color: var(--xh-fg-danger);
}

.pf-webhook__actions {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  flex-shrink: 0;
}
</style>
