<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { useAppStore } from '~/stores'
import { XhSwitch } from '@xihan-ui/vue'
import { useI18n } from 'vue-i18n'
import { XHelpTip as PrefTip, XNumberInput } from '~/components'
import LocaleSwitcher from '~/components/common/LocaleSwitcher.vue'
import TimezoneSwitcher from '~/components/common/TimezoneSwitcher.vue'
import { useSiteStore } from '~/stores'

/**
 * 偏好设置的通用页：界面语言、界面时区、动态标题、各类设置的跨端同步开关与检查更新
 */
defineOptions({ name: 'PreferenceGeneralTab' })
const props = defineProps<{ appStore: ReturnType<typeof useAppStore> }>()
const appStore = props.appStore
const { t } = useI18n()
// 只读演示环境不同步用户设置，开关打开也不生效
const site = useSiteStore()
</script>

<template>
  <div class="space-y-2">
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.general.title') }}
      </div>
      <div class="pref-row">
        <span>{{ t('preference.general.language') }}</span>
        <LocaleSwitcher variant="select" apply size="sm" :select-width="130" />
      </div>
      <div class="pref-row">
        <span>{{ t('preference.general.timezone') }}</span>
        <TimezoneSwitcher variant="select" apply size="sm" :select-width="220" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.dynamic_title') }}</span>
          <PrefTip :content="t('preference.general.dynamic_title_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.dynamicTitle" :aria-label="t('preference.general.dynamic_title')" />
      </div>
    </section>

    <!-- 同步 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.general.sync_title') }}
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.preference_sync') }}</span>
          <PrefTip :content="t('preference.general.preference_sync_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.preferenceSyncEnabled" :disabled="site.demoReadOnly" :aria-label="t('preference.general.preference_sync')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.widgets_sync') }}</span>
          <PrefTip :content="t('preference.general.widgets_sync_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.widgetsSyncEnabled" :disabled="site.demoReadOnly" :aria-label="t('preference.general.widgets_sync')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.favorites_sync') }}</span>
          <PrefTip :content="t('preference.general.favorites_sync_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.favoritesSyncEnabled" :disabled="site.demoReadOnly" :aria-label="t('preference.general.favorites_sync')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.search_sync') }}</span>
          <PrefTip :content="t('preference.general.search_sync_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.searchSyncEnabled" :disabled="site.demoReadOnly" :aria-label="t('preference.general.search_sync')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.table_sync') }}</span>
          <PrefTip :content="t('preference.general.table_sync_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.tableSyncEnabled" :disabled="site.demoReadOnly" :aria-label="t('preference.general.table_sync')" />
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.preset_sync') }}</span>
          <PrefTip :content="t('preference.general.preset_sync_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.presetSyncEnabled" :disabled="site.demoReadOnly" :aria-label="t('preference.general.preset_sync')" />
      </div>
    </section>

    <!-- 更新 -->
    <section class="pref-card">
      <div class="section-title">
        {{ t('preference.general.update_title') }}
      </div>
      <div class="pref-row">
        <div class="flex gap-1 items-center">
          <span>{{ t('preference.general.check_updates') }}</span>
          <PrefTip :content="t('preference.general.check_updates_tip')" />
        </div>
        <XhSwitch v-model:checked="appStore.enableCheckUpdates" :aria-label="t('preference.general.check_updates')" />
      </div>
      <div v-if="appStore.enableCheckUpdates" class="pref-row">
        <span>{{ t('preference.general.check_updates_interval') }}</span>
        <div class="flex items-center gap-1">
          <XNumberInput
            v-model:value="appStore.checkUpdatesInterval"
            :min="10"
            :max="300"
            :step="10"
            size="sm"
            class="pref-num pref-num--center w-26"
            :aria-label="t('preference.general.check_updates_interval')"
          />
          <span class="unit-label">{{ t('preference.general.check_updates_interval_unit') }}</span>
        </div>
      </div>
    </section>
  </div>
</template>

<style scoped>
/* 数字输入框里的文字居中：input 由组件库渲染，只能经 :deep 够到 */
.pref-num--center :deep([data-scope='number-field'][data-part='input']) {
  text-align: center;
}
</style>
