<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!--
  数据大屏
  职责：选一张看板报表铺满工作区，可进全屏（全屏时收起参数栏、只留标题与时间）；报表定了刷新间隔时按它定时重新取数，
  页面切到后台时暂停、回到前台补一次。地址带 `?report=<编码>` 时打开即放这张看板，大屏机器开这个地址即可
-->
<script setup lang="ts">
import type { ResponseOf } from '~/contracts'
import type { ReportDocument } from '~/reporting'
import { XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhSpinner, XhSwitch } from '@xihan-ui/vue'
import { computed, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute } from 'vue-router'
import { Icon, XIconButton, XSelect } from '~/components'
import { toast } from '~/composables'
import { reports } from '~/contracts'
import { parseReportJson } from '~/reporting'
import { formatDate } from '~/utils'
import ReportViewerHost from '../../components/ReportViewerHost.vue'

defineOptions({ name: 'ReportingScreensView' })

type CatalogItem = ResponseOf<'reports.browse'>['items'][number]
type ResolvedReport = ResponseOf<'reports.resolve'>

const { t } = useI18n()
const routeReport = useRoute().query.report
/** 打开时地址里的 `?report=`：外部链接与大屏机器据此直接打开一张报表；页内切换不改地址（标签页按完整地址区分） */
const initialCode = typeof routeReport === 'string' && routeReport
  ? routeReport
  : null
const screenRef = ref<HTMLElement | null>(null)
const viewerRef = ref<InstanceType<typeof ReportViewerHost> | null>(null)
const catalog = shallowRef<CatalogItem[]>([])
const catalogLoading = ref(false)
const selectedCode = ref<null | string>(null)
const resolved = shallowRef<null | ResolvedReport>(null)
const document = shallowRef<null | ReportDocument>(null)
const resolving = ref(false)
const viewerLoading = ref(false)
const autoRefresh = ref(true)
const fullscreen = ref(false)
const lastRefreshed = ref<Date | null>(null)
const now = ref(new Date())
let refreshTimer: ReturnType<typeof setInterval> | undefined
let clockTimer: ReturnType<typeof setInterval> | undefined
/** 这一轮取数已经报过错：一张看板有多个数据集，同一轮只提示一次 */
let errorShown = false
/** 页面在后台时到点的刷新先记下，回到前台补一次 */
let refreshMissed = false

const options = computed(() => catalog.value.map(item => ({ label: item.reportName, value: item.reportCode })))
const refreshSeconds = computed(() => resolved.value?.refreshSeconds ?? null)
const refreshHint = computed(() => refreshSeconds.value
  ? t('reporting.screens.refresh_every', { seconds: refreshSeconds.value })
  : t('reporting.screens.refresh_none'))
const fullscreenSupported = typeof window !== 'undefined' && window.document.fullscreenEnabled

// 进页面取看板目录，跟踪全屏与前后台切换，并每秒走一次全屏标题上的时钟
onMounted(() => {
  void loadCatalog()
  window.document.addEventListener('fullscreenchange', onFullscreenChange)
  window.document.addEventListener('visibilitychange', onVisibilityChange)
  clockTimer = setInterval(() => now.value = new Date(), 1000)
})

// 离开页面停掉两个定时器、摘掉监听；还在全屏就退出来
onBeforeUnmount(() => {
  stopTimer()
  clearInterval(clockTimer)
  window.document.removeEventListener('fullscreenchange', onFullscreenChange)
  window.document.removeEventListener('visibilitychange', onVisibilityChange)
  if (window.document.fullscreenElement === screenRef.value)
    void window.document.exitFullscreen()
})

// 刷新间隔或开关变了重排定时器
watch([refreshSeconds, autoRefresh], restartTimer)

/** 只列看板：大屏只放看板报表 */
async function loadCatalog(): Promise<void> {
  catalogLoading.value = true
  try {
    catalog.value = [
      ...(await reports.browse({ bodyType: 'Dashboard' })).items,
    ]
    // 地址里指定了就放那张，否则放目录里的第一张
    await select(initialCode ?? catalog.value[0]?.reportCode ?? null)
  }
  catch (error) {
    toast.danger((error as Error).message || t('reporting.screens.catalog_failed'))
  }
  finally {
    catalogLoading.value = false
  }
}

/** 换一张看板：解析出已发布的版本再交给查看器；传空即回到未选 */
async function select(code: null | string): Promise<void> {
  // 先清掉上一张，解析期间显示加载中
  selectedCode.value = code
  resolved.value = null
  document.value = null
  if (!code)
    return
  const item = catalog.value.find(entry => entry.reportCode === code)
  resolving.value = true
  try {
    const result = await reports.resolve({
      reportCode: code,
      // 目录里有就按它所在的一侧取，避免同编码的租户报表与全局报表认错；地址直接指定而目录里没有的交给后端判断
      scope: item
        ? (item.isGlobal ? 'Global' : 'Tenant')
        : 'Auto',
    })
    // 解析期间又换了别的，这份结果作废，下面的报错与加载态同理
    if (selectedCode.value !== code)
      return
    resolved.value = result
    document.value = parseReportJson(result.reportJson, result.reportCode)
  }
  catch (error) {
    if (selectedCode.value === code)
      toast.danger((error as Error).message || t('reporting.screens.resolve_failed'))
  }
  finally {
    if (selectedCode.value === code)
      resolving.value = false
  }
}

/** 下拉框换选；清空即取消选择 */
function onSelect(value: unknown): void {
  void select(typeof value === 'string' && value
    ? value
    : null)
}

/** 按当前的刷新间隔重排自动刷新 */
function restartTimer(): void {
  stopTimer()
  const seconds = refreshSeconds.value
  // 用户关了自动刷新，或报表没定间隔，就只停不起
  if (!autoRefresh.value || !seconds)
    return
  refreshTimer = setInterval(tick, seconds * 1000)
}

/** 停掉自动刷新 */
function stopTimer(): void {
  if (refreshTimer !== undefined)
    clearInterval(refreshTimer)
  refreshTimer = undefined
}

/** 到点刷新：后台时先记下；上一轮还没取完就跳过这一轮 */
function tick(): void {
  // 没人看时不取数，等切回前台由 onVisibilityChange 补
  if (window.document.hidden) {
    refreshMissed = true
    return
  }
  if (!viewerLoading.value)
    void refresh()
}

/** 切回前台：后台期间漏过刷新就补一次，漏了多少次都只补一次 */
function onVisibilityChange(): void {
  if (!window.document.hidden && refreshMissed) {
    refreshMissed = false
    void refresh()
  }
}

/** 让查看器按当前参数重新取数 */
async function refresh(): Promise<void> {
  await viewerRef.value?.refresh()
}

/** 查看器开始或结束一轮取数 */
function onLoadingChange(loading: boolean): void {
  viewerLoading.value = loading
  // 新一轮开始，错误提示重新放开；结束时记下刷新时间
  if (loading)
    errorShown = false
  else
    lastRefreshed.value = new Date()
}

/** 取数失败提示一次，同一轮里后面的不再弹 */
function onLoadError(error: unknown): void {
  if (errorShown)
    return
  errorShown = true
  toast.danger((error as Error)?.message || t('reporting.screens.load_failed'))
}

/** 进入或退出全屏 */
async function toggleFullscreen(): Promise<void> {
  try {
    if (window.document.fullscreenElement)
      await window.document.exitFullscreen()
    else
      await screenRef.value?.requestFullscreen()
  }
  catch (error) {
    // 浏览器不允许全屏时不影响看板，只提示
    toast.warning((error as Error).message || t('reporting.screens.fullscreen_failed'))
  }
}

/** 跟上浏览器的全屏状态：按 Esc 退出不经过按钮，只能从事件得知 */
function onFullscreenChange(): void {
  fullscreen.value = window.document.fullscreenElement === screenRef.value && screenRef.value !== null
}
</script>

<template>
  <div class="report-screens">
    <header class="report-screens__bar">
      <XSelect
        class="report-screens__picker"
        :value="selectedCode"
        :options="options"
        :loading="catalogLoading"
        :placeholder="t('reporting.screens.pick_placeholder')"
        :aria-label="t('reporting.screens.pick_label')"
        @update:value="onSelect"
      />
      <span class="report-screens__hint">{{ refreshHint }}</span>
      <label v-if="refreshSeconds" class="report-screens__auto">
        <XhSwitch v-model:checked="autoRefresh" :aria-label="t('reporting.screens.auto_refresh')" />
        <span>{{ t('reporting.screens.auto_refresh') }}</span>
      </label>
      <div class="report-screens__actions">
        <XIconButton icon="lucide:refresh-cw" :label="t('reporting.screens.refresh')" :loading="viewerLoading || resolving" :disabled="!document" @click="refresh" />
        <XIconButton
          v-if="fullscreenSupported"
          icon="lucide:maximize"
          :label="t('reporting.screens.enter_fullscreen')"
          :disabled="!document"
          @click="toggleFullscreen"
        />
      </div>
    </header>

    <section ref="screenRef" class="report-screens__screen" :data-fullscreen="fullscreen ? 'true' : undefined">
      <header v-if="fullscreen" class="report-screens__overlay">
        <h2 class="report-screens__title">
          {{ resolved?.reportName }}
        </h2>
        <span class="report-screens__clock">
          {{ formatDate(now) }}
          <template v-if="lastRefreshed">
            · {{ t('reporting.screens.last_refreshed', { time: formatDate(lastRefreshed, 'HH:mm:ss') }) }}
          </template>
        </span>
        <XIconButton icon="lucide:minimize" :label="t('reporting.screens.exit_fullscreen')" @click="toggleFullscreen" />
      </header>
      <div v-if="resolving" class="report-screens__loading">
        <XhSpinner />
      </div>
      <ReportViewerHost
        v-else-if="document"
        ref="viewerRef"
        class="report-screens__viewer"
        :report="document"
        :hide-parameters="fullscreen"
        @loading-change="onLoadingChange"
        @load-error="onLoadError"
      />
      <XhEmptyStateRoot v-else-if="!catalogLoading" class="report-screens__empty">
        <XhEmptyStateIndicator>
          <Icon icon="lucide:monitor" width="28" />
        </XhEmptyStateIndicator>
        <XhEmptyStateTitle>{{ catalog.length ? t('reporting.screens.pick_title') : t('reporting.screens.empty_title') }}</XhEmptyStateTitle>
        <XhEmptyStateDescription>{{ catalog.length ? t('reporting.screens.pick_description') : t('reporting.screens.empty_description') }}</XhEmptyStateDescription>
      </XhEmptyStateRoot>
    </section>
  </div>
</template>

<style scoped>
.report-screens {
  display: flex;
  min-block-size: 100%;
  flex-direction: column;
  gap: var(--xh-space-3);
  padding: var(--xh-space-3);
}

.report-screens__bar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--xh-space-3);
}

.report-screens__picker {
  inline-size: 18rem;
  max-inline-size: 100%;
}

.report-screens__hint {
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.report-screens__auto {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-2);
  font-size: var(--xh-text-secondary-size);
}

.report-screens__actions {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1);
  margin-inline-start: auto;
}

.report-screens__screen {
  display: flex;
  min-block-size: 0;
  flex: 1 1 auto;
  flex-direction: column;
  overflow: auto;
  padding: var(--xh-space-3);
  border: var(--xh-stroke-thin) solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background: var(--xh-bg-surface);
}

/* 全屏时铺满屏幕：去掉圆角与描边，背景取页面底色 */
.report-screens__screen[data-fullscreen='true'] {
  gap: var(--xh-space-3);
  padding: var(--xh-space-4);
  border: none;
  border-radius: 0;
  background: var(--xh-bg-canvas);
}

.report-screens__overlay {
  display: flex;
  align-items: center;
  gap: var(--xh-space-3);
}

.report-screens__title {
  min-inline-size: 0;
  flex: 1 1 auto;
  margin: 0;
  overflow: hidden;
  font-size: var(--xh-text-heading-3-size);
  font-weight: var(--xh-font-weight-semibold);
  text-overflow: ellipsis;
  white-space: nowrap;
}

.report-screens__clock {
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-secondary-size);
  font-variant-numeric: tabular-nums;
}

.report-screens__viewer {
  flex: 1 1 auto;
}

.report-screens__loading {
  display: flex;
  justify-content: center;
  padding: var(--xh-space-6);
}

.report-screens__empty {
  margin: auto;
  padding: var(--xh-space-8) var(--xh-space-4);
}

@media (width >= 64rem) {
  .report-screens {
    block-size: 100%;
    overflow: hidden;
  }
}
</style>
