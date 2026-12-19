<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { Component } from 'vue'
import type { ResponseOf } from '~/contracts'
import type { AppDropdownOption } from '~/types'
import { XhButton, XhCardContent, XhCardHeader, XhCardRoot, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { XDropdown } from '~/components'
import { XCubeArt, XLayersArt, XPanelsArt, XPillarsArt } from '~/components/glass-art'
import { toast } from '~/composables'
import { server as serverApi } from '~/contracts'
import { Icon } from '~/iconify'
import { ApiError } from '~/request'
import { useAuthStore, useGuideStore, useSiteStore, useWelcomeStore } from '~/stores'
import PackageJson from '../../../../package.json'

defineOptions({ name: 'AboutPage' })

const { t } = useI18n()
const auth = useAuthStore()
/** 新版欢迎页的重看入口：这一版登记过亮点、开关也开着才出现 */
const welcome = useWelcomeStore()
/** 界面导览的重看入口：引导开关开着才出现 */
const guide = useGuideStore()

// package.json 里的依赖值是 pnpm 的 catalog: 协议串，真实版本由构建期解析后注入
const dependencies = __APP_DEPENDENCIES__
const devDependencies = __APP_DEV_DEPENDENCIES__
const keywords = PackageJson.keyword

const appName = __APP_NAME__
const version = __APP_VERSION__
const buildTime = __APP_BUILD_TIME__
const site = useSiteStore()

/** 后端依赖清单要服务监控的读权限（平台侧）：租户侧没有这一块，不发请求也不留空卡片 */
const canReadBackendDependencies = computed(() => auth.can('maintenance.server.read'))

const dependencyCount = Object.keys(dependencies).length
const devDependencyCount = Object.keys(devDependencies).length

type StackTone = 'brand' | 'info' | 'success' | 'warning'

/** 设计器有四款，各有自己的仓库与文档 */
const DESIGNERS = [
  'flow',
  'form',
  'print',
  'report',
] as const
type Designer = typeof DESIGNERS[number]

/** 一个去处：只有一个地址时直接是链接，设计器按款列成下拉 */
type StackSites = string | Record<Designer, string>

/**
 * 卡片下半部分的一项参数，前面一个图标：标签取 component.about.stacks.<产品>.specs.<键>.label；
 * 数值缺省取同处的 value，协议名、数字这类不用译的写在 literal，要译的几项并列写 parts（取 values 下的键）
 */
interface StackSpec {
  key: string
  icon: string
  literal?: string[]
  parts?: string[]
}

interface StackSource {
  key: string
  tone: StackTone
  name: string
  version: string
  art: Component
  specs: StackSpec[]
  repository: StackSites
  docs: StackSites
}

/** 版本号取主版本：v6.1.0 → v6 */
function major(value: string | undefined): string {
  const head = value?.match(/\d+/)?.[0]
  return head
    ? `v${head}`
    : ''
}

/**
 * 上半部分的四张产品卡片：后端框架、前端组件、可视化设计器与应用本身，各配一件玻璃动图，下半部分是四项参数
 * 组件库与应用的主版本取构建期的真实版本；框架与设计器的写在这里，跟着版本线改
 */
const stacks = computed(() => ([
  {
    key: 'framework',
    tone: 'info',
    name: 'XiHan.Framework',
    version: 'v5',
    art: XLayersArt,
    specs: [
      { key: 'architecture', icon: 'lucide:network' },
      { key: 'pipeline', icon: 'lucide:workflow' },
      {
        key: 'protocols',
        icon: 'lucide:cable',
        literal: ['HTTP', 'gRPC', 'MCP', 'CLI'],
      },
      {
        key: 'aot',
        icon: 'lucide:rocket',
        literal: ['Native AOT'],
      },
    ],
    repository: 'https://github.com/XiHanFun/XiHan.Framework',
    docs: 'https://framework.docs.xihanfun.com',
  },
  {
    key: 'ui',
    tone: 'success',
    name: 'XiHan.UI',
    version: major(dependencies['@xihan-ui/vue']),
    art: XPillarsArt,
    specs: [
      {
        key: 'adapters',
        icon: 'lucide:layers',
        literal: ['Vue', 'React', 'Web Components'],
      },
      { key: 'components', icon: 'lucide:component' },
      { key: 'theming', icon: 'lucide:palette' },
      {
        key: 'a11y',
        icon: 'lucide:accessibility',
        literal: ['W3C APG'],
      },
    ],
    repository: 'https://github.com/XiHanFun/XiHan.UI',
    docs: 'https://ui.docs.xihanfun.com',
  },
  {
    key: 'designers',
    tone: 'warning',
    name: t('component.about.stacks.designers.name'),
    version: 'v1',
    art: XPanelsArt,
    specs: [
      {
        key: 'kinds',
        icon: 'lucide:pen-tool',
        parts: [...DESIGNERS],
      },
      {
        key: 'fields',
        icon: 'lucide:text-cursor-input',
        literal: ['40+'],
      },
      { key: 'print', icon: 'lucide:ruler' },
      { key: 'charts', icon: 'lucide:chart-column' },
    ],
    repository: {
      flow: 'https://github.com/XiHanFun/XiHan.FlowDesigner',
      form: 'https://github.com/XiHanFun/XiHan.FormDesigner',
      print: 'https://github.com/XiHanFun/XiHan.PrintDesigner',
      report: 'https://github.com/XiHanFun/XiHan.ReportDesigner',
    },
    docs: {
      flow: 'https://flow.docs.xihanfun.com',
      form: 'https://form.docs.xihanfun.com',
      print: 'https://print.docs.xihanfun.com',
      report: 'https://report.docs.xihanfun.com',
    },
  },
  {
    key: 'app',
    tone: 'brand',
    name: appName,
    version: major(version),
    art: XCubeArt,
    specs: [
      {
        key: 'authorization',
        icon: 'lucide:shield-check',
        literal: ['RBAC', 'ABAC'],
      },
      {
        key: 'tenancy',
        icon: 'lucide:building-2',
        parts: ['shared', 'dedicated'],
      },
      {
        key: 'databases',
        icon: 'lucide:database',
        literal: ['PostgreSQL', 'MySQL', 'SQL Server'],
      },
      { key: 'locales', icon: 'lucide:languages' },
    ],
    repository: __APP_REPOSITORY__,
    docs: 'https://basicapp.docs.xihanfun.com',
  },
] satisfies StackSource[]).map(stack => ({
  ...stack,
  category: t(`component.about.stacks.${stack.key}.category`),
  specs: stack.specs.map((spec: StackSpec) => {
    const base = `component.about.stacks.${stack.key}.specs.${spec.key}`
    return {
      key: spec.key,
      icon: spec.icon,
      label: t(`${base}.label`),
      values: spec.literal ?? spec.parts?.map(part => t(`${base}.values.${part}`)) ?? [
        t(`${base}.value`),
      ],
    }
  }),
  links: [
    stackLink('repository', 'lucide:github', stack.repository),
    stackLink('docs', 'lucide:book-open-text', stack.docs),
  ],
})))

/** 卡片上的「代码仓库」「官方文档」：一个地址是链接，四款设计器是下拉，条目的 key 就是地址 */
function stackLink(key: 'docs' | 'repository', icon: string, sites: StackSites) {
  return {
    key,
    icon,
    label: t(`component.about.${key}`),
    url: typeof sites === 'string'
      ? sites
      : undefined,
    options: typeof sites === 'string'
      ? []
      : DESIGNERS.map((designer): AppDropdownOption => ({
          key: sites[designer],
          label: t(`component.about.stacks.designers.products.${designer}`),
        })),
  }
}

/** 新标签打开站外地址，不带来源页信息 */
function openSite(url: string) {
  window.open(url, '_blank', 'noopener,noreferrer')
}

const backendDependencies = ref<ResponseOf<'server.packages'>['items']>([])

/** 页面人人可进；有权限才取后端依赖清单，取失败才提示 */
async function fetchBackendDependencies() {
  if (!canReadBackendDependencies.value)
    return
  try {
    backendDependencies.value = (await serverApi.packages({})).items
  }
  catch (error) {
    toast.danger((error instanceof ApiError
      ? error.detail
      : (error as Error).message) || t('common.messages.load_failed'))
  }
}

onMounted(() => {
  void fetchBackendDependencies()
})
</script>

<template>
  <div class="ab-page">
    <div class="ab-banner">
      <div class="ab-banner-glow" />
      <div class="ab-banner-title">
        <Icon icon="lucide:shield-check" width="18" />
        <span>{{ t('page.about.title') }}</span>
        <XhButton v-if="welcome.available" class="ab-banner-action" variant="outline" size="sm" @click="welcome.show()">
          <Icon icon="lucide:sparkles" width="14" />
          {{ t('welcome.replay') }}
        </XhButton>
        <XhButton v-if="guide.shellAvailable" class="ab-banner-action" variant="outline" size="sm" @click="guide.playShell()">
          <Icon icon="lucide:map" width="14" />
          {{ t('guide.replay_shell') }}
        </XhButton>
      </div>
      <!-- 卡片上方一整行：应用的标志、名称、具体版本与发布时间 -->
      <div class="ab-hero">
        <img :src="site.logo" :alt="appName" class="ab-hero-logo">
        <h2 class="ab-hero-name">
          {{ appName }}
        </h2>
        <div class="ab-hero-meta">
          <span class="ab-hero-version">
            <Icon icon="lucide:tag" width="14" aria-hidden="true" />
            v{{ version }}
          </span>
          <span class="ab-hero-time">
            <Icon icon="lucide:calendar-clock" width="14" aria-hidden="true" />
            {{ buildTime }}
          </span>
        </div>
      </div>
      <div class="ab-stacks">
        <article v-for="stack in stacks" :key="stack.key" class="ab-stack" :data-tone="stack.tone">
          <h3 class="ab-stack-category">
            {{ stack.category }}
          </h3>
          <div class="ab-stack-head">
            <div class="ab-stack-heading">
              <p class="ab-stack-name">
                {{ stack.name }}
                <span class="ab-stack-version">{{ stack.version }}</span>
              </p>
              <div class="ab-stack-links">
                <template v-for="link in stack.links" :key="link.key">
                  <XhButton
                    v-if="link.url"
                    as="a"
                    :href="link.url"
                    target="_blank"
                    rel="noopener noreferrer"
                    variant="outline"
                    size="sm"
                  >
                    <Icon :icon="link.icon" width="14" />
                    {{ link.label }}
                  </XhButton>
                  <XDropdown v-else :options="link.options" placement="bottom-start" @select="openSite">
                    <XhButton variant="outline" size="sm">
                      <Icon :icon="link.icon" width="14" />
                      {{ link.label }}
                      <Icon icon="lucide:chevron-down" width="14" />
                    </XhButton>
                  </XDropdown>
                </template>
              </div>
            </div>
            <div class="ab-stack-art" aria-hidden="true">
              <component :is="stack.art" />
            </div>
          </div>
          <ul class="ab-stack-specs">
            <li v-for="spec in stack.specs" :key="spec.key" class="ab-stack-spec">
              <span class="ab-stack-spec-icon" aria-hidden="true">
                <Icon :icon="spec.icon" width="18" />
              </span>
              <span class="ab-stack-spec-value">
                <span v-for="value in spec.values" :key="value">{{ value }}</span>
              </span>
              <span class="ab-stack-spec-label">{{ spec.label }}</span>
            </li>
          </ul>
        </article>
      </div>
    </div>

    <XhCardRoot v-if="canReadBackendDependencies" variant="ghost" class="ab-card">
      <XhCardHeader>
        <div class="ab-card-header">
          <Icon icon="lucide:box" width="16" />
          <span>{{ t('component.about.backend_dependencies') }}</span>
          <XhTagRoot variant="subtle" size="sm" tone="info" class="ab-pkg-count">
            <XhTagLabel>
              {{ backendDependencies.length }}
            </XhTagLabel>
          </XhTagRoot>
        </div>
      </XhCardHeader>
      <XhCardContent>
        <div v-if="!backendDependencies.length" class="ab-empty">
          {{ t('common.no_data') }}
        </div>
        <div v-else class="ab-pkg-grid">
          <div v-for="pkg in backendDependencies" :key="pkg.packageName" class="ab-pkg-item">
            <Icon icon="lucide:package" width="14" class="ab-pkg-icon" />
            <span class="ab-pkg-name" :title="pkg.packageName">
              {{ pkg.packageName }}
            </span>
            <XhTagRoot variant="subtle" tone="success" size="sm" class="ab-pkg-ver">
              <XhTagLabel>
                {{ pkg.packageVersion }}
              </XhTagLabel>
            </XhTagRoot>
          </div>
        </div>
      </XhCardContent>
    </XhCardRoot>

    <XhCardRoot variant="ghost" class="ab-card">
      <XhCardHeader>
        <div class="ab-card-header">
          <Icon icon="lucide:box" width="16" />
          <span>{{ t('component.about.frontend_dependencies') }}</span>
          <XhTagRoot variant="subtle" size="sm" tone="info" class="ab-pkg-count">
            <XhTagLabel>
              {{ dependencyCount }}
            </XhTagLabel>
          </XhTagRoot>
        </div>
      </XhCardHeader>
      <XhCardContent>
        <div v-if="!dependencyCount" class="ab-empty">
          {{ t('common.no_data') }}
        </div>
        <div v-else class="ab-pkg-grid">
          <div v-for="(value, key) in dependencies" :key="String(key)" class="ab-pkg-item">
            <Icon icon="lucide:package" width="14" class="ab-pkg-icon" />
            <span class="ab-pkg-name" :title="String(key)">
              {{ key }}
            </span>
            <XhTagRoot variant="subtle" tone="success" size="sm" class="ab-pkg-ver">
              <XhTagLabel>
                {{ value }}
              </XhTagLabel>
            </XhTagRoot>
          </div>
        </div>
      </XhCardContent>
    </XhCardRoot>

    <XhCardRoot variant="ghost" class="ab-card">
      <XhCardHeader>
        <div class="ab-card-header">
          <Icon icon="lucide:wrench" width="16" />
          <span>{{ t('component.about.frontend_dev_dependencies') }}</span>
          <XhTagRoot variant="subtle" size="sm" tone="info" class="ab-pkg-count">
            <XhTagLabel>
              {{ devDependencyCount }}
            </XhTagLabel>
          </XhTagRoot>
        </div>
      </XhCardHeader>
      <XhCardContent>
        <div v-if="!devDependencyCount" class="ab-empty">
          {{ t('common.no_data') }}
        </div>
        <div v-else class="ab-pkg-grid">
          <div v-for="(value, key) in devDependencies" :key="String(key)" class="ab-pkg-item">
            <Icon icon="lucide:package" width="14" class="ab-pkg-icon" />
            <span class="ab-pkg-name" :title="String(key)">
              {{ key }}
            </span>
            <XhTagRoot variant="subtle" tone="danger" size="sm" class="ab-pkg-ver">
              <XhTagLabel>
                {{ value }}
              </XhTagLabel>
            </XhTagRoot>
          </div>
        </div>
      </XhCardContent>
    </XhCardRoot>

    <XhCardRoot variant="ghost" class="ab-card">
      <XhCardHeader>
        <div class="ab-card-header">
          <Icon icon="lucide:tag" width="16" />
          <span>{{ t('page.about.keywords') }}</span>
        </div>
      </XhCardHeader>
      <XhCardContent>
        <div class="ab-keywords">
          <XhTagRoot
            v-for="(value, index) in keywords"
            :key="String(value)"
            variant="subtle"
            size="sm"
            tone="brand"
          >
            <XhTagLabel>
              #{{ index + 1 }} {{ value }}
            </XhTagLabel>
          </XhTagRoot>
          <span v-if="keywords.length === 0" class="about-empty-hint">
            {{ t('page.about.empty_keywords') }}
          </span>
        </div>
      </XhCardContent>
    </XhCardRoot>
  </div>
</template>

<style scoped>
.about-empty-hint {
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-sm);
}

.ab-page {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.ab-banner {
  position: relative;
  overflow: hidden;
  padding: var(--xh-space-4) var(--xh-space-5);
  border-radius: var(--xh-shape-surface);
  background:
    radial-gradient(circle at 85% 0%, color-mix(in oklab, var(--xh-bg-brand) 16%, transparent), transparent 45%),
    var(--xh-bg-subtle);
  border: 1px solid var(--xh-border-default);
}

.ab-banner-glow {
  position: absolute;
  inset-inline-end: calc(var(--xh-space-8) * -2);
  top: calc(var(--xh-space-8) * -2);
  width: calc(var(--xh-space-8) * 6);
  height: calc(var(--xh-space-8) * 6);
  border-radius: var(--xh-shape-circle);
  background: color-mix(in oklab, var(--xh-bg-brand) 12%, transparent);
  filter: blur(var(--xh-space-5));
  pointer-events: none;
}

.ab-banner-title {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  margin-bottom: var(--xh-space-3);
  font-size: var(--xh-font-size-md);
  font-weight: var(--xh-font-weight-semibold);
  color: var(--xh-fg-default);
}

/* 重看欢迎页与界面导览的入口靠在标题行的另一头，几颗挨着排 */
/* 横幅铺着一层有色的光：描边钮缺省透明底，在上面不显眼，给它实心的面 */
.ab-banner-action {
  --xh-button-bg: var(--xh-bg-surface);
  --xh-button-bg-hover: var(--xh-bg-subtle);
  --xh-button-bg-pressed: var(--xh-bg-subtle-hover);

  position: relative;
  margin-inline-start: auto;
}

.ab-banner-action + .ab-banner-action {
  margin-inline-start: 0;
}

/* 卡片上方一整行：标志、名称、版本与发布时间居中排开；定位后盖在横幅的光晕上面 */
.ab-hero {
  position: relative;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-2);
  padding-block: var(--xh-space-1) var(--xh-space-5);
  text-align: center;
}

.ab-hero-logo {
  inline-size: calc(var(--xh-space-8) * 2.5);
  aspect-ratio: 1;
  object-fit: contain;
}

.ab-hero-name {
  margin: 0;
  color: var(--xh-fg-default);
  font-size: var(--xh-font-size-3xl);
  font-weight: var(--xh-font-weight-bold);
  line-height: var(--xh-leading-tight);
}

.ab-hero-meta {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--xh-space-2) var(--xh-space-4);
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-sm);
  font-variant-numeric: tabular-nums;
}

.ab-hero-meta > span {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-1_5);
}

/* 四张产品卡片：宽够时一行四张，按横幅的宽度两张、一张地往下排；定位后盖在横幅的光晕上面 */
.ab-stacks {
  position: relative;
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: var(--xh-space-3);
}

.ab-stack {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
  min-inline-size: 0;
  padding: var(--xh-space-4) var(--xh-space-4) var(--xh-space-5);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface);
  transition: border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.ab-stack:hover {
  border-color: color-mix(in oklab, var(--ab-stack-tone) 40%, var(--xh-border-default));
}

.ab-stack[data-tone='brand'] {
  --ab-stack-tone: var(--xh-fg-brand);
}

.ab-stack[data-tone='info'] {
  --ab-stack-tone: var(--xh-fg-info);
}

.ab-stack[data-tone='success'] {
  --ab-stack-tone: var(--xh-fg-success);
}

.ab-stack[data-tone='warning'] {
  --ab-stack-tone: var(--xh-fg-warning);
}

/* 类目是卡片的大标题 */
.ab-stack-category {
  margin: 0;
  color: var(--xh-fg-default);
  font-size: var(--xh-font-size-2xl);
  font-weight: var(--xh-font-weight-bold);
  line-height: var(--xh-leading-tight);
}

/* 标题下面左边是名称与两个去处，右边是动图，两边垂直居中 */
.ab-stack-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--xh-space-2);
}

.ab-stack-heading {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: var(--xh-space-2);
  min-inline-size: 0;
}

.ab-stack-name {
  margin: 0;
  color: var(--xh-fg-default);
  font-size: var(--xh-font-size-lg);
  font-weight: var(--xh-font-weight-semibold);
  line-height: var(--xh-leading-tight);
  overflow-wrap: anywhere;
}

.ab-stack-version {
  color: var(--xh-fg-muted);
  font-weight: var(--xh-font-weight-semibold);
}

.ab-stack-links {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-2);
  margin-block-start: var(--xh-space-1);
}

.ab-stack-art {
  flex: none;
  inline-size: calc(var(--xh-space-8) * 4);
  aspect-ratio: 1;
  margin-inline-end: calc(var(--xh-space-2) * -1);
}

/*
 * 下半部分是参数表：与上面的名称一块、各项之间都隔一道细线
 * 每项左边一个图标，右边数值在上、标签在下，并列的几个值之间一道竖线
 */
.ab-stack-specs {
  display: flex;
  flex-direction: column;
  margin: 0;
  padding: 0;
  border-block-start: var(--xh-stroke-thin) solid var(--xh-border-default);
  list-style: none;
}

.ab-stack-spec {
  display: grid;
  grid-template-areas:
    'icon value'
    'icon label';
  grid-template-columns: auto minmax(0, 1fr);
  align-items: center;
  gap: var(--xh-space-0_5) var(--xh-space-3);
  padding-block: var(--xh-space-3);
}

.ab-stack-spec + .ab-stack-spec {
  border-block-start: var(--xh-stroke-thin) solid var(--xh-border-default);
}

.ab-stack-spec:last-child {
  padding-block-end: 0;
}

.ab-stack-spec-icon {
  display: grid;
  grid-area: icon;
  place-items: center;
  inline-size: calc(var(--xh-space-8) * 1.25);
  aspect-ratio: 1;
  border-radius: var(--xh-shape-control);
  background-color: color-mix(in oklab, var(--ab-stack-tone) 12%, transparent);
  color: var(--ab-stack-tone);
}

.ab-stack-spec-value {
  display: flex;
  flex-wrap: wrap;
  grid-area: value;
  color: var(--xh-fg-default);
  font-size: var(--xh-font-size-md);
  font-weight: var(--xh-font-weight-medium);
  line-height: var(--xh-leading-tight);
}

.ab-stack-spec-value > span + span {
  margin-inline-start: var(--xh-space-2);
  padding-inline-start: var(--xh-space-2);
  border-inline-start: var(--xh-stroke-thin) solid var(--xh-border-default);
}

.ab-stack-spec-label {
  grid-area: label;
  color: var(--xh-fg-subtle);
  font-size: var(--xh-font-size-xs);
}

.ab-card-header {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  font-size: var(--xh-font-size-md);
  font-weight: var(--xh-font-weight-semibold);
  color: var(--xh-fg-default);
}

.ab-keywords {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-2);
}

.ab-empty {
  padding: var(--xh-space-5) 0;
  text-align: center;
  font-size: var(--xh-font-size-sm);
  color: var(--xh-fg-subtle);
}

.ab-pkg-count {
  margin-inline-start: auto;
  font-variant-numeric: tabular-nums;
}

.ab-pkg-grid {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: var(--xh-space-2);
  max-height: calc(var(--xh-space-8) * 13);
  overflow-y: auto;
}

.ab-pkg-item {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  padding: var(--xh-space-1) var(--xh-space-2);
  border-radius: var(--xh-shape-surface);
  border: 1px solid var(--xh-border-default);
  background: var(--xh-bg-surface);
  min-width: 0;
  transition: border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.ab-pkg-item:hover {
  border-color: color-mix(in oklab, var(--xh-bg-brand) 30%, transparent);
}

.ab-pkg-icon {
  flex-shrink: 0;
  color: color-mix(in oklab, var(--xh-fg-brand) 60%, transparent);
}

.ab-pkg-name {
  font-size: var(--xh-font-size-xs);
  font-weight: var(--xh-font-weight-medium);
  color: var(--xh-fg-default);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  flex: 1;
  min-width: 0;
}

.ab-pkg-ver {
  flex-shrink: 0;
  font-variant-numeric: tabular-nums;
  font-size: var(--xh-font-size-xs);
}

@media (max-width: 80rem) {
  .ab-stacks {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}

@media (max-width: 64rem) {
  .ab-pkg-grid {
    grid-template-columns: repeat(2, 1fr);
  }
}

@media (max-width: 40rem) {
  .ab-banner {
    padding: var(--xh-space-3);
  }

  .ab-stacks {
    grid-template-columns: minmax(0, 1fr);
  }

  .ab-pkg-grid {
    grid-template-columns: 1fr;
  }
}
</style>
