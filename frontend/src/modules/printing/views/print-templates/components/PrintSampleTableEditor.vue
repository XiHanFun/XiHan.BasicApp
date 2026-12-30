<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { PrintSampleFormField, PrintTableColumn } from '~/printing'
import { XhButton, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle } from '@xihan-ui/vue'
import { computed, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XIconButton } from '~/components'
import { Icon } from '~/iconify'
import {
  clonePrintSampleRecord,
  getPrintSampleValue,
  setPrintSampleValue,
} from '~/printing'
import ValueEditor from './PrintSampleValueEditor.vue'

/**
 * 模拟打印明细表编辑器：按数据源的列定义编辑一张明细表的各行
 *
 * 用在模拟打印数据弹窗的明细表字段里；行带内部 UUID 只为渲染稳定，交出的明细不含它
 */
defineOptions({ name: 'PrintSampleTableEditor' })

const props = defineProps<{
  field: PrintSampleFormField
  value: unknown
}>()

const emit = defineEmits<{
  'update:value': [value: Record<string, unknown>[]]
}>()

interface EditableTableRow {
  /** 仅用于 Vue 渲染稳定性的内存标识，不写入 data */
  id: string
  data: Record<string, unknown>
}

const { t } = useI18n()
const rows = shallowRef<EditableTableRow[]>([])
/** 刚交出去的那份明细，父级原样传回来时据此认出 */
let lastEmittedValue: Record<string, unknown>[] | null = null
const columns = computed(() => props.field.columns ?? [])

watch(
  () => props.value,
  (value) => {
    // 自己交出去又传回来的不重建各行，否则行标识全换，正在填的输入框会被重建
    if (value === lastEmittedValue) {
      lastEmittedValue = null
      return
    }
    rows.value = Array.isArray(value)
      ? value.filter(isRecord).map(data => ({
          id: crypto.randomUUID(),
          data: clonePlainRecord(data),
        }))
      : []
  },
  { immediate: true },
)

/**
 * 把列元数据转换为通用单值编辑器字段
 * @param column 明细列定义
 * @returns 不可变的表单字段视图
 */
function toColumnFormField(column: PrintTableColumn): PrintSampleFormField {
  return {
    key: column.field,
    label: column.title,
    kind: 'text',
    inputType: column.inputType,
    placeholder: column.placeholder,
    registered: true,
  }
}

/**
 * 更新一个单元格并发布不含内部 UUID 的新数组
 * @param rowIndex 行索引
 * @param column 列定义
 * @param value 新单元格值
 * @returns 无返回值
 */
function updateCell(rowIndex: number, column: PrintTableColumn, value: unknown): void {
  const target = rows.value[rowIndex]
  if (!target)
    return
  // 在副本上改，再整行换掉：行列表是浅响应，原地改页面不会更新
  const nextData = clonePrintSampleRecord(target.data)
  setPrintSampleValue(nextData, column.field, value)
  rows.value = rows.value.map((row, index) => index === rowIndex
    ? { ...row, data: nextData }
    : row)
  publishRows()
}

/** 新增一条按列类型初始化的空白明细 */
function addRow(): void {
  const data: Record<string, unknown> = {}
  for (const column of columns.value) {
    // 空白值按列类型定：布尔取 false，数字是没填，其余空串
    const value = column.inputType === 'boolean'
      ? false
      : column.inputType === 'number'
        ? null
        : ''
    setPrintSampleValue(data, column.field, value)
  }
  rows.value = [
    ...rows.value,
    {
      id: crypto.randomUUID(),
      data,
    },
  ]
  publishRows()
}

/** 复制指定明细并生成新的稳定标识，避免两行共享嵌套对象 */
function duplicateRow(rowIndex: number): void {
  const source = rows.value[rowIndex]
  if (!source)
    return
  const duplicate = {
    id: crypto.randomUUID(),
    data: clonePrintSampleRecord(source.data),
  }
  // 副本插在原行后面
  rows.value = [
    ...rows.value.slice(0, rowIndex + 1),
    duplicate,
    ...rows.value.slice(rowIndex + 1),
  ]
  publishRows()
}

/** 删除指定明细；明细允许为空，以支持无明细打印场景 */
function removeRow(rowIndex: number): void {
  rows.value = rows.value.filter((_, index) => index !== rowIndex)
  publishRows()
}

/** 发布纯数据数组，并记录引用以避免父组件回写触发无意义的 UUID 重建 */
function publishRows(): void {
  lastEmittedValue = rows.value.map(row => clonePrintSampleRecord(row.data))
  emit('update:value', lastEmittedValue)
}

/** 克隆可能来自 Vue 响应式对象的表格行；只接受打印所需的 JSON 风格值 */
function clonePlainRecord(record: Record<string, unknown>): Record<string, unknown> {
  const plain = { ...record }
  return clonePrintSampleRecord(plain)
}

/** 判断明细行是否为普通对象 */
function isRecord(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
}
</script>

<template>
  <section class="sample-table-editor">
    <div class="sample-table-toolbar">
      <span>{{ t('printing.print_templates.sample_table_rows', { count: rows.length }) }}</span>
      <XhButton size="sm" tone="brand" variant="subtle" @click="addRow">
        <span><Icon icon="tabler:plus" /></span>
        {{ t('printing.print_templates.sample_add_row') }}
      </XhButton>
    </div>

    <div v-if="rows.length" class="sample-table-scroll">
      <table>
        <thead>
          <tr>
            <th v-for="column in columns" :key="column.field">
              {{ column.title }}
            </th>
            <th class="sample-row-actions-heading">
              {{ t('printing.print_templates.sample_row_actions') }}
            </th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="(row, rowIndex) in rows" :key="row.id">
            <td v-for="column in columns" :key="column.field">
              <ValueEditor
                :field="toColumnFormField(column)"
                :value="getPrintSampleValue(row.data, column.field)"
                @update:value="updateCell(rowIndex, column, $event)"
              />
            </td>
            <td class="sample-row-actions">
              <XIconButton icon="lucide:copy" :label="t('printing.print_templates.sample_duplicate_row')" @click="duplicateRow(rowIndex)" />
              <XIconButton icon="lucide:trash-2" tone="danger" :label="t('printing.print_templates.sample_delete_row')" @click="removeRow(rowIndex)" />
            </td>
          </tr>
        </tbody>
      </table>
    </div>
    <XhEmptyStateRoot v-else size="sm">
      <XhEmptyStateIndicator>
        <Icon icon="lucide:inbox" width="28" height="28" />
      </XhEmptyStateIndicator>
      <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
      <XhEmptyStateDescription>{{ t('printing.print_templates.sample_table_empty') }}</XhEmptyStateDescription>
    </XhEmptyStateRoot>
  </section>
</template>

<style scoped>
.sample-table-editor {
  padding: var(--xh-space-3);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-control);
  background: var(--xh-bg-subtle);
}

.sample-table-toolbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--xh-space-3);
  margin-bottom: 10px;
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-xs);
}

.sample-table-scroll {
  overflow-x: auto;
}

table {
  width: 100%;
  min-width: 620px;
  border-collapse: collapse;
}

th,
td {
  min-width: 150px;
  padding: var(--xh-space-1_5);
  border: 1px solid var(--xh-border-subtle);
  text-align: left;
  vertical-align: middle;
}

/* 表头比编辑区的淡底再深一档，两态下都与数据行分得开 */
th {
  background: var(--xh-bg-subtle-active);
  color: var(--xh-fg-default);
  font-size: var(--xh-font-size-xs);
  font-weight: var(--xh-font-weight-semibold);
}

.sample-row-actions-heading,
.sample-row-actions {
  width: 80px;
  min-width: 80px;
  text-align: center;
  white-space: nowrap;
}
</style>
