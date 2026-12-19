<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { WebhookDeliveryDetail, WebhookDeliveryRow } from './webhook-delivery'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { renderTag, SchemaPage } from '~/components'
import { toast } from '~/composables'
import { webhookDeliveries } from '~/contracts'
import { ApiError } from '~/request'
import OpenPlatformWebhookDeliveryDrawer from './components/OpenPlatformWebhookDeliveryDrawer.vue'
import { canRedeliver, failureLabel, formatElapsed, redeliverSummary, statusLabel, statusOptions, statusTone, webhookDeliveryResource } from './webhook-delivery'

/**
 * Webhook 投递记录：推给订阅方的每一次事件，看尝试结果，按条或批量重推
 * 只看本侧的；列表不含请求体与响应体，详情才取
 */
defineOptions({ name: 'OpenPlatformWebhookDeliveriesView' })

const { t } = useI18n()
const resource = webhookDeliveryResource()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
const detailVisible = ref(false)
const detailLoading = ref(false)
const detail = ref<WebhookDeliveryDetail | null>(null)
/** 重推进行中，挡住重复提交 */
const redelivering = ref(false)

/** 行类型在 SchemaPage 边界放宽成 object，这里按本页的行类型取用 */
const asRow = (row: object) => row as WebhookDeliveryRow

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('openplatform.webhook_deliveries.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('openplatform.webhook_deliveries.keyword_placeholder'),
    width: 220,
    order: 0,
  },
  {
    key: 'createdAt',
    title: t('openplatform.webhook_deliveries.created_at'),
    dataType: 'datetime',
    sortable: true,
    searchable: true,
    searchRange: true,
    exportable: true,
    minWidth: 170,
    order: 1,
  },
  {
    key: 'eventType',
    title: t('openplatform.webhook_deliveries.event_type'),
    dataType: 'string',
    searchable: true,
    searchPlaceholder: t('openplatform.webhook_deliveries.event_type'),
    exportable: true,
    minWidth: 220,
    order: 2,
  },
  {
    key: 'subscriptionName',
    title: t('openplatform.webhook_deliveries.subscription'),
    dataType: 'string',
    exportable: true,
    minWidth: 140,
    order: 3,
  },
  {
    key: 'status',
    title: t('openplatform.webhook_deliveries.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    options: statusOptions(t),
    searchPlaceholder: t('openplatform.webhook_deliveries.status'),
    exportable: true,
    width: 110,
    order: 4,
    render: row => renderTag(statusLabel(t, asRow(row).status), statusTone(asRow(row).status)),
  },
  {
    key: 'attempts',
    title: t('openplatform.webhook_deliveries.attempts'),
    dataType: 'number',
    sortable: true,
    exportable: true,
    width: 100,
    order: 5,
  },
  {
    key: 'responseStatus',
    title: t('openplatform.webhook_deliveries.response_status'),
    dataType: 'number',
    exportable: true,
    width: 110,
    order: 6,
  },
  {
    key: 'failure',
    title: t('openplatform.webhook_deliveries.failure'),
    dataType: 'string',
    exportable: true,
    minWidth: 140,
    order: 7,
    render: (row) => {
      const failure = asRow(row).failure
      return failure
        ? failureLabel(t, failure)
        : '-'
    },
  },
  {
    key: 'businessKey',
    title: t('openplatform.webhook_deliveries.business_key'),
    dataType: 'string',
    searchable: true,
    searchPlaceholder: t('openplatform.webhook_deliveries.business_key'),
    exportable: true,
    minWidth: 150,
    order: 8,
  },
  {
    key: 'targetUrl',
    title: t('openplatform.webhook_deliveries.target_url'),
    dataType: 'string',
    ellipsis: true,
    exportable: true,
    minWidth: 220,
    order: 9,
  },
  {
    key: 'elapsedMs',
    title: t('openplatform.webhook_deliveries.elapsed'),
    dataType: 'number',
    exportable: true,
    width: 100,
    order: 10,
    render: row => formatElapsed(asRow(row).elapsedMs),
  },
  {
    key: 'lastAttemptAt',
    title: t('openplatform.webhook_deliveries.last_attempt_at'),
    dataType: 'datetime',
    exportable: true,
    minWidth: 170,
    order: 11,
  },
  {
    key: 'nextAt',
    title: t('openplatform.webhook_deliveries.next_at'),
    dataType: 'datetime',
    visible: false,
    exportable: true,
    minWidth: 170,
    order: 12,
  },
  {
    key: 'eventId',
    title: t('openplatform.webhook_deliveries.event_id'),
    dataType: 'string',
    visible: false,
    advancedSearch: true,
    exportable: true,
    minWidth: 260,
    order: 13,
  },
  {
    key: 'subscriptionId',
    title: t('openplatform.webhook_deliveries.subscription_id'),
    dataType: 'string',
    visible: false,
    advancedSearch: true,
    exportable: true,
    minWidth: 260,
    order: 14,
  },
  {
    key: 'errorMessage',
    title: t('openplatform.webhook_deliveries.error_message'),
    dataType: 'string',
    visible: false,
    ellipsis: true,
    exportable: true,
    minWidth: 220,
    order: 15,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'openplatform.webhook-deliveries',
  pageName: t('openplatform.webhook_deliveries.title'),
  exportPermission: 'openplatform.webhook-deliveries.read',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'view',
      title: t('openplatform.webhook_deliveries.action_view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'redeliver',
      title: t('openplatform.webhook_deliveries.action_redeliver'),
      scope: 'row',
      icon: 'lucide:rotate-ccw',
      permission: 'openplatform.webhook-deliveries.redeliver',
      confirm: true,
      confirmText: row => t('openplatform.webhook_deliveries.confirm_redeliver', { eventType: asRow(row).eventType }),
      visible: row => canRedeliver(asRow(row)),
    },
    {
      key: 'batch-redeliver',
      title: t('openplatform.webhook_deliveries.action_batch_redeliver'),
      scope: 'batch',
      permission: 'openplatform.webhook-deliveries.redeliver',
      confirm: true,
      confirmText: t('openplatform.webhook_deliveries.confirm_batch_redeliver'),
    },
  ],
}))

/** 打开详情抽屉，取带请求体与响应体的完整记录 */
async function openDetail(row: WebhookDeliveryRow) {
  // 先清掉上一条再打开，加载中不会看到别的记录
  detail.value = null
  detailVisible.value = true
  detailLoading.value = true
  try {
    detail.value = await webhookDeliveries.get({ id: row.id })
  }
  catch (error) {
    // 取不到就把抽屉收掉，不留一个空的
    detailVisible.value = false
    toast.danger(error instanceof ApiError
      ? error.detail
      : t('openplatform.webhook_deliveries.msg_load_failed'))
  }
  finally {
    detailLoading.value = false
  }
}

/** 重推选中的投递：一条与批量走同一个接口 */
async function redeliver(rows: WebhookDeliveryRow[]) {
  // 批量选中的可能混有还在等待的，先筛掉；一条都不剩或上一次还没完就不发
  const ids = rows.filter(canRedeliver).map(row => row.id)
  if (ids.length === 0 || redelivering.value)
    return
  redelivering.value = true
  try {
    const summary = redeliverSummary(t, await webhookDeliveries.redeliver({ ids }))
    toast[summary.tone](summary.text)
    // 重推后状态变了，列表跟着重取
    void schemaPageRef.value?.reload()
  }
  catch (error) {
    toast.danger(error instanceof ApiError
      ? error.detail
      : t('openplatform.webhook_deliveries.msg_redeliver_error'))
  }
  finally {
    redelivering.value = false
  }
}

/** 分发查看、重推与批量重推；重推类的 SchemaPage 已先确认过 */
function onAction(payload: SchemaActionPayload) {
  if (payload.key === 'view' && payload.row) {
    void openDetail(asRow(payload.row))
  }
  else if (payload.key === 'redeliver' && payload.row) {
    void redeliver([
      asRow(payload.row),
    ])
  }
  else if (payload.key === 'batch-redeliver') {
    void redeliver((payload.rows ?? []).map(asRow))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <OpenPlatformWebhookDeliveryDrawer v-model:show="detailVisible" :loading="detailLoading" :detail="detail" />
  </SchemaPage>
</template>
