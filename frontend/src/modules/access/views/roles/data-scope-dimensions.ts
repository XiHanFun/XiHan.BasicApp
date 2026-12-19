/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { RequestOf, ResponseOf } from '~/contracts'
import { computed, ref } from 'vue'
import { dataScopeDimensions as dimensionsApi } from '~/contracts'

export type DataScopeDimension = ResponseOf<'data-scope-dimensions.list'>['items'][number]
export type DimensionValuesPayload = NonNullable<RequestOf<'roles.update'>['dimensions']>
/** 维度编码 → 允许的键；空数组即这个维度不受限 */
export type DimensionValues = Record<string, string[]>

export interface DimensionOption {
  label: string
  value: string
}

/** 读回的取值按维度归成映射 */
export function fromDimensionPayload(items: readonly { dimension: string, keys: readonly string[] }[]): DimensionValues {
  const values: DimensionValues = {}
  for (const item of items)
    values[item.dimension] = [...item.keys]
  return values
}

/** 提交载荷：每个登记了的维度都带上（空数组即清除这个维度的限制） */
export function toDimensionPayload(dimensions: readonly DataScopeDimension[], values: DimensionValues): DimensionValuesPayload {
  return dimensions.map(dimension => ({
    dimension: dimension.code,
    keys: [
      ...(values[dimension.code] ?? []),
    ],
  }))
}

/** 登记了的维度上取值是否有变化（键的顺序无关） */
export function isDimensionDirty(dimensions: readonly DataScopeDimension[], values: DimensionValues, original: DimensionValues): boolean {
  return dimensions.some((dimension) => {
    const next = new Set(values[dimension.code] ?? [])
    const base = new Set(original[dimension.code] ?? [])
    return next.size !== base.size || [...next].some(key => !base.has(key))
  })
}

/** 候选合并：已选的排前面，按键去重 */
export function mergeOptions(selected: readonly DimensionOption[], found: readonly DimensionOption[]): DimensionOption[] {
  const seen = new Set(selected.map(option => option.value))
  return [
    ...selected,
    ...found.filter(option => !seen.has(option.value)),
  ]
}

/** 后端的取值候选转成下拉选项 */
function toOptions(items: readonly { key: string, label: string }[]): DimensionOption[] {
  return items.map(item => ({ label: item.label, value: item.key }))
}

/**
 * 数据范围的业务维度取值：没有登记维度或没有读取权限时整块不出现，提交时不带维度（保持原样）
 */
export function useDataScopeDimensions() {
  const dimensions = ref<DataScopeDimension[]>([])
  const values = ref<DimensionValues>({})
  const original = ref<DimensionValues>({})
  const options = ref<Record<string, DimensionOption[]>>({})

  // 换了对象重新装载时只认最后一次：慢响应回来不把上一个的维度放进来
  let seq = 0

  const dirty = computed(() => isDimensionDirty(dimensions.value, values.value, original.value))

  /** 列出维度并回显已选取值的显示名 */
  async function load(canRead: boolean, current: readonly { dimension: string, keys: readonly string[] }[]): Promise<void> {
    const loaded = ++seq
    // 先清空并记下现有取值：没有读取权限时维度列表一直为空，整块不出现、提交也不带维度
    dimensions.value = []
    options.value = {}
    values.value = fromDimensionPayload(current)
    original.value = fromDimensionPayload(current)
    if (!canRead)
      return
    // 存的只有键：有已选取值的维度逐个换回显示名，没选的不发请求
    const listed = await dimensionsApi.list({})
    const echoed = await Promise.all(listed.items.map(async (dimension) => {
      const keys = values.value[dimension.code] ?? []
      return [
        dimension.code,
        keys.length > 0
          ? toOptions((await dimensionsApi.options({ dimension: dimension.code, keys })).items)
          : [],
      ] as const
    }))
    if (loaded !== seq)
      return
    // 选项先备好再放出维度，选择框一出现就能显示已选的名称
    options.value = Object.fromEntries(echoed)
    dimensions.value = [...listed.items]
  }

  /** 按关键字换候选，已选的留在前面 */
  async function search(dimension: string, keyword: string): Promise<void> {
    const found = await dimensionsApi.options({ dimension, keyword: keyword.trim() || null })
    const chosen = new Set(values.value[dimension] ?? [])
    const selected = (options.value[dimension] ?? []).filter(option => chosen.has(option.value))
    options.value = {
      ...options.value,
      [dimension]: mergeOptions(selected, toOptions(found.items)),
    }
  }

  /** 改一个维度的取值 */
  function set(dimension: string, keys: string[]): void {
    values.value = { ...values.value, [dimension]: keys }
  }

  /** 有登记的维度才给载荷，否则不带（后端保持原样） */
  function payload(): DimensionValuesPayload | undefined {
    return dimensions.value.length > 0
      ? toDimensionPayload(dimensions.value, values.value)
      : undefined
  }

  /** 保存成功后把当前取值当作新的原值，改动标记随之清掉 */
  function commit(): void {
    original.value = { ...values.value }
  }

  return {
    dimensions,
    values,
    options,
    dirty,
    load,
    search,
    set,
    payload,
    commit,
  }
}
