<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { Size } from '@xihan-ui/core'
import type { CascaderNode } from '@xihan-ui/headless'
import type { TreeSelectOption } from '~/types'
import {
  XhCascaderClearTrigger,
  XhCascaderColumn,
  XhCascaderContent,
  XhCascaderControl,
  XhCascaderIndicator,
  XhCascaderItem,
  XhCascaderItemIndicator,
  XhCascaderItemText,
  XhCascaderPositioner,
  XhCascaderRoot,
  XhCascaderTrigger,
  XhCascaderValueText,
} from '@xihan-ui/vue'
import { computed } from 'vue'
import { useControlAttrs } from './control-attrs'

/**
 * 逐列下钻的层级选择器
 *
 * 机器的值是整条路径，这里对外只暴露末级的键——调用点绑的是单个 id
 */
defineOptions({ name: 'XCascader', inheritAttrs: false })

const props = withDefaults(defineProps<{
  options?: ReadonlyArray<TreeSelectOption>
  placeholder?: string
  /** 不写时随外层 Field / Form 的 disabled 走；写了以本处为准 */
  disabled?: boolean
  clearable?: boolean
  /** 与表单里的其它字段同一档：缺省 sm，与 XInput / XSelect 一致 */
  size?: Size
}>(), {
  options: () => [],
  placeholder: undefined,
  disabled: undefined,
  clearable: false,
  size: 'sm',
})

// 字段挂来的 id 与 aria-* 转交给触发器，见 control-attrs.ts
const { attrs, controlAttrs } = useControlAttrs()

const value = defineModel<string | number | null>('value', { default: null })

/** 选项 → 组件库认的节点：值统一成字符串，逐层递归 */
function toNodes(options: ReadonlyArray<TreeSelectOption>): CascaderNode[] {
  return options.map(option => ({
    value: String(option.value),
    label: option.label,
    ...(option.disabled
      ? { disabled: true }
      : {}),
    ...(option.children?.length
      ? {
          children: toNodes(option.children),
        }
      : {}),
  }))
}

const collection = computed(() => toNodes(props.options))

/** 末级键 → 整条路径：机器要路径才能把各列定位到位 */
const pathValue = computed<string[]>(() => {
  if (value.value === null || value.value === undefined)
    return []
  const target = String(value.value)
  /** 深度优先找目标键，返回从顶层到它的路径；找不到为 null */
  const walk = (nodes: CascaderNode[], trail: string[]): string[] | null => {
    for (const node of nodes) {
      const next = [...trail, node.value]
      if (node.value === target)
        return next
      const hit = node.children?.length
        ? walk(node.children, next)
        : null
      if (hit)
        return hit
    }
    return null
  }
  return walk(collection.value, []) ?? []
})

/** 收到的是整条路径，只把末级的键抛出去；清空时为 null */
function onValueChange(details: { value: readonly string[] | readonly (readonly string[])[] }) {
  // 单选给一条路径、多选给路径的数组，统一取第一条
  const path = (Array.isArray(details.value[0])
    ? details.value[0]
    : details.value) as readonly string[]
  value.value = path.length
    ? path[path.length - 1]!
    : null
}
</script>

<template>
  <XhCascaderRoot
    v-slot="{ columns }"
    class="x-cascader"
    :class="attrs.class"
    :style="attrs.style"
    :collection="collection"
    :value="pathValue"
    :placeholder="placeholder"
    :disabled="disabled"
    :size="size"
    @value-change="onValueChange"
  >
    <!-- 视觉盒在 Control 上；清空钮是 Trigger 的兄弟，塞进去会变成按钮套按钮、且点它会冒泡把浮层打开 -->
    <XhCascaderControl>
      <XhCascaderTrigger v-bind="controlAttrs">
        <!-- 占位写在根上：无选中时由值文本显示 -->
        <XhCascaderValueText />
        <XhCascaderIndicator />
      </XhCascaderTrigger>
      <XhCascaderClearTrigger v-if="clearable" />
    </XhCascaderControl>
    <XhCascaderPositioner>
      <XhCascaderContent>
        <XhCascaderColumn
          v-for="column in columns"
          :key="column.level"
          :level="column.level"
        >
          <XhCascaderItem
            v-for="node in column.items"
            :key="node.value"
            :value="node.value"
          >
            <XhCascaderItemText>{{ node.label }}</XhCascaderItemText>
            <!-- 行尾选中标记：不写内容，对号由组件库按条目状态画 -->
            <XhCascaderItemIndicator />
          </XhCascaderItem>
        </XhCascaderColumn>
      </XhCascaderContent>
    </XhCascaderPositioner>
  </XhCascaderRoot>
</template>
