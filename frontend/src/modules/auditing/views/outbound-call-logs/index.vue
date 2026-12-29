<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { OutboundCallLogRow } from '../../components/log-resources'
import type { ListFieldSchema, PageSchema, SchemaActionPayload } from '~/components'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { renderTag, SchemaPage } from '~/components'
import { toast } from '~/composables'
import { outboundCallLogs } from '~/contracts'
import { renderHttpMethod } from '../../components/http-method'
import { outboundCallLogDetailSchema } from '../../components/log-detail-fields'
import { HTTP_METHOD_OPTIONS, yesNoOptions } from '../../components/log-options'
import { outboundCallLogsResource } from '../../components/log-resources'
import { booleanTone } from '../../components/log-tones'
import LogDetailDrawer from '../../components/LogDetailDrawer.vue'
import { decorateTraceFields, gotoTrace } from '../../components/trace-nav'
import { useLogDetail } from '../../components/use-log-detail'

defineOptions({ name: 'AuditingOutboundCallLogsView' })

const { t } = useI18n()
const router = useRouter()
const resource = outboundCallLogsResource()
const { visible: detailVisible, loading: detailLoading, record: detailRecord, open: openDetail } = useLogDetail<OutboundCallLogRow>(id => outboundCallLogs.get({ id }), () => t('auditing.common.detail_load_failed'))

/** SchemaPage 的行类型放宽过，回调里按本页的行类型取用 */
const asRow = (row: object) => row as OutboundCallLogRow

// 写入方是挂了出站调用日志处理器的具名 HttpClient（第三方登录、AI 模型等）；列表不含正文摘要，详情才取
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('auditing.common.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('auditing.outbound_call_logs.keyword_placeholder'),
    width: 220,
    order: 0,
  },
  {
    key: 'occurredAt',
    title: t('auditing.common.occurred_at'),
    dataType: 'datetime',
    sortable: true,
    searchable: true,
    searchRange: true,
    exportable: true,
    minWidth: 170,
    order: 1,
  },
  {
    key: 'method',
    title: t('auditing.common.method'),
    dataType: 'enum',
    advancedSearch: true,
    options: HTTP_METHOD_OPTIONS,
    width: 100,
    order: 2,
    render: row => renderHttpMethod(asRow(row).method),
  },
  {
    key: 'host',
    title: t('auditing.outbound_call_logs.host'),
    dataType: 'string',
    sortable: true,
    searchable: true,
    searchPlaceholder: t('auditing.outbound_call_logs.host'),
    exportable: true,
    minWidth: 180,
    order: 3,
  },
  {
    key: 'url',
    title: t('auditing.outbound_call_logs.url'),
    dataType: 'string',
    ellipsis: true,
    exportable: true,
    minWidth: 260,
    order: 4,
  },
  {
    key: 'succeeded',
    title: t('auditing.common.succeeded'),
    dataType: 'enum',
    searchable: true,
    options: yesNoOptions(t('auditing.common.success'), t('auditing.common.failed')),
    searchPlaceholder: t('auditing.common.succeeded'),
    exportable: true,
    width: 100,
    order: 5,
    render: row => renderTag(asRow(row).succeeded
      ? t('auditing.common.success')
      : t('auditing.common.failed'), booleanTone(asRow(row).succeeded)),
  },
  {
    key: 'statusCode',
    title: t('auditing.common.status_code'),
    dataType: 'number',
    sortable: true,
    advancedSearch: true,
    exportable: true,
    width: 100,
    order: 6,
  },
  {
    key: 'durationMs',
    title: t('auditing.common.duration'),
    dataType: 'number',
    sortable: true,
    exportable: true,
    width: 110,
    order: 7,
    render: row => `${asRow(row).durationMs}ms`,
  },
  {
    key: 'client',
    title: t('auditing.outbound_call_logs.client'),
    dataType: 'string',
    advancedSearch: true,
    exportable: true,
    minWidth: 150,
    order: 8,
  },
  {
    key: 'businessKey',
    title: t('auditing.outbound_call_logs.business_key'),
    dataType: 'string',
    advancedSearch: true,
    exportable: true,
    minWidth: 150,
    order: 9,
  },
  {
    key: 'error',
    title: t('auditing.outbound_call_logs.error'),
    dataType: 'string',
    ellipsis: true,
    visible: false,
    minWidth: 220,
    order: 10,
  },
  {
    key: 'userName',
    title: t('auditing.common.user_name'),
    dataType: 'string',
    advancedSearch: true,
    minWidth: 120,
    order: 11,
  },
  {
    key: 'traceId',
    title: t('auditing.common.trace_id'),
    dataType: 'string',
    advancedSearch: true,
    exportable: true,
    minWidth: 300,
    order: 12,
  },
  {
    key: 'minDurationMs',
    title: t('auditing.common.min_duration'),
    dataType: 'number',
    visible: false,
    advancedSearch: true,
    searchPlaceholder: t('auditing.common.min_duration'),
    order: 13,
  },
  {
    key: 'maxDurationMs',
    title: t('auditing.common.max_duration'),
    dataType: 'number',
    visible: false,
    advancedSearch: true,
    searchPlaceholder: t('auditing.common.max_duration'),
    order: 14,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'auditing.outbound-call-logs',
  pageName: t('auditing.outbound_call_logs.title'),
  exportPermission: 'auditing.outbound-call-logs.read',
  rowKey: 'id',
  fields: decorateTraceFields(fields.value, router),
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'view',
      title: t('common.actions.detail'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'trace',
      title: t('auditing.common.trace_action'),
      scope: 'row',
      icon: 'lucide:route',
    },
  ],
}))

const detailSchema = computed(() => outboundCallLogDetailSchema(t))

/** 分发行操作：查看详情、跳到链路追踪 */
function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  // 追踪按这一行的链路标识、会话、用户名依次取；三个都没有就跳不了，提示一下
  if (payload.key === 'view' && row)
    void openDetail(row)
  else if (payload.key === 'trace' && row && !gotoTrace(router, row, row.occurredAt))
    toast.warning(t('auditing.traces.value_required'))
}
</script>

<template>
  <SchemaPage :schema="schema" @action="onAction">
    <LogDetailDrawer
      v-model:show="detailVisible"
      :schema="detailSchema"
      :loading="detailLoading"
      :record="detailRecord"
      :title="t('auditing.outbound_call_logs.detail_title')"
    />
  </SchemaPage>
</template>
