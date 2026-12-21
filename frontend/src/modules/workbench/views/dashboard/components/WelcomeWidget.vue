<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XhButton, XhTagRoot } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { APP_LINKS, ECOSYSTEM_DOCS_URL } from '~/constants'
import { Icon } from '~/iconify'
import { useSiteStore } from '~/stores'
import WidgetCard from './WidgetCard.vue'

/**
 * 欢迎小组件：以系统名问候，下面是产品简介与当前版本，附文档、更新日志与三处源码仓库的链接
 */
defineOptions({ name: 'WelcomeWidget' })

const { t } = useI18n()
const site = useSiteStore()

/** 当前版本，与页脚同一写法：v版本号(构建日期) */
const version = `v${__APP_VERSION__}(${__APP_BUILD_TIME__})`

/** 源码仓库的三处托管 */
const repositories = computed(() => [
  {
    key: 'github',
    label: t('workbench.widgets.welcome_github'),
    icon: 'simple-icons:github',
    url: APP_LINKS.github,
  },
  {
    key: 'gitee',
    label: t('workbench.widgets.welcome_gitee'),
    icon: 'simple-icons:gitee',
    url: APP_LINKS.gitee,
  },
  {
    key: 'gitcode',
    label: t('workbench.widgets.welcome_gitcode'),
    icon: 'simple-icons:gitcode',
    url: APP_LINKS.gitcode,
  },
])

/** 外部链接另开标签页 */
function open(url: string) {
  window.open(url, '_blank', 'noopener')
}
</script>

<template>
  <WidgetCard icon="lucide:sparkles" :title="t('workbench.widgets.welcome.title')">
    <template #badge>
      <XhTagRoot variant="subtle" size="sm" tone="brand">
        {{ t('workbench.widgets.welcome_official') }}
      </XhTagRoot>
    </template>
    <!-- 标题、介绍与版本号紧挨着排，去掉全局排版给 h3 / p 的上下外边距，只留列间距 -->
    <div class="flex h-full flex-col gap-2">
      <h3 class="m-0 text-lg font-semibold text-foreground">
        {{ t('workbench.widgets.welcome_greeting', { name: site.name }) }}
      </h3>
      <p class="m-0 text-sm leading-relaxed text-muted-foreground">
        {{ t('workbench.widgets.welcome_desc') }}
      </p>
      <p class="m-0 text-xs text-muted-foreground tabular-nums">
        {{ t('workbench.widgets.welcome_version', { version }) }}
      </p>
      <div class="mt-auto flex flex-wrap gap-2 pt-2">
        <XhButton size="sm" tone="brand" variant="subtle" @click="open(ECOSYSTEM_DOCS_URL)">
          <Icon icon="lucide:book-open" />
          {{ t('workbench.widgets.welcome_docs') }}
        </XhButton>
        <XhButton size="sm" variant="ghost" @click="open(APP_LINKS.changelog)">
          <Icon icon="lucide:history" />
          {{ t('workbench.widgets.welcome_changelog') }}
        </XhButton>
        <XhButton v-for="repository in repositories" :key="repository.key" size="sm" variant="ghost" @click="open(repository.url)">
          <Icon :icon="repository.icon" />
          {{ repository.label }}
        </XhButton>
      </div>
    </div>
  </WidgetCard>
</template>
