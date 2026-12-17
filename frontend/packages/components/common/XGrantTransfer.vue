<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts" generic="T extends GrantTransferItem">
import type { GrantTransferGroup, GrantTransferItem, GrantTransferSide } from './grant-transfer'
import {
  XhTransferEmpty,
  XhTransferGroup,
  XhTransferGroupLabel,
  XhTransferGroupSelectAllTrigger,
  XhTransferItem,
  XhTransferItemCheckbox,
  XhTransferItemDescription,
  XhTransferItemSuffix,
  XhTransferItemText,
  XhTransferList,
  XhTransferLoading,
  XhTransferPanelCount,
  XhTransferPanelHeader,
  XhTransferPanelTitle,
  XhTransferRoot,
  XhTransferSearch,
  XhTransferSourcePanel,
  XhTransferTargetPanel,
  XhTransferToSourceTrigger,
  XhTransferToTargetTrigger,
} from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'

/**
 * 授权穿梭框：二元授予（有 / 无）的授权分配用它，左边可授、右边已授
 *
 * 比单栏勾选列表强的地方在右边那一栏——「已授予」是审计时要成列读的一份清单，
 * 勾选列表里得自己把勾上的挑出来
 *
 * 只表达「在左还是在右」一个维度。三态（允许 / 拒绝 / 未设置）拆成两个穿梭框各管一态，
 * 不要往行尾塞可点的控件：条目本身是 option、整行点击即勾选，行尾一格只放徽标与计数
 */
defineOptions({ name: 'XGrantTransfer' })

const props = withDefaults(defineProps<{
  /** 可授予的全集 */
  items: T[]
  /** 已授予的主键；两侧的归属由它决定 */
  value: T['basicId'][]
  /** 分段（顺序由全集决定、两侧共用）；有名的段出段标题，点它整段勾选；不分段时传一个无名段 */
  groups: GrantTransferGroup<T>[]
  /** 条目主文本 */
  getLabel: (item: T) => string
  /** 条目第 2 行（编码等）；同时并入检索取字 */
  getDescription?: (item: T) => string | null | undefined
  loading?: boolean
  disabled?: boolean
  sourceTitle: string
  targetTitle: string
  searchPlaceholder: string
}>(), {
  getDescription: undefined,
  loading: false,
  disabled: false,
})

const emit = defineEmits<{ 'update:value': [value: T['basicId'][]] }>()

defineSlots<{
  /** 行尾一格：只放徽标、计数这类非交互内容 */
  suffix?: (props: { item: T, side: GrantTransferSide }) => unknown
}>()

const { t } = useI18n()

/**
 * 中间两颗箭头钮只有图标，读屏名是它们唯一的说明。带上目标栏的标题：
 * 同一页两个穿梭框（直授的允许 / 拒绝）靠它区分，窄屏改上下排后也不会说反方向
 */
const translations = computed(() => ({
  toTarget: t('component.grant_transfer.to_target', { title: props.targetTitle }),
  toSource: t('component.grant_transfer.to_source', { title: props.sourceTitle }),
}))

/**
 * 穿梭框的值域是字符串，条目主键未必是串（T['basicId']）
 * 这里按字符串出入、回写时查回条目原本的主键，不把主键的类型悄悄换掉
 */
const itemByKey = computed(() => {
  const map = new Map<string, T>()
  for (const item of props.items) {
    map.set(String(item.basicId), item)
  }
  return map
})

/** 条目所在的段：段全选按条目的 group 认组员 */
const groupKeyByKey = computed(() => {
  const map = new Map<string, string>()
  for (const group of props.groups) {
    for (const item of group.items) {
      map.set(String(item.basicId), group.key)
    }
  }
  return map
})

/** label 同时是搜索取字来源：主文本与第 2 行都拼进去，按名或按码都搜得到 */
const collection = computed(() =>
  props.items.map(item => ({
    value: String(item.basicId),
    label: [
      props.getLabel(item),
      props.getDescription?.(item),
    ].filter(Boolean).join(' '),
    group: groupKeyByKey.value.get(String(item.basicId)),
  })),
)

const selectedKeys = computed({
  get: () => props.value.map(String),
  set: (next: string[]) => emit('update:value', next.flatMap((key) => {
    const item = itemByKey.value.get(key)
    return item
      ? [item.basicId]
      : []
  })),
})

/** 面板插槽给出本侧当前可见的条目，条目自己带着所在的段 */
function inGroup(visible: readonly { value: string, group?: string }[], groupKey: string): string[] {
  return visible.filter(item => item.group === groupKey).map(item => item.value)
}

const sides: { side: GrantTransferSide, panel: typeof XhTransferSourcePanel }[] = [
  { side: 'source', panel: XhTransferSourcePanel },
  { side: 'target', panel: XhTransferTargetPanel },
]
</script>

<template>
  <XhTransferRoot
    v-model:value="selectedKeys"
    class="x-grant-transfer"
    :collection="collection"
    :loading="loading"
    :disabled="disabled"
    :translations="translations"
    searchable
  >
    <template v-for="{ side, panel } in sides" :key="side">
      <component :is="panel" v-slot="{ items: visible, query }">
        <XhTransferPanelHeader>
          <XhTransferPanelTitle>{{ side === 'source' ? sourceTitle : targetTitle }}</XhTransferPanelTitle>
          <XhTransferPanelCount />
        </XhTransferPanelHeader>
        <XhTransferSearch :placeholder="searchPlaceholder" />
        <XhTransferList>
          <template v-for="group in groups" :key="group.key">
            <XhTransferGroup v-if="inGroup(visible, group.key).length > 0" :value="group.key">
              <!-- 段标题行就是段全选格：方框与段名、资源码合成一个命中区，只勾本侧这一段 -->
              <XhTransferGroupSelectAllTrigger v-if="group.name">
                <XhTransferGroupLabel>{{ group.name }}</XhTransferGroupLabel>
                <span v-if="group.description" class="x-grant-transfer__group-code">{{ group.description }}</span>
              </XhTransferGroupSelectAllTrigger>
              <XhTransferItem v-for="key in inGroup(visible, group.key)" :key="key" :value="key">
                <XhTransferItemCheckbox />
                <XhTransferItemText>{{ getLabel(itemByKey.get(key)!) }}</XhTransferItemText>
                <XhTransferItemDescription v-if="getDescription?.(itemByKey.get(key)!)">
                  {{ getDescription(itemByKey.get(key)!) }}
                </XhTransferItemDescription>
                <XhTransferItemSuffix v-if="$slots.suffix">
                  <slot name="suffix" :item="itemByKey.get(key)!" :side="side" />
                </XhTransferItemSuffix>
              </XhTransferItem>
            </XhTransferGroup>
          </template>
        </XhTransferList>
        <!-- 穿梭框不自动铺结构，在途与空态得自己摆，否则加载中与无条目时两栏都是一片空白；何时露面由组件库收放 -->
        <XhTransferLoading>{{ t('common.loading') }}</XhTransferLoading>
        <XhTransferEmpty>{{ query.trim() === '' ? t('common.no_data') : t('common.no_result') }}</XhTransferEmpty>
      </component>
      <template v-if="side === 'source'">
        <XhTransferToTargetTrigger />
        <XhTransferToSourceTrigger />
      </template>
    </template>
  </XhTransferRoot>
</template>

<style scoped>
/*
 * 穿梭框自身的高度由内容撑出（缺省约 256px）。放进抽屉这种 flex 列里时让它吃满剩余高度，
 * 否则两栏只剩五六行、底下一大片空白，「已授予」那栏也就失去了成列审阅的意义
 * 不在 flex 容器里时这条不起作用，仍按内容高
 */
.x-grant-transfer {
  flex: 1;
  min-block-size: 0;
}

/* 段名后跟次要的资源码：段全选格给段名的是中等字重，资源码退回常规字重 */
.x-grant-transfer__group-code {
  overflow: hidden;
  min-inline-size: 0;
  color: var(--xh-fg-subtle);
  font-size: var(--xh-text-caption-size);
  font-weight: var(--xh-font-weight-regular);
  text-overflow: ellipsis;
  white-space: nowrap;
}
</style>
