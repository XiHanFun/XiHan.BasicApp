/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaResource } from '~/components'
import type { ResponseOf } from '~/contracts'
import { exportCenter, permissions as permissionsApi, toSchemaPageResult } from '~/contracts'

export type PermissionRow = ResponseOf<'permissions.list'>['items'][number]
export type PermissionScope = PermissionRow['scope']

export const PERMISSION_SCOPES: readonly PermissionScope[] = ['Platform', 'Tenant', 'Both']

/** 搜索条件算不算没填 */
function isBlank(value: unknown): boolean {
  return value === undefined || value === null || (typeof value === 'string' && value.trim() === '')
}

/**
 * 权限目录的 SchemaPage 资源：一次取全本侧目录，筛选、排序与分页在前端做
 * 目录由各包在代码里登记，只读；页面登记以外的条件直接报错，不静默丢掉
 */
export function permissionsResource(): SchemaResource<PermissionRow> {
  return {
    page: async (params) => {
      const unsupported = [
        ...Object.keys(params.filters).filter(field => ![
          'keyword',
          'package',
          'scope',
          'audited',
        ].includes(field)),
        ...(params.sorts ?? []).map(sort => sort.field).filter(field => !['code', 'package'].includes(field)),
        ...(params.conditionFilters ?? []).map(filter => filter.field),
      ]
      if (unsupported.length > 0)
        throw new Error(`权限目录不支持按 ${unsupported.join(', ')} 筛选或排序`)
      // 目录一次取全，往下依次筛选、排序、切出这一页
      const { items } = await permissionsApi.list({})
      const keyword = isBlank(params.filters.keyword)
        ? ''
        : String(params.filters.keyword).trim().toLowerCase()
      const filtered = items.filter(item =>
        (keyword === '' || [item.code, item.displayName, item.description ?? ''].some(text => text.toLowerCase().includes(keyword)))
        && (isBlank(params.filters.package) || item.package === params.filters.package)
        && (isBlank(params.filters.scope) || item.scope === params.filters.scope)
        && (isBlank(params.filters.audited) || String(item.audited) === String(params.filters.audited)))
      const sort = params.sorts?.[0]
      const ordered = sort
        ? [...filtered].sort((a, b) => (sort.order === 'desc'
            ? -1
            : 1) * String(a[sort.field as 'code' | 'package']).localeCompare(String(b[sort.field as 'code' | 'package'])))
        : filtered
      const start = (params.page - 1) * params.pageSize
      return toSchemaPageResult({
        items: ordered.slice(start, start + params.pageSize),
        total: ordered.length,
        page: { index: params.page, size: params.pageSize },
      }, params)
    },
    export: exportCenter('permissions.list', () => ({}), { wholeList: true }),
  }
}

/** 目录里出现过的包，给筛选下拉用 */
export function packagesOf(items: readonly PermissionRow[]): string[] {
  return [
    ...new Set(items.map(item => item.package)),
  ].sort()
}
