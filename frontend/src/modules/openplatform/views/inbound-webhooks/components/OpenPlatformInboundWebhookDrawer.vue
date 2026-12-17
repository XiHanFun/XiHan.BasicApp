<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { InboundWebhookDetail } from '../inbound-webhook'
import { XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerRoot, XhDrawerTitle, XhSeparator, XhSpinner, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { XJsonBlock } from '~/components'
import { formatDate } from '~/utils'
import { formatBytes, requestLine, statusLabel, statusTone } from '../inbound-webhook'

/**
 * 入站报文详情抽屉
 *
 * 抬头是类型、状态与处理次数，其下是接收与处理的各项，最后是请求头与请求体；签名、密钥、令牌这类值后端已打码
 */
defineOptions({ name: 'OpenPlatformInboundWebhookDrawer' })

const props = withDefaults(defineProps<{
  show: boolean
  loading?: boolean
  detail?: InboundWebhookDetail | null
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

/** 接收与处理的各项：空值不显示 */
const entries = computed(() => {
  const detail = props.detail
  if (!detail)
    return []
  return [
    {
      key: 'request',
      label: t('openplatform.inbound_webhooks.request'),
      value: requestLine(detail),
      mono: true,
    },
    {
      key: 'receivedAt',
      label: t('openplatform.inbound_webhooks.received_at'),
      value: formatDate(detail.receivedAt),
    },
    {
      key: 'remoteAddress',
      label: t('openplatform.inbound_webhooks.remote_address'),
      value: detail.remoteAddress,
      mono: true,
    },
    {
      key: 'contentType',
      label: t('openplatform.inbound_webhooks.content_type'),
      value: detail.contentType,
    },
    {
      key: 'bodySize',
      label: t('openplatform.inbound_webhooks.body_size'),
      value: formatBytes(detail.bodySize),
    },
    {
      key: 'businessKey',
      label: t('openplatform.inbound_webhooks.business_key'),
      value: detail.businessKey,
      mono: true,
    },
    {
      key: 'operationId',
      label: t('openplatform.inbound_webhooks.operation_id'),
      value: detail.operationId,
      mono: true,
    },
    {
      key: 'verifiedAt',
      label: t('openplatform.inbound_webhooks.verified_at'),
      value: detail.verifiedAt
        ? formatDate(detail.verifiedAt)
        : null,
    },
    {
      key: 'processedAt',
      label: t('openplatform.inbound_webhooks.processed_at'),
      value: detail.processedAt
        ? formatDate(detail.processedAt)
        : null,
    },
    {
      key: 'errorCode',
      label: t('openplatform.inbound_webhooks.error_code'),
      value: detail.errorCode,
      mono: true,
    },
    {
      key: 'errorMessage',
      label: t('openplatform.inbound_webhooks.error_message'),
      value: detail.errorMessage,
    },
    {
      key: 'traceId',
      label: t('openplatform.inbound_webhooks.trace_id'),
      value: detail.traceId,
      mono: true,
    },
    {
      key: 'id',
      label: t('openplatform.inbound_webhooks.id'),
      value: detail.id,
      mono: true,
    },
  ].filter(entry => entry.value !== null && entry.value !== undefined && entry.value !== '')
})
</script>

<template>
  <XhDrawerRoot v-model:open="visible" placement="right">
    <XhDrawerContent class="w-4xl">
      <XhDrawerTitle>{{ t('openplatform.inbound_webhooks.detail_title') }}</XhDrawerTitle>
      <XhDrawerCloseTrigger />
      <div class="xh-loading-stage" :class="{ 'is-loading': loading }">
        <div class="xh-loading-stage__veil">
          <XhSpinner />
        </div>
        <div v-if="detail" class="inbound-detail">
          <header class="inbound-detail__header">
            <span class="inbound-detail__title">{{ detail.subpath ? `${detail.kind} · ${detail.subpath}` : detail.kind }}</span>
            <XhTagRoot variant="subtle" :tone="statusTone(detail.status)" size="sm">
              <XhTagLabel>{{ statusLabel(t, detail.status) }}</XhTagLabel>
            </XhTagRoot>
            <XhTagRoot variant="outline" tone="neutral" size="sm">
              <XhTagLabel>{{ t('openplatform.inbound_webhooks.attempts_badge', { count: detail.attempts }) }}</XhTagLabel>
            </XhTagRoot>
          </header>

          <XhDescriptionsRoot :columns="2" variant="outline" size="sm">
            <XhDescriptionsItem v-for="entry in entries" :key="entry.key" :span="entry.key === 'request' || entry.key === 'errorMessage' ? 2 : undefined">
              <XhDescriptionsLabel>{{ entry.label }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <span class="inbound-detail__value" :class="{ 'inbound-detail__value--mono': entry.mono }">{{ entry.value }}</span>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>

          <section class="inbound-detail__section" :aria-label="t('openplatform.inbound_webhooks.headers')">
            <XhSeparator>{{ t('openplatform.inbound_webhooks.headers') }}</XhSeparator>
            <XhDescriptionsRoot :columns="1" variant="outline" size="sm">
              <XhDescriptionsItem v-for="(header, index) in detail.headers" :key="`${header.name}-${index}`">
                <XhDescriptionsLabel>{{ header.name }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  <span class="inbound-detail__value inbound-detail__value--mono">{{ header.value }}</span>
                </XhDescriptionsValue>
              </XhDescriptionsItem>
            </XhDescriptionsRoot>
          </section>

          <section class="inbound-detail__section" :aria-label="t('openplatform.inbound_webhooks.body')">
            <XhSeparator>{{ detail.bodyBase64 ? t('openplatform.inbound_webhooks.body_base64') : t('openplatform.inbound_webhooks.body') }}</XhSeparator>
            <XJsonBlock :raw="detail.body" :default-expanded-depth="2" max-height="28rem" />
          </section>
        </div>
      </div>
    </XhDrawerContent>
  </XhDrawerRoot>
</template>

<style scoped>
.inbound-detail {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
}

.inbound-detail__header {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--xh-space-2);
}

.inbound-detail__title {
  font-size: var(--xh-text-heading-3-size);
  font-weight: var(--xh-text-heading-3-weight);
  word-break: break-all;
}

.inbound-detail__section {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
}

.inbound-detail__value {
  white-space: pre-wrap;
  word-break: break-word;
}

.inbound-detail__value--mono {
  font-family: var(--xh-font-family-mono);
  word-break: break-all;
}
</style>
