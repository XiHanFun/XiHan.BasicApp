<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { WebhookDeliveryDetail } from '../webhook-delivery'
import { XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerRoot, XhDrawerTitle, XhSeparator, XhSpinner, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { XJsonBlock } from '~/components'
import { formatDate } from '~/utils'
import { failureLabel, formatElapsed, statusLabel, statusTone } from '../webhook-delivery'

/**
 * Webhook 投递详情抽屉
 *
 * 抬头是事件类型、状态与尝试次数，其下是投递与最近一次尝试的各项，最后是请求体与最近一次的响应体
 */
defineOptions({ name: 'OpenPlatformWebhookDeliveryDrawer' })

const props = withDefaults(defineProps<{
  show: boolean
  loading?: boolean
  detail?: WebhookDeliveryDetail | null
}>(), {
  loading: false,
  detail: null,
})

const emit = defineEmits<{
  (event: 'update:show', value: boolean): void
}>()

const { t } = useI18n()
const visible = computed({
  get: () => props.show,
  set: value => emit('update:show', value),
})

/** 投递与最近一次尝试的各项：空值不显示 */
const entries = computed(() => {
  const detail = props.detail
  if (!detail)
    return []
  return [
    {
      key: 'targetUrl',
      label: t('openplatform.webhook_deliveries.target_url'),
      value: detail.targetUrl,
      mono: true,
      wide: true,
    },
    {
      key: 'subscription',
      label: t('openplatform.webhook_deliveries.subscription'),
      value: detail.subscriptionName ?? detail.subscriptionId,
    },
    {
      key: 'createdAt',
      label: t('openplatform.webhook_deliveries.created_at'),
      value: formatDate(detail.createdAt),
    },
    {
      key: 'eventId',
      label: t('openplatform.webhook_deliveries.event_id'),
      value: detail.eventId,
      mono: true,
    },
    {
      key: 'businessKey',
      label: t('openplatform.webhook_deliveries.business_key'),
      value: detail.businessKey,
      mono: true,
    },
    {
      key: 'lastAttemptAt',
      label: t('openplatform.webhook_deliveries.last_attempt_at'),
      value: detail.lastAttemptAt
        ? formatDate(detail.lastAttemptAt)
        : null,
    },
    {
      key: 'nextAt',
      label: t('openplatform.webhook_deliveries.next_at'),
      value: detail.nextAt
        ? formatDate(detail.nextAt)
        : null,
    },
    {
      key: 'responseStatus',
      label: t('openplatform.webhook_deliveries.response_status'),
      value: detail.responseStatus ?? null,
    },
    {
      key: 'elapsed',
      label: t('openplatform.webhook_deliveries.elapsed'),
      value: detail.elapsedMs === null || detail.elapsedMs === undefined
        ? null
        : formatElapsed(detail.elapsedMs),
    },
    {
      key: 'failure',
      label: t('openplatform.webhook_deliveries.failure'),
      value: detail.failure
        ? failureLabel(t, detail.failure)
        : null,
    },
    {
      key: 'errorMessage',
      label: t('openplatform.webhook_deliveries.error_message'),
      value: detail.errorMessage,
      wide: true,
    },
    {
      key: 'redeliveryOf',
      label: t('openplatform.webhook_deliveries.redelivery_of'),
      value: detail.redeliveryOf,
      mono: true,
    },
    {
      key: 'id',
      label: t('openplatform.webhook_deliveries.id'),
      value: detail.id,
      mono: true,
    },
  ].filter(entry => entry.value !== null && entry.value !== undefined && entry.value !== '')
})
</script>

<template>
  <XhDrawerRoot v-model:open="visible" placement="right">
    <XhDrawerContent class="w-4xl">
      <XhDrawerTitle>{{ t('openplatform.webhook_deliveries.detail_title') }}</XhDrawerTitle>
      <XhDrawerCloseTrigger />
      <div class="xh-loading-stage" :class="{ 'is-loading': loading }">
        <div class="xh-loading-stage__veil">
          <XhSpinner />
        </div>
        <div v-if="detail" class="delivery-detail">
          <header class="delivery-detail__header">
            <span class="delivery-detail__title">{{ detail.eventType }}</span>
            <XhTagRoot variant="subtle" :tone="statusTone(detail.status)" size="sm">
              <XhTagLabel>{{ statusLabel(t, detail.status) }}</XhTagLabel>
            </XhTagRoot>
            <XhTagRoot variant="outline" tone="neutral" size="sm">
              <XhTagLabel>{{ t('openplatform.webhook_deliveries.attempts_badge', { count: detail.attempts }) }}</XhTagLabel>
            </XhTagRoot>
          </header>

          <XhDescriptionsRoot :columns="2" variant="outline" size="sm">
            <XhDescriptionsItem v-for="entry in entries" :key="entry.key" :span="entry.wide ? 2 : undefined">
              <XhDescriptionsLabel>{{ entry.label }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <span class="delivery-detail__value" :class="{ 'delivery-detail__value--mono': entry.mono }">{{ entry.value }}</span>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>

          <section class="delivery-detail__section" :aria-label="t('openplatform.webhook_deliveries.payload')">
            <XhSeparator>{{ t('openplatform.webhook_deliveries.payload') }}</XhSeparator>
            <XJsonBlock :raw="detail.payload" :default-expanded-depth="2" max-height="28rem" />
          </section>

          <section v-if="detail.responseBody" class="delivery-detail__section" :aria-label="t('openplatform.webhook_deliveries.response_body')">
            <XhSeparator>{{ t('openplatform.webhook_deliveries.response_body') }}</XhSeparator>
            <XJsonBlock :raw="detail.responseBody" :default-expanded-depth="2" max-height="20rem" />
          </section>
        </div>
      </div>
    </XhDrawerContent>
  </XhDrawerRoot>
</template>

<style scoped>
.delivery-detail {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
}

.delivery-detail__header {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--xh-space-2);
}

.delivery-detail__title {
  font-size: var(--xh-text-heading-3-size);
  font-weight: var(--xh-text-heading-3-weight);
  word-break: break-all;
}

.delivery-detail__section {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
}

.delivery-detail__value {
  white-space: pre-wrap;
  word-break: break-word;
}

.delivery-detail__value--mono {
  font-family: var(--xh-font-family-mono);
  word-break: break-all;
}
</style>
