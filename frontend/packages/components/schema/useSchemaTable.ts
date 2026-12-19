/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Ref } from 'vue'
import type { PageSchema, SchemaQueryParams, SchemaSortRule } from './types'
import type { ApiId } from '~/types/contracts'
import { reactive, ref, shallowRef } from 'vue'
import { toast } from '~/composables'
import { i18n } from '~/locales'
import { queryFiltersFromSchema } from './selectors'

/**
 * useSchemaTable 选项
 */
export interface UseSchemaTableOptions {
  /** 初始每页数量 */
  pageSize?: number
  /** 删除成功提示 */
  removeSuccessText?: string
  /** 查询失败提示 */
  loadErrorText?: string
}

/**
 * Schema 列表数据状态机：分页、搜索、排序、删除与 loading
 * 分页、排序、筛选全部下发后端，前端不做本地处理
 */
export function useSchemaTable<TRow extends object>(
  schema: PageSchema<TRow>,
  options: UseSchemaTableOptions = {},
) {
  const loading = ref(false)
  const rows = ref<TRow[]>([]) as Ref<TRow[]>
  const total = ref(0)
  /** 整个查询结果的合计，资源没给即空 */
  const totals = shallowRef<ReadonlyArray<Partial<TRow>>>([])
  const page = ref(1)
  const pageSize = ref(options.pageSize ?? schema.pageSize ?? 20)

  /** 当前搜索/筛选条件（key → value） */
  const filters = reactive<Record<string, unknown>>({})
  /** 当前多字段排序（数组顺序即优先级，0 为主排序） */
  const sorts = ref<SchemaSortRule[]>([])

  /** 树形模式：存在 schema.tree 即启用，走 resource.tree、不分页 */
  const isTree = !!schema.tree
  const childrenKey = schema.tree?.childrenKey ?? 'children'

  /** 递归统计树节点总数（用于「共 N 条」展示） */
  function countTreeNodes(list: TRow[]): number {
    let count = 0
    for (const node of list) {
      count += 1
      const children = (node as Record<string, unknown>)[childrenKey] as TRow[] | undefined
      if (children?.length) {
        count += countTreeNodes(children)
      }
    }
    return count
  }

  /** 当前的页码、排序与筛选拼成查询参数 */
  function buildParams(): SchemaQueryParams {
    return {
      page: page.value,
      pageSize: pageSize.value,
      sorts: [...sorts.value],
      filters: { ...filters },
      // 区间/多选字段 → 后端通用过滤 conditions.filters（Between/In），由各页适配器并入 conditions
      conditionFilters: queryFiltersFromSchema(schema.fields, filters),
    }
  }

  /** 最近一次 load 的序号：翻页、搜索连着发时先发的可能后回来，只有最后一次的结果、失败与收尾算数 */
  let latestLoad = 0

  /**
   * 按当前条件取数；失败提示并清空列表
   * 停着的那一页没了（末页删空、别处删了数据）就退到最后一页重取，不把人留在空白页上
   */
  async function load(): Promise<void> {
    const ticket = ++latestLoad
    loading.value = true
    try {
      if (isTree) {
        const treeFn = schema.resource.tree
        if (!treeFn) {
          throw new Error('[SchemaPage] 树形模式需在 resource.tree 提供取数函数')
        }
        const items = await treeFn(buildParams())
        // 等待期间又发起了更新的取数，这次的结果作废
        if (ticket !== latestLoad) {
          return
        }
        rows.value = items
        total.value = countTreeNodes(items)
        return
      }
      const pageFn = schema.resource.page
      if (!pageFn) {
        throw new Error('[SchemaPage] 列表模式需在 resource.page 提供取数函数')
      }
      const result = await pageFn(buildParams())
      if (ticket !== latestLoad) {
        return
      }
      const totalCount = result.page?.totalCount ?? 0
      const lastPage = Math.max(1, Math.ceil(totalCount / pageSize.value))
      if (result.items.length === 0 && page.value > lastPage) {
        page.value = lastPage
        // 还有数据才重取；页码只减不增，不会来回取，加载态由新的那次收起
        if (totalCount > 0) {
          return load()
        }
      }
      rows.value = result.items
      total.value = totalCount
      totals.value = result.totals ?? []
    }
    catch (error) {
      // 过期请求的失败也不提示
      if (ticket !== latestLoad) {
        return
      }
      toast.danger((error as Error)?.message || (options.loadErrorText ?? i18n.global.t('component.schema_page.load_failed')))
      rows.value = []
      total.value = 0
      totals.value = []
    }
    finally {
      // 只有最后一次取数能收起加载态
      if (ticket === latestLoad) {
        loading.value = false
      }
    }
  }

  /** 按当前筛选从第一页重新查 */
  function search() {
    page.value = 1
    void load()
  }

  /** 清空筛选并回到第一页；排序换成给定的（页面传默认排序，缺省不排序） */
  function reset(nextSorts: SchemaSortRule[] = []) {
    // 置 null 而非 delete：控件在交互时会更新自己的非受控值，
    // 删除键使受控值变 undefined 会回退到该内部值（控件保留旧选择不清空）；
    // 置 null 保持受控并清空，与 clearable 「×」行为一致
    for (const key of Object.keys(filters)) {
      filters[key] = null
    }
    sorts.value = [...nextSorts]
    page.value = 1
    void load()
  }

  /** 翻页 */
  function changePage(value: number) {
    page.value = value
    void load()
  }

  /** 换每页条数，回到第一页 */
  function changePageSize(value: number) {
    pageSize.value = value
    page.value = 1
    void load()
  }

  /** 换排序，回到第一页 */
  function changeSort(next: SchemaSortRule[]) {
    sorts.value = next
    page.value = 1
    void load()
  }

  /** 删除一行后重新取数；资源不支持删除时不动 */
  async function remove(id: ApiId) {
    if (!schema.resource.remove) {
      return
    }
    await schema.resource.remove(id)
    toast.success(options.removeSuccessText ?? i18n.global.t('common.messages.delete_success'))
    void load()
  }

  return {
    loading,
    rows,
    total,
    totals,
    page,
    pageSize,
    filters,
    sorts,
    isTree,
    load,
    search,
    reset,
    changePage,
    changePageSize,
    changeSort,
    remove,
  }
}
