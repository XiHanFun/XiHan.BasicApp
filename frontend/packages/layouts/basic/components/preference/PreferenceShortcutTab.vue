<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { useAppStore } from '~/stores'
import { XhKbd, XhSwitch } from '@xihan-ui/vue'
import { useI18n } from 'vue-i18n'
import { XHelpTip as PrefTip } from '~/components'
import { GLOBAL_HOTKEYS } from '~/composables/useGlobalShortcuts'

/**
 * 偏好设置的快捷键页：全局快捷键总开关，与命令面板、标签总览、锁屏、退出登录各自的开关
 */
defineOptions({ name: 'PreferenceShortcutTab' })
const props = defineProps<{ appStore: ReturnType<typeof useAppStore> }>()
const appStore = props.appStore
const { t } = useI18n()

// 键帽与注册端读同一份键位声明；这里只显示，不接管按键
const keys = GLOBAL_HOTKEYS
</script>

<template>
  <section class="pref-card">
    <div class="section-title">
      {{ t('preference.shortcut.global') }}
    </div>
    <div class="pref-row">
      <div class="flex items-center gap-1">
        <span>{{ t('preference.shortcut.enabled') }}</span>
        <PrefTip :content="t('preference.shortcut.enabled_tip')" />
      </div>
      <XhSwitch v-model:checked="appStore.shortcutEnable" :aria-label="t('preference.shortcut.enabled')" />
    </div>
    <div class="pref-row" :class="{ 'opacity-50': !appStore.shortcutEnable }">
      <div class="flex items-center gap-1.5">
        <span>{{ t('preference.shortcut.search') }}</span>
        <XhKbd :keys="[...keys.search]" />
        <PrefTip :content="t('preference.shortcut.search_tip')" />
      </div>
      <XhSwitch v-model:checked="appStore.shortcutSearch" :disabled="!appStore.shortcutEnable" :aria-label="t('preference.shortcut.search')" />
    </div>
    <div class="pref-row" :class="{ 'opacity-50': !appStore.shortcutEnable }">
      <div class="flex items-center gap-1.5">
        <span>{{ t('preference.shortcut.tab_overview') }}</span>
        <XhKbd :keys="[...keys.tabOverview]" />
        <PrefTip :content="t('preference.shortcut.tab_overview_tip')" />
      </div>
      <XhSwitch v-model:checked="appStore.shortcutTabOverview" :disabled="!appStore.shortcutEnable" :aria-label="t('preference.shortcut.tab_overview')" />
    </div>
    <div class="pref-row" :class="{ 'opacity-50': !appStore.shortcutEnable }">
      <div class="flex items-center gap-1.5">
        <span>{{ t('preference.shortcut.lock') }}</span>
        <XhKbd :keys="[...keys.lock]" />
        <PrefTip :content="t('preference.shortcut.lock_tip')" />
      </div>
      <XhSwitch v-model:checked="appStore.shortcutLock" :disabled="!appStore.shortcutEnable" :aria-label="t('preference.shortcut.lock')" />
    </div>
    <div class="pref-row" :class="{ 'opacity-50': !appStore.shortcutEnable }">
      <div class="flex items-center gap-1.5">
        <span>{{ t('preference.shortcut.logout') }}</span>
        <XhKbd :keys="[...keys.logout]" />
        <PrefTip :content="t('preference.shortcut.logout_tip')" />
      </div>
      <XhSwitch v-model:checked="appStore.shortcutLogout" :disabled="!appStore.shortcutEnable" :aria-label="t('preference.shortcut.logout')" />
    </div>
  </section>
</template>
