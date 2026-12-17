<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { TreeNode } from '@xihan-ui/headless'
import type { VNodeChild } from 'vue'
import { XhTreeLabel, XhTreeRoot, XhTreeTree } from '@xihan-ui/vue'
import { computed } from 'vue'
import XTreeNodes from './XTreeNodes.vue'

/**
 * 层级列表：点行只管选中，展开交给箭头与左右方向键。选中、勾选与展开集合都双向绑定
 */
defineOptions({ name: 'XTree' })

const props = withDefaults(defineProps<{
  /** 节点除键与文本外可挂业务字段，渲染标签时原样拿得到 */
  data: ReadonlyArray<{ value: string | number, label?: string, children?: readonly unknown[] }>
  /** 多选：点行逐项切换选中，行首画勾选框，适合纯勾选清单；缺省单选 */
  multiple?: boolean
  /** 可勾选：行首勾选框与空格只改勾选集合（批量操作），点行照单选 / 多选选中（看详情） */
  checkable?: boolean
  /** 逐节点自定义标签 */
  renderLabel?: (node: Record<string, unknown>) => VNodeChild
  /** 父子联动：勾目录连带整枝，子项勾一部分时目录呈半选；作用在勾选集合上，不开 checkable 时作用在多选的选中集合上 */
  cascade?: boolean
  /** 联动下回传哪些键：all 全部勾中节点、parent 只收最高整枝、child 只留叶，缺省 child */
  checkedStrategy?: 'all' | 'parent' | 'child'
  /**
   * 树的可及名：渲染成只给读屏的 label 部件（树上的 aria-labelledby 指向它）
   * 不给时那条引用落空，读屏只念「树」，调用方都应传
   */
  ariaLabel?: string
}>(), {
  multiple: false,
  checkable: false,
  renderLabel: undefined,
  cascade: false,
  checkedStrategy: undefined,
  ariaLabel: undefined,
})

const selectedKeys = defineModel<string[]>('selectedKeys', {
  default: () => [],
})
const checkedKeys = defineModel<string[]>('checkedKeys', {
  default: () => [],
})
const expandedKeys = defineModel<string[]>('expandedKeys', {
  default: () => [],
})

/** 机器的节点只认字符串键，逐层归一；业务字段随节点一起带下去 */
function toNodes(options: ReadonlyArray<unknown>): TreeNode[] {
  return options.map((raw) => {
    const option = raw as Record<string, unknown>
    const children = option.children as unknown[] | undefined
    return {
      ...option,
      value: String(option.value),
      ...(children?.length
        ? {
            children: toNodes(children),
          }
        : {}),
    } as TreeNode
  })
}

const collection = computed(() => toNodes(props.data))
</script>

<template>
  <XhTreeRoot
    class="x-tree"
    :collection="collection"
    :selection-mode="multiple ? 'multiple' : 'single'"
    :selection="selectedKeys"
    :checkable="checkable"
    :checked="checkedKeys"
    :expanded-value="expandedKeys"
    :cascade="cascade"
    :checked-strategy="checkedStrategy"
    @update:selection="(value: string[]) => (selectedKeys = value)"
    @update:checked="(value: string[]) => (checkedKeys = value)"
    @update:expanded-value="(value: string[]) => (expandedKeys = value)"
  >
    <XhTreeLabel v-if="ariaLabel" class="sr-only">
      {{ ariaLabel }}
    </XhTreeLabel>
    <XhTreeTree>
      <XTreeNodes :nodes="collection" :render-label="renderLabel" />
    </XhTreeTree>
  </XhTreeRoot>
</template>
