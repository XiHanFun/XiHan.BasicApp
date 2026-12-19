<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { LogDetailEntry } from './log-detail-view'
import type { LogDetailField, LogDetailGroup, LogDetailSchema } from './log-detail.types'
import { XhButton, XhClipboardCopyTrigger, XhClipboardIndicator, XhClipboardRoot, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerRoot, XhDrawerTitle, XhSeparator, XhSpinner, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { Icon, XJsonBlock } from '~/components'
import { formatDate, getOptionLabel } from '~/utils'
import { buildLogDetailView } from './log-detail-view'
import { gotoTraceDimension } from './trace-nav'

/**
 * 日志详情抽屉：各日志页、链路追踪与升级记录共用，显示哪些字段由调用方的 schema 描述
 *
 * 抬头一眼看懂「谁、什么时候、做了什么、成没成功」，其余字段按分组排成描边、标签在上的描述列表
 * 原始数据（请求体、堆栈、User-Agent 等）排在最后；空值不显示，标识类的值可复制，追踪维度可点开链路追踪
 */
defineOptions({ name: 'LogDetailDrawer' })

const props = withDefaults(
  defineProps<{
    schema: LogDetailSchema
    loading?: boolean
    record?: object | null
    show: boolean
    title: string
  }>(),
  {
    loading: false,
    record: null,
  },
)

const emit = defineEmits<{
  (event: 'update:show', value: boolean): void
}>()

const { t } = useI18n()
const router = useRouter()
/** 抽屉开关转接给父组件，里面点开链路追踪时也经它关掉 */
const visible = computed({
  get: () => props.show,
  set: value => emit('update:show', value),
})

/** 字节数换成 B / KB / MB；不是数字的原样显示 */
function formatSize(value: unknown) {
  const size = Number(value)
  if (!Number.isFinite(size))
    return String(value)
  if (size < 1024)
    return `${size}B`
  if (size < 1024 * 1024)
    return `${(size / 1024).toFixed(1)}KB`
  return `${(size / 1024 / 1024).toFixed(1)}MB`
}

/** 按字段类型把值排成展示文字；空值在排视图时已经滤掉，这里不会遇到 */
function formatValue(field: LogDetailField, value: unknown) {
  switch (field.type) {
    case 'boolean':
      return value
        ? field.trueText ?? t('common.statuses.yes')
        : field.falseText ?? t('common.statuses.no')
    case 'bytes':
      return formatSize(value)
    // 代码块：字符串原样，对象转成 JSON 交给折叠树显示
    case 'code':
      return typeof value === 'string'
        ? value
        : JSON.stringify(value)
    case 'date':
      return formatDate(String(value))
    case 'duration':
      return `${value}ms`
    // 枚举值换成选项里的文案
    case 'enum':
      return getOptionLabel(field.options ?? [], value as number | string)
    default:
      return String(value)
  }
}

/** 排好的详情视图：抬头、分组与代码块；还没有记录时为空 */
const view = computed(() => props.record
  ? buildLogDetailView(props.schema, props.record, formatValue)
  : null)

/** 记录的发生时间：跳链路追踪时把时间窗口居中到这一刻 */
const recordTime = computed(() => {
  const key = props.schema.header.timeKey
  const value = key ? (props.record as Record<string, unknown> | null)?.[key] : null
  return typeof value === 'string'
    ? value
    : null
})

const GROUP_LABEL_KEYS: Record<LogDetailGroup, string> = {
  subject: 'auditing.detail.group_subject',
  request: 'auditing.detail.group_request',
  client: 'auditing.detail.group_client',
  runtime: 'auditing.detail.group_runtime',
  handling: 'auditing.detail.group_handling',
  trace: 'auditing.detail.group_trace',
}

/** 放标识、地址这类长值的组排两列，其余排三列 */
function columnsOf(entries: LogDetailEntry[]) {
  return entries.some(entry => entry.field.mono)
    ? 2
    : 3
}

/** 按这个值跳到链路追踪页，跳成了就关掉抽屉 */
function openTrace(entry: LogDetailEntry) {
  if (entry.field.trace && gotoTraceDimension(router, entry.field.trace, entry.raw, recordTime.value))
    visible.value = false
}

const clipboardTranslations = computed(() => ({
  copy: t('auditing.detail.copy'),
  copied: t('auditing.detail.copied'),
}))
</script>

<template>
  <XhDrawerRoot v-model:open="visible" placement="right">
    <XhDrawerContent class="w-4xl">
      <XhDrawerTitle>{{ title }}</XhDrawerTitle>
      <XhDrawerCloseTrigger />
      <div class="xh-loading-stage" :class="{ 'is-loading': loading }">
        <div class="xh-loading-stage__veil">
          <XhSpinner />
        </div>
        <div>
          <div v-if="view" class="log-detail">
            <!-- 抬头：做了什么、成没成功，下一行是谁、什么时候、在哪 -->
            <header class="log-detail__header">
              <div class="log-detail__headline">
                <span class="log-detail__title">{{ view.title || title }}</span>
                <XhTagRoot v-if="view.status" variant="subtle" :tone="view.status.tone" size="sm">
                  <XhTagLabel>{{ view.status.text }}</XhTagLabel>
                </XhTagRoot>
                <XhTagRoot v-for="badge in view.badges" :key="badge.field.key" variant="outline" tone="neutral" size="sm">
                  <XhTagLabel>{{ badge.field.type === 'duration' || badge.field.type === 'enum' || badge.field.type === 'boolean' ? badge.text : `${badge.field.label} ${badge.text}` }}</XhTagLabel>
                </XhTagRoot>
              </div>
              <div v-if="view.meta.length" class="log-detail__meta">
                <template v-for="(entry, index) in view.meta" :key="entry.field.key">
                  <span v-if="index > 0" aria-hidden="true">·</span>
                  <XhButton
                    v-if="entry.field.trace"
                    variant="link"
                    size="sm"
                    class="xh-link-button"
                    :aria-label="t('auditing.detail.open_trace', { label: entry.field.label, value: entry.text })"
                    @click="openTrace(entry)"
                  >
                    {{ entry.text }}
                  </XhButton>
                  <span v-else>{{ entry.text }}</span>
                </template>
              </div>
            </header>

            <!-- 分组：描边、标签在上 -->
            <section v-for="group in view.groups" :key="group.group" class="log-detail__section" :aria-label="t(GROUP_LABEL_KEYS[group.group])">
              <XhSeparator>{{ t(GROUP_LABEL_KEYS[group.group]) }}</XhSeparator>
              <XhDescriptionsRoot :columns="columnsOf(group.entries)" variant="outline" size="sm">
                <XhDescriptionsItem
                  v-for="entry in group.entries"
                  :key="entry.field.key"
                  :span="entry.field.span === 'full' ? columnsOf(group.entries) : undefined"
                >
                  <XhDescriptionsLabel>{{ entry.field.label }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>
                    <span class="log-detail__value" :class="{ 'log-detail__value--mono': entry.field.mono }">
                      <XhButton
                        v-if="entry.field.trace"
                        variant="link"
                        size="sm"
                        class="xh-link-button"
                        :aria-label="t('auditing.detail.open_trace', { label: entry.field.label, value: entry.text })"
                        @click="openTrace(entry)"
                      >
                        {{ entry.text }}
                      </XhButton>
                      <span v-else>{{ entry.text }}</span>
                      <XhClipboardRoot
                        v-if="entry.field.mono"
                        :value="entry.raw"
                        variant="ghost"
                        size="sm"
                        :translations="clipboardTranslations"
                      >
                        <XhClipboardCopyTrigger>
                          <XhClipboardIndicator>
                            <Icon icon="lucide:copy" />
                          </XhClipboardIndicator>
                          <XhClipboardIndicator copied>
                            <Icon icon="lucide:check" />
                          </XhClipboardIndicator>
                        </XhClipboardCopyTrigger>
                      </XhClipboardRoot>
                    </span>
                  </XhDescriptionsValue>
                </XhDescriptionsItem>
              </XhDescriptionsRoot>
            </section>

            <!-- 原始数据：JSON 展开成树，其余原样；自带复制 -->
            <section v-for="block in view.blocks" :key="block.field.key" class="log-detail__section" :aria-label="block.field.label">
              <XhSeparator>{{ block.field.label }}</XhSeparator>
              <XJsonBlock :raw="block.text" :default-expanded-depth="2" max-height="22rem" />
            </section>
          </div>
        </div>
      </div>
    </XhDrawerContent>
  </XhDrawerRoot>
</template>

<style scoped>
.log-detail {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
}

.log-detail__header {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1);
}

.log-detail__headline {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--xh-space-2);
}

.log-detail__title {
  font-size: var(--xh-text-heading-3-size);
  font-weight: var(--xh-text-heading-3-weight);
  word-break: break-all;
}

.log-detail__meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--xh-space-1);
  color: var(--xh-fg-muted);
}

.log-detail__section {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
}

.log-detail__value {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-1);
  max-inline-size: 100%;
  white-space: pre-wrap;
  word-break: break-word;
}

.log-detail__value--mono {
  font-family: var(--xh-font-family-mono);
  word-break: break-all;
}
</style>
