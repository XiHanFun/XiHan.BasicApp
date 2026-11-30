<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!-- 示例插件的审批单据组件：折扣申请。审批详情传入单据 ID、单据数据（插件 crm-discounts.approval-data 的应答）、查看方式与当前节点 -->
<script setup lang="ts">
import { usePlugin } from '@xihan-basicapp/plugin-runtime'

interface Discount {
  id: string
  customer: string
  percent: number
  status: string
}

defineProps<{
  businessId: string
  data: Discount
  mode: 'approve' | 'view'
  nodeId: string | null
}>()

const plugin = usePlugin()
</script>

<template>
  <XhDescriptionsRoot :columns="2" variant="outline" size="sm" :aria-label="plugin.t('discounts.form_title')">
    <XhDescriptionsItem>
      <XhDescriptionsLabel>{{ plugin.t('discounts.customer') }}</XhDescriptionsLabel>
      <XhDescriptionsValue>{{ data.customer }}</XhDescriptionsValue>
    </XhDescriptionsItem>
    <XhDescriptionsItem>
      <XhDescriptionsLabel>{{ plugin.t('discounts.percent') }}</XhDescriptionsLabel>
      <XhDescriptionsValue>{{ data.percent }}%</XhDescriptionsValue>
    </XhDescriptionsItem>
  </XhDescriptionsRoot>
</template>
