<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { DataScopeDimension, DimensionOption, DimensionValues } from '../data-scope-dimensions'
import { XhFieldControl, XhFieldRoot } from '@xihan-ui/vue'
import { useI18n } from 'vue-i18n'
import { XCombobox, XFieldLabel } from '~/components'

/**
 * 数据范围的业务维度字段：角色数据范围抽屉里接在部门范围下面，每个登记了的维度一个远程搜索的多选
 *
 * 取值与候选都由 useDataScopeDimensions 管，这里只交出改动与搜索关键字；没有登记维度时整块不出，某个维度不选即不受限
 */
defineOptions({ name: 'DataScopeDimensionFields' })

defineProps<{
  dimensions: readonly DataScopeDimension[]
  values: DimensionValues
  options: Record<string, DimensionOption[]>
  readonly?: boolean
}>()

const emit = defineEmits<{
  update: [dimension: string, keys: string[]]
  search: [dimension: string, keyword: string]
}>()

const { t } = useI18n()

/** 选择控件交来的可能是数组、单个值或空，统一成字符串数组再交出去 */
function onUpdate(dimension: string, value: Array<number | string> | number | string | null) {
  const keys = Array.isArray(value)
    ? value.map(String)
    : value == null
      ? []
      : [
          String(value),
        ]
  emit('update', dimension, keys)
}
</script>

<template>
  <section v-if="dimensions.length > 0" class="scope-dimensions" data-testid="data-scope-dimensions">
    <h3 class="scope-dimensions__title">
      {{ t('access.roles.scope_dimensions.title') }}
    </h3>
    <XhFieldRoot v-for="dimension in dimensions" :key="dimension.code">
      <XFieldLabel :help="t('access.roles.scope_dimensions.help')">
        {{ dimension.label }}
      </XFieldLabel>
      <XhFieldControl>
        <XCombobox
          :value="values[dimension.code] ?? []"
          :options="options[dimension.code] ?? []"
          :name="`dimension-${dimension.code}`"
          :placeholder="t('access.roles.scope_dimensions.placeholder')"
          :read-only="readonly"
          multiple
          remote
          clearable
          @update:value="value => onUpdate(dimension.code, value)"
          @search="keyword => emit('search', dimension.code, keyword)"
        />
      </XhFieldControl>
    </XhFieldRoot>
  </section>
</template>

<style scoped>
.scope-dimensions {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
  margin-block-start: var(--xh-space-4);
  padding-block-start: var(--xh-space-4);
  border-block-start: 1px solid var(--xh-border-default);
}

.scope-dimensions__title {
  margin: 0;
  font-size: var(--xh-text-body-size);
  font-weight: var(--xh-font-weight-medium);
}
</style>
