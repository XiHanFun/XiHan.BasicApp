<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { AppUserInboxDisplayItem } from '~/types'
import {
  XhButton,
  XhButtonIndicator,
  XhButtonLabel,
  XhDialogBody,
  XhDialogCloseTrigger,
  XhDialogContent,
  XhDialogFooter,
  XhDialogHeader,
  XhDialogRoot,
  XhDialogTitle,
} from '@xihan-ui/vue'
import { computed, onBeforeUnmount, onMounted, ref, watchEffect } from 'vue'
import { useI18n } from 'vue-i18n'
import { dialogWidthStyle, NotificationContent } from '~/components'
import { ApiError, ErrorCodes } from '~/request'
import { useAppContext, useGuideStore, useWelcomeStore } from '~/stores'

/**
 * 公告闸门：进入壳层后先逐条弹必读公告，点「我已阅读」才放行，再逐条弹登录弹窗公告
 *
 * 布局里常驻一个，挂载时取一次；出场排在欢迎层之后、页面引导之前
 */
defineOptions({ name: 'NotificationGate' })

const { t } = useI18n()
const appContext = useAppContext()
const welcome = useWelcomeStore()
/** 欢迎层开着、或还没判完要不要开：公告先等着，别弹出来又被欢迎层盖住 */
const held = computed(() => welcome.open || !welcome.checked)

// ── 强制阅读：未读必读公告（最高优先级，遮罩拦截，逐条「我已阅读」） ──
const mandatoryList = ref<AppUserInboxDisplayItem[]>([])
const mandatoryVisible = computed(() => !held.value && mandatoryList.value.length > 0)
const currentMandatory = computed<AppUserInboxDisplayItem | null>(() => mandatoryList.value[0] ?? null)
const markingId = ref<string | null>(null)

// ── 登录后弹窗：处理完强制阅读后逐条弹出 ──
const popupList = ref<AppUserInboxDisplayItem[]>([])
const popupIndex = ref(0)
const currentPopup = computed<AppUserInboxDisplayItem | null>(() => popupList.value[popupIndex.value] ?? null)
// 强制阅读未清空前不弹普通 popup
const popupVisible = computed(() => !held.value && mandatoryList.value.length === 0 && currentPopup.value !== null)

// 界面引导排在公告之后：还没取回、或还有没处理完的公告时不自动开始，免得引导的遮罩盖在公告上
const guide = useGuideStore()
const fetched = ref(false)
watchEffect(() => guide.setHold('notification-gate', !fetched.value || mandatoryList.value.length > 0 || currentPopup.value !== null))
onBeforeUnmount(() => guide.setHold('notification-gate', false))

/** 读完一条必读公告：标成已读并换下一条，全部读完才放行 */
async function onMandatoryRead(item: AppUserInboxDisplayItem): Promise<void> {
  markingId.value = item.basicId
  try {
    await appContext.apis.userInboxApi.markRead(item.basicId)
    mandatoryList.value = mandatoryList.value.filter(i => i.basicId !== item.basicId)
  }
  catch (error) {
    // 标记失败静默：保留该条，用户可重试；只读演示环境记不上，这次会话里算读过，免得访客被拦在这里
    if (error instanceof ApiError && error.code === ErrorCodes.demoReadOnly)
      mandatoryList.value = mandatoryList.value.filter(i => i.basicId !== item.basicId)
  }
  finally {
    markingId.value = null
  }
}

/** 看完一条弹窗公告：记为弹过并换下一条 */
async function onPopupConfirm(item: AppUserInboxDisplayItem): Promise<void> {
  try {
    await appContext.apis.userInboxApi.markPopupShown(item.basicId)
  }
  catch {
    // 标记失败静默：仍前进到下一条，避免卡住
  }
  finally {
    popupIndex.value += 1
  }
}

// 挂载时把两类公告取一次；取回之前界面引导先等着
onMounted(async () => {
  try {
    const [popup, mandatory] = await Promise.all([
      appContext.apis.userInboxApi.popup(),
      appContext.apis.userInboxApi.mandatoryUnread(),
    ])
    popupList.value = popup
    mandatoryList.value = mandatory
  }
  catch {
    // 拉取失败静默：不弹出即可
  }
  finally {
    fetched.value = true
  }
})
</script>

<template>
  <!-- 强制阅读（不可关闭，遮罩拦截系统操作；逐条「我已阅读」清空后自动关闭） -->
  <XhDialogRoot
    v-if="currentMandatory"
    :open="mandatoryVisible"
    role="alertdialog"
    :close-on-escape="false"
    :close-on-interact-outside="false"
  >
    <XhDialogContent class="notif-gate-modal" :style="dialogWidthStyle(820)">
      <XhDialogHeader>
        <XhDialogTitle>{{ currentMandatory.title }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogBody class="notif-gate-body">
        <NotificationContent
          v-if="currentMandatory.content"
          :content="currentMandatory.content"
          :format="currentMandatory.contentFormat"
        />
        <pre v-else class="notif-gate-text">{{ t('header.notification.gate.no_content') }}</pre>
      </XhDialogBody>
      <XhDialogFooter>
        <XhButton
          size="sm"
          variant="solid"
          :loading="markingId === currentMandatory.basicId"
          @click="onMandatoryRead(currentMandatory)"
        >
          <XhButtonIndicator />
          <XhButtonLabel>{{ t('header.notification.gate.mandatory_read') }}</XhButtonLabel>
        </XhButton>
      </XhDialogFooter>
    </XhDialogContent>
  </XhDialogRoot>

  <!-- 登录后弹窗（逐条；点「我知道了」标记已展示并弹下一条） -->
  <XhDialogRoot
    v-if="currentPopup"
    :open="popupVisible"
    :close-on-interact-outside="false"
    @update:open="(open: boolean) => !open && onPopupConfirm(currentPopup!)"
  >
    <XhDialogContent class="notif-gate-modal" :style="dialogWidthStyle(820)">
      <XhDialogHeader>
        <XhDialogTitle>{{ currentPopup.title }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger />
      <XhDialogBody class="notif-gate-body">
        <NotificationContent
          v-if="currentPopup.content"
          :content="currentPopup.content"
          :format="currentPopup.contentFormat"
        />
        <pre v-else class="notif-gate-text">{{ t('header.notification.gate.no_content') }}</pre>
      </XhDialogBody>
      <XhDialogFooter>
        <XhButton size="sm" variant="solid" @click="onPopupConfirm(currentPopup)">
          {{ t('header.notification.gate.popup_ok') }}
        </XhButton>
      </XhDialogFooter>
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style scoped>
.notif-gate-body {
  font-size: var(--xh-font-size-md);
  color: color-mix(in srgb, var(--xh-fg-default) 85%, transparent);
}

.notif-gate-text {
  margin: 0;
  white-space: pre-wrap;
  word-break: break-word;
}
</style>
