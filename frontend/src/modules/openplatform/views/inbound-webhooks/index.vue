<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { InboundWebhookDetail, InboundWebhookRow } from './inbound-webhook'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { renderTag, SchemaPage } from '~/components'
import { toast } from '~/composables'
import { inboundWebhooks } from '~/contracts'
import { ApiError } from '~/request'
import OpenPlatformInboundWebhookDrawer from './components/OpenPlatformInboundWebhookDrawer.vue'
import { canReplay, formatBytes, inboundWebhookResource, replaySummary, statusLabel, statusOptions, statusTone } from './inbound-webhook'

/**
 * 入站 Webhook 报文：第三方回调收到的报文，看验签与处理的结果，按条或批量重放
 * 报文在平台库，只有平台一侧有这一页；列表不含请求头与请求体，详情才取
 */
defineOptions({ name: 'OpenPlatformInboundWebhooksView' })

const { t } = useI18n()
const resource = inboundWebhookResource()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
const detailVisible = ref(false)
const detailLoading = ref(false)
const detail = ref<InboundWebhookDetail | null>(null)
const replaying = ref(false)

const asRow = (row: object) => row as InboundWebhookRow

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('openplatform.inbound_webhooks.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('openplatform.inbound_webhooks.keyword_placeholder'),
    width: 220,
    order: 0,
  },
  {
    key: 'receivedAt',
    title: t('openplatform.inbound_webhooks.received_at'),
    dataType: 'datetime',
    sortable: true,
    searchable: true,
    searchRange: true,
    exportable: true,
    minWidth: 170,
    order: 1,
  },
  {
    key: 'kind',
    title: t('openplatform.inbound_webhooks.kind'),
    dataType: 'string',
    sortable: true,
    searchable: true,
    searchPlaceholder: t('openplatform.inbound_webhooks.kind'),
    exportable: true,
    minWidth: 120,
    order: 2,
  },
  {
    key: 'subpath',
    title: t('openplatform.inbound_webhooks.subpath'),
    dataType: 'string',
    ellipsis: true,
    exportable: true,
    minWidth: 140,
    order: 3,
  },
  {
    key: 'status',
    title: t('openplatform.inbound_webhooks.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    options: statusOptions(t),
    searchPlaceholder: t('openplatform.inbound_webhooks.status'),
    exportable: true,
    width: 110,
    order: 4,
    render: row => renderTag(statusLabel(t, asRow(row).status), statusTone(asRow(row).status)),
  },
  {
    key: 'attempts',
    title: t('openplatform.inbound_webhooks.attempts'),
    dataType: 'number',
    sortable: true,
    exportable: true,
    width: 100,
    order: 5,
  },
  {
    key: 'businessKey',
    title: t('openplatform.inbound_webhooks.business_key'),
    dataType: 'string',
    searchable: true,
    searchPlaceholder: t('openplatform.inbound_webhooks.business_key'),
    exportable: true,
    minWidth: 150,
    order: 6,
  },
  {
    key: 'errorMessage',
    title: t('openplatform.inbound_webhooks.error_message'),
    dataType: 'string',
    ellipsis: true,
    exportable: true,
    minWidth: 220,
    order: 7,
  },
  {
    key: 'method',
    title: t('openplatform.inbound_webhooks.method'),
    dataType: 'string',
    advancedSearch: true,
    exportable: true,
    width: 90,
    order: 8,
  },
  {
    key: 'operationId',
    title: t('openplatform.inbound_webhooks.operation_id'),
    dataType: 'string',
    advancedSearch: true,
    exportable: true,
    minWidth: 160,
    order: 9,
  },
  {
    key: 'remoteAddress',
    title: t('openplatform.inbound_webhooks.remote_address'),
    dataType: 'string',
    advancedSearch: true,
    exportable: true,
    minWidth: 130,
    order: 10,
  },
  {
    key: 'bodySize',
    title: t('openplatform.inbound_webhooks.body_size'),
    dataType: 'number',
    sortable: true,
    exportable: true,
    width: 110,
    order: 11,
    render: row => formatBytes(asRow(row).bodySize),
  },
  {
    key: 'errorCode',
    title: t('openplatform.inbound_webhooks.error_code'),
    dataType: 'string',
    visible: false,
    exportable: true,
    minWidth: 200,
    order: 12,
  },
  {
    key: 'processedAt',
    title: t('openplatform.inbound_webhooks.processed_at'),
    dataType: 'datetime',
    visible: false,
    exportable: true,
    minWidth: 170,
    order: 13,
  },
  {
    key: 'traceId',
    title: t('openplatform.inbound_webhooks.trace_id'),
    dataType: 'string',
    visible: false,
    advancedSearch: true,
    exportable: true,
    minWidth: 260,
    order: 14,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'openplatform.inbound-webhooks',
  pageName: t('openplatform.inbound_webhooks.title'),
  exportPermission: 'openplatform.inbound-webhooks.read',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'view',
      title: t('openplatform.inbound_webhooks.action_view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'replay',
      title: t('openplatform.inbound_webhooks.action_replay'),
      scope: 'row',
      icon: 'lucide:rotate-ccw',
      permission: 'openplatform.inbound-webhooks.replay',
      confirm: true,
      confirmText: row => t('openplatform.inbound_webhooks.confirm_replay', { kind: asRow(row).kind }),
      visible: row => canReplay(asRow(row)),
    },
    {
      key: 'batch-replay',
      title: t('openplatform.inbound_webhooks.action_batch_replay'),
      scope: 'batch',
      permission: 'openplatform.inbound-webhooks.replay',
      confirm: true,
      confirmText: t('openplatform.inbound_webhooks.confirm_batch_replay'),
    },
  ],
}))

async function openDetail(row: InboundWebhookRow) {
  detail.value = null
  detailVisible.value = true
  detailLoading.value = true
  try {
    detail.value = await inboundWebhooks.get({ id: row.id })
  }
  catch (error) {
    detailVisible.value = false
    toast.danger(error instanceof ApiError
      ? error.detail
      : t('openplatform.inbound_webhooks.msg_load_failed'))
  }
  finally {
    detailLoading.value = false
  }
}

async function replay(rows: InboundWebhookRow[]) {
  const ids = rows.filter(canReplay).map(row => row.id)
  if (ids.length === 0 || replaying.value)
    return
  replaying.value = true
  try {
    const summary = replaySummary(t, await inboundWebhooks.replay({ ids }))
    toast[summary.tone](summary.text)
    void schemaPageRef.value?.reload()
  }
  catch (error) {
    toast.danger(error instanceof ApiError
      ? error.detail
      : t('openplatform.inbound_webhooks.msg_replay_error'))
  }
  finally {
    replaying.value = false
  }
}

function onAction(payload: SchemaActionPayload) {
  if (payload.key === 'view' && payload.row) {
    void openDetail(asRow(payload.row))
  }
  else if (payload.key === 'replay' && payload.row) {
    void replay([
      asRow(payload.row),
    ])
  }
  else if (payload.key === 'batch-replay') {
    void replay((payload.rows ?? []).map(asRow))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <OpenPlatformInboundWebhookDrawer v-model:show="detailVisible" :loading="detailLoading" :detail="detail" />
  </SchemaPage>
</template>
