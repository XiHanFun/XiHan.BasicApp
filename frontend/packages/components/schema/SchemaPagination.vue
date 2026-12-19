<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import {
  XhPaginationContent,
  XhPaginationEllipsisTrigger,
  XhPaginationItem,
  XhPaginationNextTrigger,
  XhPaginationPositioner,
  XhPaginationPrevTrigger,
  XhPaginationRoot,
  XhSelectRoot,
} from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'

/**
 * 列表页的分页底栏：条数、页码与每页数量
 */
defineOptions({ name: 'SchemaPagination' })

const props = withDefaults(defineProps<{
  /** 总条数 */
  total: number
  /** 当前页 */
  page: number
  /** 每页数量 */
  pageSize: number
  /** 每页可选数量；只有一个选项时不出条数选择器 */
  pageSizes?: number[]
  /** 紧凑档：窄屏用，少显几个页码且藏掉条数选择器 */
  compact?: boolean
}>(), {
  pageSizes: () => [10, 20, 50, 100],
  compact: false,
})

const emit = defineEmits<{
  'update:page': [value: number]
  'update:pageSize': [value: number]
}>()

const { t } = useI18n()

// 首尾各恒显 1 页，siblingCount 决定当前页两侧各显几页
const siblingCount = computed(() => (props.compact ? 1 : 2))

const sizeOptions = computed(() =>
  props.pageSizes.map(size => ({
    value: String(size),
    label: t('component.pagination.per_page', { size }),
  })),
)

const sizeValue = computed(() => [
  String(props.pageSize),
])

/** 换每页条数；选回当前这一档时不发 */
function onSizeChange(value: string[]): void {
  const next = Number(value[0])
  if (Number.isFinite(next) && next > 0 && next !== props.pageSize) {
    emit('update:pageSize', next)
  }
}
</script>

<template>
  <div class="schema-pagination">
    <!-- 省略位是可展开的按钮（aria-haspopup）：按序列里自带的 side 渲染，展开后被折叠的页码列在浮层里，
         浮层定位层与内容必须给，否则按钮宣称有弹出却什么也打不开 -->
    <XhPaginationRoot
      v-slot="{ pageItems }"
      :count="total"
      :page="page"
      :page-size="pageSize"
      :sibling-count="siblingCount"
      :size="compact ? 'sm' : 'md'"
      @update:page="(value: number) => emit('update:page', value)"
    >
      <XhPaginationPrevTrigger>
        <Icon icon="lucide:chevron-left" width="14" height="14" />
      </XhPaginationPrevTrigger>
      <template v-for="(item, index) in pageItems" :key="`${item.type}-${index}`">
        <XhPaginationEllipsisTrigger v-if="item.type === 'ellipsis'" :side="item.side" />
        <XhPaginationItem v-else :value="item.value">
          {{ item.value }}
        </XhPaginationItem>
      </template>
      <XhPaginationNextTrigger>
        <Icon icon="lucide:chevron-right" width="14" height="14" />
      </XhPaginationNextTrigger>

      <XhPaginationPositioner>
        <XhPaginationContent v-slot="{ pages }">
          <XhPaginationItem v-for="folded in pages" :key="folded" :value="folded">
            {{ folded }}
          </XhPaginationItem>
        </XhPaginationContent>
      </XhPaginationPositioner>
    </XhPaginationRoot>

    <XhSelectRoot
      v-if="!compact && pageSizes.length > 1"
      class="schema-pagination__size"
      :collection="sizeOptions"
      :value="sizeValue"
      size="sm"
      lazy-mount
      @update:value="onSizeChange"
    />
  </div>
</template>

<style scoped>
.schema-pagination {
  display: flex;
  gap: var(--xh-space-2);
  align-items: center;
}

/* 每页数量：外框定宽，触发器跟着收进来
   触发器有自己的固有宽度，不收就会顶出外框、给分页条挤出一条横向滚动条
   组件库给 select 根整件 12rem 的最小宽（--xh-select-control-min-w），压得过这里的 110px，
   放开它，否则页码组被挤到 65px 宽、三颗钮竖着折成一列 */
.schema-pagination__size {
  --xh-select-control-min-w: 0;

  /* 定宽不参与收缩：窄栏里让页码组在外层横向滚动，不把下拉压成一条竖线 */
  flex: none;
  inline-size: 110px;
}

.schema-pagination__size :deep([data-scope='select'][data-part='control']) {
  inline-size: 100%;
  min-inline-size: 0;
}
</style>
