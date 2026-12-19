<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ColumnSetting, TableAlign, TableDensity, TableMobileLayout, TableStyle, TableTotalsPlacement } from './useTableSettings'
import { XhButton, XhCheckbox, XhPopoverContent, XhPopoverPositioner, XhPopoverRoot, XhPopoverTitle, XhPopoverTrigger, XhSeparator, XhSortableItem, XhSortableItemDragTrigger, XhSortableLiveRegion, XhSortableRoot, XhToggleGroupItem, XhToggleGroupRoot } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useIsMobile } from '~/composables'
import { Icon } from '~/iconify'
import { useAppStore } from '~/stores'
import SyncStatusBadge from '../common/SyncStatusBadge.vue'
import XNumberInput from '../common/XNumberInput.vue'

/**
 * 表格设置：列的显隐、固定与顺序，以及密度、风格、对齐与手机上的排法
 */
defineOptions({ name: 'SchemaTableSettings' })

const props = defineProps<{
  /** 列设置（来自 useTableSettings.columns） */
  columns: ColumnSetting[]
  /** 当前密度 */
  density: TableDensity
  /** 表格风格 */
  tableStyle: TableStyle
  /** 表格对齐 */
  align: TableAlign
  /** 是否允许多选 */
  selectable: boolean
  /** 是否显示序号列 */
  showIndex: boolean
  /** 合计的位置；列表没有合计时不给，也就不出这一项 */
  totalsPlacement?: TableTotalsPlacement
  /** 手机上怎么排：卡片或表格 */
  mobileLayout: TableMobileLayout
}>()

const emit = defineEmits<{
  toggleVisible: [key: string, value: boolean]
  setFixed: [key: string, fixed: 'left' | 'right' | undefined]
  setWidth: [key: string, width: number | undefined]
  move: [fromIndex: number, toIndex: number]
  setDensity: [value: TableDensity]
  setStyle: [key: keyof TableStyle, value: boolean]
  setAlign: [value: TableAlign]
  setSelectable: [value: boolean]
  setShowIndex: [value: boolean]
  setTotalsPlacement: [value: TableTotalsPlacement]
  setMobileLayout: [value: TableMobileLayout]
  cycleSort: [key: string]
  reset: []
  save: []
}>()

const { t } = useI18n()
const appStore = useAppStore()
const { isMobile } = useIsMobile()

const densityOptions = computed<Array<{ label: string, value: TableDensity }>>(() => [
  {
    label: t('component.schema_table_settings.density_small'),
    value: 'sm',
  },
  {
    label: t('component.schema_table_settings.density_medium'),
    value: 'md',
  },
  {
    label: t('component.schema_table_settings.density_large'),
    value: 'lg',
  },
])

const alignOptions = computed<Array<{ label: string, value: TableAlign }>>(() => [
  {
    label: t('component.schema_table_settings.align_left'),
    value: 'left',
  },
  {
    label: t('component.schema_table_settings.align_center'),
    value: 'center',
  },
  {
    label: t('component.schema_table_settings.align_right'),
    value: 'right',
  },
])

const totalsOptions = computed<Array<{ label: string, value: TableTotalsPlacement }>>(() => [
  {
    label: t('component.schema_table_settings.totals_footer'),
    value: 'footer',
  },
  {
    label: t('component.schema_table_settings.totals_popover'),
    value: 'popover',
  },
])

const mobileLayoutOptions = computed<Array<{ label: string, value: TableMobileLayout }>>(() => [
  {
    label: t('component.schema_table_settings.mobile_layout_cards'),
    value: 'cards',
  },
  {
    label: t('component.schema_table_settings.mobile_layout_table'),
    value: 'table',
  },
])

const styleOptions = computed<Array<{ label: string, key: keyof TableStyle }>>(() => [
  {
    label: t('component.schema_table_settings.striped'),
    key: 'striped',
  },
  {
    label: t('component.schema_table_settings.bordered'),
    key: 'bordered',
  },
  {
    label: t('component.schema_table_settings.split'),
    key: 'split',
  },
])

/** 风格是一组可同时开的开关：选中集合即开着的那几项 */
const styleValue = computed(() => styleOptions.value
  .filter(opt => props.tableStyle[opt.key])
  .map(opt => opt.key))

/** 换密度 */
function onDensityChange(value: string | string[] | null) {
  // 密度单选且不许清空，这里只会收到一个值
  if (typeof value === 'string')
    emit('setDensity', value as TableDensity)
}

/** 换对齐方式 */
function onAlignChange(value: string | string[] | null) {
  // 对齐单选且不许清空，这里只会收到一个值
  if (typeof value === 'string')
    emit('setAlign', value as TableAlign)
}

/** 换合计的位置 */
function onTotalsChange(value: string | string[] | null) {
  // 位置单选且不许清空，这里只会收到一个值
  if (typeof value === 'string')
    emit('setTotalsPlacement', value as TableTotalsPlacement)
}

/** 换手机上的排法 */
function onMobileLayoutChange(value: string | string[] | null) {
  // 单选且不许清空，这里只会收到一个值
  if (typeof value === 'string')
    emit('setMobileLayout', value as TableMobileLayout)
}

/** 风格是一组开关，收到的是开着的全部：逐项比对，只报变了的 */
function onStyleChange(value: string | string[] | null) {
  const next = new Set(Array.isArray(value)
    ? value
    : value == null
      ? []
      : [value])
  for (const opt of styleOptions.value) {
    const shown = next.has(opt.key)
    if (shown !== props.tableStyle[opt.key])
      emit('setStyle', opt.key, shown)
  }
}

/** 功能两项也是开关：多选列 / 序号列 */
const FEATURE_SELECTABLE = 'selectable'
const FEATURE_INDEX = 'index'
const featureValue = computed(() => [
  ...(props.selectable
    ? [FEATURE_SELECTABLE]
    : []),
  ...(props.showIndex
    ? [FEATURE_INDEX]
    : []),
])

/** 功能两项同样收到开着的全部，只报变了的那项 */
function onFeatureChange(value: string | string[] | null) {
  const next = new Set(Array.isArray(value)
    ? value
    : value == null
      ? []
      : [value])
  if (next.has(FEATURE_SELECTABLE) !== props.selectable)
    emit('setSelectable', next.has(FEATURE_SELECTABLE))
  if (next.has(FEATURE_INDEX) !== props.showIndex)
    emit('setShowIndex', next.has(FEATURE_INDEX))
}

/** 排序态的图标，与「固定」同款单图标循环切换 */
function sortIcon(sort?: 'asc' | 'desc'): string {
  if (sort === 'asc') {
    return 'lucide:arrow-up-narrow-wide'
  }
  if (sort === 'desc') {
    return 'lucide:arrow-down-wide-narrow'
  }
  return 'lucide:arrow-up-down'
}

/** 排序态的说明文字 */
function sortLabel(sort?: 'asc' | 'desc'): string {
  if (sort === 'asc') {
    return t('component.schema_table_settings.sort_asc')
  }
  if (sort === 'desc') {
    return t('component.schema_table_settings.sort_desc')
  }
  return t('component.schema_table_settings.sort_none')
}

/** 固定循环切换：无 → 左 → 右 → 无 */
function nextFixed(current?: 'left' | 'right'): 'left' | 'right' | undefined {
  if (current === undefined) {
    return 'left'
  }
  if (current === 'left') {
    return 'right'
  }
  return undefined
}

/** 固定图标（单图标循环，与排序同款；方向用「钉到左/右边」隐喻，无文字） */
function fixedIcon(fixed?: 'left' | 'right'): string {
  if (fixed === 'left') {
    return 'lucide:arrow-left-to-line'
  }
  if (fixed === 'right') {
    return 'lucide:arrow-right-to-line'
  }
  return 'lucide:pin'
}

/** 固定态的说明文字 */
function fixedLabel(fixed?: 'left' | 'right'): string {
  if (fixed === 'left') {
    return t('component.schema_table_settings.fixed_left')
  }
  if (fixed === 'right') {
    return t('component.schema_table_settings.fixed_right')
  }
  return t('component.schema_table_settings.fixed_none')
}

// ── 拖拽排序（仅手柄可拖） ──────────────────────────────────────
function onSort(details: { from: number, to: number }) {
  emit('move', details.from, details.to)
}
</script>

<template>
  <XhPopoverRoot placement="bottom-end">
    <!-- 浮层触发器合到组件库的纯图标按钮上，与同排的 XIconButton 同为 sm 档、同高 -->
    <XhPopoverTrigger as-child>
      <XhButton
        class="x-icon-btn"
        variant="ghost"
        size="sm"
        icon-only
        data-guide="schema.table-settings"
        :aria-label="t('component.schema_table_settings.title')"
      >
        <Icon icon="lucide:settings-2" />
      </XhButton>
    </XhPopoverTrigger>
    <XhPopoverPositioner>
      <XhPopoverContent class="xh-set-panel">
        <div class="xh-set-body flex flex-col gap-2">
          <div class="flex items-center justify-between">
            <div class="flex items-center gap-2">
              <!-- 标题部件给浮层起名（content 的 aria-labelledby 指向它） -->
              <XhPopoverTitle class="text-base font-semibold text-foreground">
                {{ t('component.schema_table_settings.title') }}
              </XhPopoverTitle>
              <SyncStatusBadge :synced="appStore.tableSyncEnabled" />
            </div>
            <div class="flex gap-2">
              <XhButton size="sm" variant="outline" @click="emit('reset')">
                {{ t('component.schema_table_settings.reset') }}
              </XhButton>
              <XhButton size="sm" variant="solid" @click="emit('save')">
                {{ t('component.schema_table_settings.save') }}
              </XhButton>
            </div>
          </div>

          <XhSeparator class="my-1" />

          <!-- 手机上排成卡片还是表格：只在手机上出，单选、不许清空 -->
          <div v-if="isMobile" class="flex gap-2 items-center justify-between">
            <span class="text-xs text-foreground/60">{{ t('component.schema_table_settings.mobile_layout_label') }}</span>
            <XhToggleGroupRoot
              size="sm"
              :value="mobileLayout"
              :allow-empty="false"
              :aria-label="t('component.schema_table_settings.mobile_layout_label')"
              @update:value="onMobileLayoutChange"
            >
              <XhToggleGroupItem v-for="opt in mobileLayoutOptions" :key="opt.value" :value="opt.value">
                {{ opt.label }}
              </XhToggleGroupItem>
            </XhToggleGroupRoot>
          </div>

          <!-- 密度：三档单选、不许清空 -->
          <div class="flex gap-2 items-center justify-between">
            <span class="text-xs text-foreground/60">{{ t('component.schema_table_settings.density_label') }}</span>
            <XhToggleGroupRoot
              size="sm"
              :value="density"
              :allow-empty="false"
              :aria-label="t('component.schema_table_settings.density_label')"
              @update:value="onDensityChange"
            >
              <XhToggleGroupItem v-for="opt in densityOptions" :key="opt.value" :value="opt.value">
                {{ opt.label }}
              </XhToggleGroupItem>
            </XhToggleGroupRoot>
          </div>

          <!-- 表格风格：三个可同时开的开关 -->
          <div class="flex gap-2 items-center justify-between">
            <span class="text-xs text-foreground/60">{{ t('component.schema_table_settings.style_label') }}</span>
            <XhToggleGroupRoot
              size="sm"
              multiple
              :value="styleValue"
              :aria-label="t('component.schema_table_settings.style_label')"
              @update:value="onStyleChange"
            >
              <XhToggleGroupItem v-for="opt in styleOptions" :key="opt.key" :value="opt.key">
                {{ opt.label }}
              </XhToggleGroupItem>
            </XhToggleGroupRoot>
          </div>

          <!-- 对齐：数据列一起换，三档单选、不许清空 -->
          <div class="flex gap-2 items-center justify-between">
            <span class="text-xs text-foreground/60">{{ t('component.schema_table_settings.align_label') }}</span>
            <XhToggleGroupRoot
              size="sm"
              :value="align"
              :allow-empty="false"
              :aria-label="t('component.schema_table_settings.align_label')"
              @update:value="onAlignChange"
            >
              <XhToggleGroupItem v-for="opt in alignOptions" :key="opt.value" :value="opt.value">
                {{ opt.label }}
              </XhToggleGroupItem>
            </XhToggleGroupRoot>
          </div>

          <!-- 功能：多选列 / 序号列两个开关 -->
          <div class="flex gap-2 items-center justify-between">
            <span class="text-xs text-foreground/60">{{ t('component.schema_table_settings.feature_label') }}</span>
            <XhToggleGroupRoot
              size="sm"
              multiple
              :value="featureValue"
              :aria-label="t('component.schema_table_settings.feature_label')"
              @update:value="onFeatureChange"
            >
              <XhToggleGroupItem :value="FEATURE_SELECTABLE">
                {{ t('component.schema_table_settings.multi_select') }}
              </XhToggleGroupItem>
              <XhToggleGroupItem :value="FEATURE_INDEX">
                {{ t('component.schema_table_settings.index') }}
              </XhToggleGroupItem>
            </XhToggleGroupRoot>
          </div>

          <!-- 合计：浮出或固定在底部，单选、不许清空；列表没有合计时不出 -->
          <div v-if="totalsPlacement" class="flex gap-2 items-center justify-between">
            <span class="text-xs text-foreground/60">{{ t('component.schema_table.totals') }}</span>
            <XhToggleGroupRoot
              size="sm"
              :value="totalsPlacement"
              :allow-empty="false"
              :aria-label="t('component.schema_table.totals')"
              @update:value="onTotalsChange"
            >
              <XhToggleGroupItem v-for="opt in totalsOptions" :key="opt.value" :value="opt.value">
                {{ opt.label }}
              </XhToggleGroupItem>
            </XhToggleGroupRoot>
          </div>

          <XhSeparator class="my-1" />

          <!-- 表头 -->
          <div class="xh-set-head flex gap-2 items-center">
            <span class="xh-set-head__handle" />
            <span class="flex-1">{{ t('component.schema_table_settings.column_name') }}</span>
            <span class="xh-set-head__width">{{ t('component.schema_table_settings.column_width') }}</span>
            <span class="xh-set-head__col">{{ t('component.schema_table_settings.sort') }}</span>
            <span class="xh-set-head__col">{{ t('component.schema_table_settings.fixed') }}</span>
          </div>

          <XhSortableRoot
            :ids="columns.map(x => x.key)"
            class="xh-set-list flex flex-col overflow-auto"
            style="--xh-sortable-gap: 0"
            @sort="onSort"
          >
            <XhSortableItem
              v-for="col in columns"
              :key="col.key"
              :item-id="col.key"
              class="xh-set-row flex gap-2 items-center"
            >
              <XhSortableItemDragTrigger
                :item-id="col.key"
                class="xh-set-drag-handle flex items-center text-foreground/40"
                :title="t('component.schema_table_settings.drag_sort')"
              >
                <Icon icon="lucide:grip-vertical" />
              </XhSortableItemDragTrigger>
              <!-- 勾选框只有框本身，列名是并排的一段文字，点它也切换 -->
              <XhCheckbox
                :checked="col.visible"
                :aria-label="col.title"
                @update:checked="(value: boolean) => emit('toggleVisible', col.key, value)"
              />
              <span
                class="xh-set-row__name flex-1 min-w-0"
                :title="col.title"
                @click="emit('toggleVisible', col.key, !col.visible)"
              >
                {{ col.title }}
              </span>
              <span class="xh-set-row__width">
                <XNumberInput
                  :value="col.width ?? null"
                  size="sm"
                  :show-button="false"
                  :min="60"
                  :max="800"
                  :placeholder="t('component.schema_table_settings.auto')"
                  :aria-label="`${col.title} · ${t('component.schema_table_settings.column_width')}`"
                  @update:value="(raw: string | number | (string | number)[] | null) => { const value = raw as number | null; emit('setWidth', col.key, value ?? undefined) }"
                />
              </span>
              <span class="xh-set-row__sort">
                <XhButton
                  v-if="col.sortable"
                  size="sm"
                  class="xh-set-chip"
                  variant="ghost"
                  icon-only
                  :tone="col.sort ? 'brand' : 'neutral'"
                  :aria-label="`${col.title} · ${t('component.schema_table_settings.sort')}: ${sortLabel(col.sort)}`"
                  :title="t('component.schema_table_settings.sort_tip', { label: sortLabel(col.sort) })"
                  @click="emit('cycleSort', col.key)"
                >
                  <Icon :icon="sortIcon(col.sort)" />
                </XhButton>
                <span v-else class="text-foreground/30">-</span>
              </span>
              <span class="xh-set-row__fixed">
                <XhButton
                  size="sm"
                  class="xh-set-chip"
                  variant="ghost"
                  icon-only
                  :tone="col.fixed ? 'brand' : 'neutral'"
                  :aria-label="`${col.title} · ${t('component.schema_table_settings.fixed')}: ${fixedLabel(col.fixed)}`"
                  :title="t('component.schema_table_settings.fixed_tip', { label: fixedLabel(col.fixed) })"
                  @click="emit('setFixed', col.key, nextFixed(col.fixed))"
                >
                  <Icon :icon="fixedIcon(col.fixed)" />
                </XhButton>
              </span>
            </XhSortableItem>
            <XhSortableLiveRegion />
          </XhSortableRoot>

          <XhSeparator class="my-1" />
          <span class="text-xs text-foreground/40">{{ t('component.schema_table_settings.hint') }}</span>
        </div>
      </XhPopoverContent>
    </XhPopoverPositioner>
  </XhPopoverRoot>
</template>

<style scoped>
/* 选项按钮比头部动作按钮低一档：组件库最小档是 sm(28px)，没有更小的一档 */
.xh-set-chip {
  --xh-button-h: 22px;
  --xh-button-px: 6px;
  --xh-button-font-size: 12px;
}

.xh-set-panel {
  /* 皮肤给浮层的宽高上限是 rem 值，本应用根字号 14px 会把它们压到 280px / 224px，
     不显式盖掉的话这个面板会被夹窄、列清单也露不出来 */
  inline-size: 340px;
  max-inline-size: 340px;
  --xh-popover-max-h: 560px;
}

/* 浮层给面板高度上限（窗口矮时再收）：列清单吃剩下的高度、自己滚动，标题、选项与底部说明始终露出 */
.xh-set-body {
  flex: 1 1 auto;
  min-block-size: 0;
}

.xh-set-list {
  flex: 1 1 auto;
  min-block-size: calc(var(--xh-control-h-sm) * 3);
}

/* 表头 */
.xh-set-head {
  padding: var(--xh-space-0_5) var(--xh-space-1_5) var(--xh-space-1_5);
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-subtle);
  border-bottom: 1px solid rgb(var(--primary) / 0.08);
}

.xh-set-head__handle {
  width: 14px;
  flex-shrink: 0;
}

.xh-set-head__width {
  width: 58px;
  text-align: center;
  flex-shrink: 0;
}

/* 排序/固定表头：文字单行不换行（兼容中英文 排序/固定 · Sort/Fixed），与行内单图标按钮对齐 */
.xh-set-head__col {
  width: 40px;
  text-align: center;
  white-space: nowrap;
  flex-shrink: 0;
}

/* 列宽输入：与表头「列宽」列等宽（收窄给列名让位，「自动」/三位数仍可容纳） */
.xh-set-row__width {
  width: 58px;
  flex-shrink: 0;
}

/* 输入控件自带一道 12rem 的固有最小宽，不收就会顶穿这个格子、
   盖住右侧的排序与固定两栏，并给列表挤出一条横向滚动条 */
.xh-set-row__width :deep([data-scope='number-field'][data-part='control']) {
  inline-size: 100%;
  min-inline-size: 0;
}

/* 排序列：单图标按钮，居中（与表头「排序」列等宽对齐） */
.xh-set-row__sort {
  width: 40px;
  display: flex;
  justify-content: center;
  flex-shrink: 0;
}

/* 固定列：单图标按钮，居中（与表头「固定」列等宽对齐） */
.xh-set-row__fixed {
  width: 40px;
  display: flex;
  justify-content: center;
  flex-shrink: 0;
}

/* 统一设置弹窗行样式（与搜索设置一致） */
.xh-set-row {
  padding: var(--xh-space-1) var(--xh-space-1_5);
  border-radius: var(--xh-shape-control);
  transition: background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

/* 列名钉死 14px，与搜索设置行标题字号一致；超长列名单行省略（不换行、不撑高），完整名见悬停 title
   选本组件自己的类名——复选框没写默认插槽时只渲染一颗裸 button，没有 text 那个部件 */
.xh-set-row__name {
  font-size: var(--xh-font-size-md);
  overflow: hidden;
  white-space: nowrap;
  text-overflow: ellipsis;
}

.xh-set-row:hover {
  background: color-mix(in srgb, var(--xh-fg-brand) 6%, transparent);
}

.xh-set-drag-handle:active {
  cursor: grabbing;
}

/* 拖拽中的行（sortable 在被拖那一项上写 data-dragging） */
.xh-set-row[data-dragging] {
  opacity: 0.5;
  background: rgb(var(--primary) / 0.08);
}
</style>
