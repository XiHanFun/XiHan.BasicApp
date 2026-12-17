<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts" generic="TRow extends object">
import type { SchemaColumn } from './types'
import type { TableTotalsPlacement } from './useTableSettings'
import { XhButton, XhPopoverContent, XhPopoverPositioner, XhPopoverRoot, XhPopoverTitle, XhPopoverTrigger } from '@xihan-ui/vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'
import { VNodeRender } from '../common/VNodeRender'

/**
 * 列表的合计：分页栏里的一颗按钮
 *
 * 浮出时一项一行、一组合计一列，列再多也不用横向滚动；固定在底部时按钮只管合计行的收放，行由表格面板画
 */
defineOptions({ name: 'SchemaTotals' })

defineProps<{
  /** 合计里的列 */
  columns: SchemaColumn<TRow>[]
  /** 合计，每项一组（如一个币种） */
  totals: ReadonlyArray<Partial<TRow>>
  /** 合计放在哪 */
  placement: TableTotalsPlacement
}>()

/** 固定在底部的合计行是否露出 */
const shown = defineModel<boolean>('shown', { default: true })

const { t } = useI18n()
</script>

<template>
  <XhButton
    v-if="placement === 'footer'"
    class="schema-totals"
    variant="outline"
    size="sm"
    data-guide="schema.totals"
    :aria-pressed="shown ? 'true' : 'false'"
    @click="shown = !shown"
  >
    <Icon icon="lucide:sigma" />
    {{ t('component.schema_table.totals') }}
  </XhButton>
  <XhPopoverRoot v-else placement="top-start">
    <XhPopoverTrigger as-child>
      <XhButton class="schema-totals" variant="outline" size="sm" data-guide="schema.totals">
        <Icon icon="lucide:sigma" />
        {{ t('component.schema_table.totals') }}
      </XhButton>
    </XhPopoverTrigger>
    <XhPopoverPositioner>
      <XhPopoverContent class="schema-totals__panel">
        <XhPopoverTitle class="text-base font-semibold text-foreground">
          {{ t('component.schema_table.totals') }}
        </XhPopoverTitle>
        <table class="xh-detail-table schema-totals__table">
          <tbody>
            <tr v-for="column in columns" :key="column.key">
              <th scope="row">
                {{ column.title }}
              </th>
              <td v-for="(row, index) in totals" :key="index">
                <VNodeRender :content="column.render(row as TRow, index)" />
              </td>
            </tr>
          </tbody>
        </table>
      </XhPopoverContent>
    </XhPopoverPositioner>
  </XhPopoverRoot>
</template>

<style scoped>
/* 虚线边：这是看附加信息的入口，不是对列表做操作 */
.schema-totals {
  flex: none;
  border-style: dashed;
}

/* 宽随币种一类的组数走，高放宽到十几项不用滚动；窗口矮时由浮层再收 */
.schema-totals__panel {
  --xh-popover-max-h: 48rem;
  --xh-popover-max-w: 40rem;
}

.schema-totals__table th {
  white-space: nowrap;
}

.schema-totals__table td {
  font-variant-numeric: tabular-nums;
  text-align: end;
  white-space: nowrap;
}
</style>
