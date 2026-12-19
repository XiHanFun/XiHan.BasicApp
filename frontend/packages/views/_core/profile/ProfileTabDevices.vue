<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { TrustedDeviceItem, UserSessionItem } from '~/types'
import { XhButton, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhFlex, XhPopconfirmCancelTrigger, XhPopconfirmConfirmTrigger, XhPopconfirmContent, XhPopconfirmPositioner, XhPopconfirmRoot, XhPopconfirmTitle, XhPopconfirmTrigger, XhSpinner, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { dialog, toast } from '~/composables'
import { Icon } from '~/iconify'
import { ApiError } from '~/request'
import { useAppContext } from '~/stores'
import { formatDate } from '~/utils'

/**
 * 登录设备页签：本人在线的会话与记住了的受信设备，可逐个下线或取消信任
 *
 * 从安全提醒的「不是我」进来时一进页就问要不要处置：下线别处的会话并取消全部设备的信任
 * 平台没开放「记住这台设备」时不出受信设备这一节
 */
defineOptions({ name: 'ProfileTabDevices' })

/** notMe：从安全提醒的「不是我」进来，一进页就问要不要处置 */
const props = defineProps<{ notMe?: boolean }>()

const { apis } = useAppContext()
const { t } = useI18n()

const sessionsLoading = ref(false)
const sessions = ref<UserSessionItem[]>([])
/** 取到过列表才为真：没取到之前不出「没有会话」的空态 */
const sessionsLoaded = ref(false)

/** 服务端错误取本地化后的 detail（不带错误码前缀），其余取 message */
function messageOf(error: unknown): string | undefined {
  return error instanceof ApiError
    ? error.detail
    : (error as Error | undefined)?.message
}

/** 取本人在线的会话；失败只提示，留着上一次的列表 */
async function loadSessions() {
  sessionsLoading.value = true
  try {
    sessions.value = await apis.getSessionsApi()
    sessionsLoaded.value = true
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.devices.err_load_failed'))
  }
  finally {
    sessionsLoading.value = false
  }
}

/** 下线一个会话，成功后重取列表 */
async function handleRevokeSession(sid: string) {
  try {
    await apis.revokeSessionApi(sid)
    toast.success(t('component.profile.devices.msg_device_logged_out'))
    await loadSessions()
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.devices.err_operation_failed'))
  }
}

/** 下线当前会话以外的全部会话，先确认再做 */
function handleRevokeOthers() {
  const cnt = sessions.value.filter(s => !s.isCurrent).length
  // 只有当前这一个会话时没什么可下线的，说一声就停
  if (!cnt) {
    toast.info(t('component.profile.devices.info_no_other_devices'))
    return
  }
  void dialog.confirm({
    badge: 'warning',
    tone: 'danger',
    title: t('component.profile.devices.logout_all_title'),
    content: t('component.profile.devices.logout_all_content', { count: cnt }),
    okText: t('common.actions.confirm'),
    cancelText: t('common.actions.cancel'),
    // 失败只提示，确认框照常关闭
    onOk: async () => {
      try {
        await apis.revokeOtherSessionsApi()
        toast.success(t('component.profile.devices.msg_others_logged_out'))
        await loadSessions()
      }
      catch (e: unknown) {
        toast.danger(messageOf(e) || t('component.profile.devices.err_operation_failed'))
      }
    },
  })
}

const trustedLoading = ref(false)
const trusted = ref<TrustedDeviceItem[]>([])
/** 平台给的信任天数；0 即没开放「记住这台设备」，整节不出 */
const rememberDeviceDays = ref(0)

/** 取受信设备与平台给的信任天数 */
async function loadTrusted() {
  trustedLoading.value = true
  try {
    const result = await apis.getTrustedDevicesApi()
    trusted.value = result.items
    rememberDeviceDays.value = result.rememberDeviceDays
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.devices.err_load_failed'))
  }
  finally {
    trustedLoading.value = false
  }
}

/** 取消一台设备的信任 */
async function handleUntrust(id: string) {
  try {
    await apis.untrustDeviceApi(id)
    toast.success(t('component.profile.devices.msg_untrusted'))
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.devices.err_operation_failed'))
  }
  // 失败也重取：设备可能已经在别处被取消了
  await loadTrusted()
}

/** 不是本人登录：下线别处的会话并取消全部设备的信任，改密码由本人接着去做 */
function confirmNotMe() {
  void dialog.confirm({
    badge: 'warning',
    tone: 'danger',
    title: t('component.profile.devices.not_me_title'),
    content: t('component.profile.devices.not_me_content'),
    okText: t('component.profile.devices.not_me_ok'),
    cancelText: t('common.actions.cancel'),
    // 提示里报出下线了几个会话、取消了几台设备，两份列表一起重取
    onOk: async () => {
      try {
        const result = await apis.secureAccountApi()
        toast.success(t('component.profile.devices.msg_secured', { sessions: result.sessionsRevoked, devices: result.devicesUntrusted }))
        await Promise.all([
          loadSessions(),
          loadTrusted(),
        ])
      }
      catch (e: unknown) {
        toast.danger(messageOf(e) || t('component.profile.devices.err_operation_failed'))
      }
    },
  })
}

// 带着「不是我」进来时立即弹处置确认；已在本页签时参数变成真也弹
watch(() => props.notMe, (notMe) => {
  if (notMe)
    confirmNotMe()
}, { immediate: true })

/** 设备类型编号 → 图标：2 手机、3 桌面、4 平板，机器人与没识别出来的是 1（地球） */
function deviceIcon(t: number) {
  const map: Record<number, string> = {
    1: 'lucide:globe',
    2: 'lucide:smartphone',
    3: 'lucide:monitor',
    4: 'lucide:tablet',
  }
  return map[t] || 'lucide:help-circle'
}

onMounted(() => Promise.all([
  loadSessions(),
  loadTrusted(),
]))
</script>

<template>
  <div class="pf-tab-body">
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:monitor-smartphone" width="16" />
            <span>{{ t('component.profile.devices.section_title') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.devices.section_desc') }}
          </div>
        </div>
        <div class="pf-section__extra">
          <XhFlex gap="sm">
            <XhButton size="sm" variant="ghost" icon-only :aria-label="t('common.actions.refresh')" @click="loadSessions">
              <span><Icon icon="lucide:refresh-cw" /></span>
            </XhButton>
            <XhButton variant="subtle" size="sm" @click="handleRevokeOthers">
              {{ t('component.profile.devices.btn_logout_others') }}
            </XhButton>
          </XhFlex>
        </div>
      </div>
      <div class="pf-section__body">
        <div class="xh-loading-stage" :class="{ 'is-loading': sessionsLoading }">
          <div class="xh-loading-stage__veil">
            <XhSpinner />
          </div>
          <XhEmptyStateRoot v-if="sessions.length === 0 && sessionsLoaded">
            <XhEmptyStateIndicator>
              <Icon icon="lucide:inbox" width="28" height="28" />
            </XhEmptyStateIndicator>
            <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
            <XhEmptyStateDescription>{{ t('component.profile.devices.empty') }}</XhEmptyStateDescription>
          </XhEmptyStateRoot>
          <div v-else class="pf-list">
            <div
              v-for="s in sessions"
              :key="s.sessionId"
              class="pf-list-item"
              :class="{ 'pf-list-item--active': s.isCurrent }"
            >
              <div class="pf-list-icon" :class="{ 'pf-list-icon--active': s.isCurrent }">
                <Icon :icon="deviceIcon(s.deviceType)" width="16" />
              </div>
              <div class="pf-list-body">
                <div class="pf-list-title">
                  {{ s.deviceName || s.browser || t('component.profile.devices.unknown_device') }}
                </div>
                <div class="pf-list-desc">
                  {{ s.ipAddress }}
                  <template v-if="s.location">
                    · {{ s.location }}
                  </template>
                  <template v-if="s.operatingSystem">
                    · {{ s.operatingSystem }}
                  </template>
                  · {{ s.isCurrent ? t('component.profile.devices.status_online') : formatDate(s.lastActivityTime, 'MM-DD HH:mm') }}
                </div>
              </div>
              <XhTagRoot v-if="s.isCurrent" variant="subtle" tone="success" size="sm">
                <XhTagLabel>
                  {{ t('component.profile.devices.tag_current') }}
                </XhTagLabel>
              </XhTagRoot>
              <XhPopconfirmRoot v-else @confirm="handleRevokeSession(s.sessionId)">
                <!-- 触发器合到按钮上（as-child），不往触发器渲染出的 button 里再套一颗 -->
                <XhPopconfirmTrigger as-child>
                  <XhButton variant="link" tone="danger" size="sm" class="xh-link-button">
                    {{ t('component.profile.devices.btn_kick') }}
                  </XhButton>
                </XhPopconfirmTrigger>
                <XhPopconfirmPositioner>
                  <XhPopconfirmContent>
                    <XhPopconfirmTitle>
                      {{ t('component.profile.devices.confirm_logout_device') }}
                    </XhPopconfirmTitle>
                    <XhPopconfirmCancelTrigger>{{ t('common.actions.cancel') }}</XhPopconfirmCancelTrigger>
                    <XhPopconfirmConfirmTrigger>{{ t('common.actions.confirm') }}</XhPopconfirmConfirmTrigger>
                  </XhPopconfirmContent>
                </XhPopconfirmPositioner>
              </XhPopconfirmRoot>
            </div>
          </div>
        </div>
      </div>
    </section>

    <section v-if="rememberDeviceDays > 0" class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:shield-check" width="16" />
            <span>{{ t('component.profile.devices.trusted_title') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.devices.trusted_desc', { days: rememberDeviceDays }) }}
          </div>
        </div>
      </div>
      <div class="pf-section__body">
        <div class="xh-loading-stage" :class="{ 'is-loading': trustedLoading }">
          <div class="xh-loading-stage__veil">
            <XhSpinner />
          </div>
          <XhEmptyStateRoot v-if="trusted.length === 0">
            <XhEmptyStateIndicator>
              <Icon icon="lucide:shield" width="28" height="28" />
            </XhEmptyStateIndicator>
            <XhEmptyStateTitle>{{ t('component.profile.devices.trusted_empty') }}</XhEmptyStateTitle>
            <XhEmptyStateDescription>{{ t('component.profile.devices.trusted_empty_desc') }}</XhEmptyStateDescription>
          </XhEmptyStateRoot>
          <div v-else class="pf-list">
            <div
              v-for="d in trusted"
              :key="d.id"
              class="pf-list-item"
              data-trusted-device
            >
              <div class="pf-list-icon" :class="{ 'pf-list-icon--active': d.isCurrent }">
                <Icon :icon="deviceIcon(d.deviceType)" width="16" />
              </div>
              <div class="pf-list-body">
                <div class="pf-list-title">
                  {{ d.browser || t('component.profile.devices.unknown_device') }}
                  <XhTagRoot v-if="d.isCurrent" variant="subtle" tone="success" size="sm">
                    <XhTagLabel>{{ t('component.profile.devices.tag_current') }}</XhTagLabel>
                  </XhTagRoot>
                </div>
                <div class="pf-list-desc">
                  <template v-if="d.ipAddress">
                    {{ d.ipAddress }} ·
                  </template>
                  <template v-if="d.location">
                    {{ d.location }} ·
                  </template>
                  <template v-if="d.operatingSystem">
                    {{ d.operatingSystem }} ·
                  </template>
                  {{ t('component.profile.devices.trusted_until', { time: formatDate(d.trustedUntil, 'YYYY-MM-DD HH:mm') }) }}
                </div>
              </div>
              <XhPopconfirmRoot @confirm="handleUntrust(d.id)">
                <XhPopconfirmTrigger as-child>
                  <XhButton variant="link" tone="danger" size="sm" class="xh-link-button">
                    {{ t('component.profile.devices.btn_untrust') }}
                  </XhButton>
                </XhPopconfirmTrigger>
                <XhPopconfirmPositioner>
                  <XhPopconfirmContent>
                    <XhPopconfirmTitle>
                      {{ t('component.profile.devices.confirm_untrust') }}
                    </XhPopconfirmTitle>
                    <XhPopconfirmCancelTrigger>{{ t('common.actions.cancel') }}</XhPopconfirmCancelTrigger>
                    <XhPopconfirmConfirmTrigger>{{ t('common.actions.confirm') }}</XhPopconfirmConfirmTrigger>
                  </XhPopconfirmContent>
                </XhPopconfirmPositioner>
              </XhPopconfirmRoot>
            </div>
          </div>
        </div>
      </div>
    </section>
  </div>
</template>

<style src="./profile-shared.css" />
