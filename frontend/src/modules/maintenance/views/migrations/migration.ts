/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Translate } from '../jobs/job'
import type { LogDetailSchema } from '@/modules/auditing/components/log-detail.types'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { PageQueryMapping, PageRequest, ResponseOf } from '~/contracts'
import type { QueryFilter } from '~/types/contracts'
import { booleanTone } from '@/modules/auditing/components/log-tones'
import { migrations as migrationsApi, toPageRequest, toSchemaPageResult, versions as versionsApi } from '~/contracts'
import { QueryOperator } from '~/types/contracts'

/** 一步结构升级的执行记录（脚本或按实体建表补列） */
export type MigrationRow = ResponseOf<'migrations.list'>['items'][number]

/** 详情：执行记录摊平，带执行的 SQL */
export type MigrationDetail = MigrationRow & { sqlText: string | null }

/** 平台库的库名；不选库即平台库 */
export const PLATFORM_DATABASE = 'platform'
type PageFilter = PageRequest['filters'][number]

/** 执行时间的区间筛选另行换算（后端收 `ge` / `lt`，PageQueryMapping 的区间拆成的是 `ge` / `le`） */
const EXECUTED_AT = 'executedAt'

/**
 * 列表的后端筛选：按 database 选库（记录在各自的库里）；关键字匹配版本、脚本名与节点；版本、脚本名与节点按包含匹配，执行结果与批次精确匹配
 * 缺省（不排序）由后端按执行时间倒序
 */
export const MIGRATION_QUERY: PageQueryMapping = {
  filters: {
    database: 'eq',
    runId: 'eq',
    version: 'contains',
    scriptName: 'contains',
    nodeName: 'contains',
    success: 'eq',
  },
}

/** 执行时间区间转成 `ge 起点` 与 `lt 终点后 1 毫秒`：选择器给的终点含在内 */
export function executedAtFilters(condition: QueryFilter): PageFilter[] {
  const [start, end] = (condition.values ?? []).map(value => String(value))
  const endAt = end
    ? Date.parse(end)
    : Number.NaN
  // 不是完整的区间直接报错，不悄悄放宽筛选
  if (condition.operator !== QueryOperator.Between || !start || Number.isNaN(endAt))
    throw new Error(`执行时间的筛选只认区间：${JSON.stringify(condition)}`)
  return [
    { field: EXECUTED_AT, operator: 'ge', value: start },
    {
      field: EXECUTED_AT,
      operator: 'lt',
      value: new Date(endAt + 1).toISOString(),
    },
  ]
}

/** SchemaPage 的查询 → migrations.list 的分页请求 */
export function toMigrationsRequest(params: SchemaQueryParams): PageRequest {
  const filters = { ...params.filters }
  // 区间的原始值已由 conditionFilters 下发
  delete filters[EXECUTED_AT]
  const conditions = params.conditionFilters ?? []
  const request = toPageRequest({
    ...params,
    filters,
    conditionFilters: conditions.filter(condition => condition.field !== EXECUTED_AT),
  }, MIGRATION_QUERY)
  for (const condition of conditions.filter(item => item.field === EXECUTED_AT))
    request.filters.push(...executedAtFilters(condition))
  return request
}

/** 执行成败的文案 */
export function successLabel(t: Translate, success: boolean): string {
  return success
    ? t('maintenance.migrations.success_yes')
    : t('maintenance.migrations.success_no')
}

/** 执行结果的搜索选项：后端按 `success eq true / false` 匹配 */
export function successOptions(t: Translate): { label: string, value: string }[] {
  return [
    {
      label: successLabel(t, true),
      value: 'true',
    },
    {
      label: successLabel(t, false),
      value: 'false',
    },
  ]
}

/**
 * SchemaPage 的资源：只有分页（升级记录由升级执行器写入，只读）
 * 记下每行所在的库：详情按记录 ID 与库名取
 */
export function migrationResource(databases: Map<string, string>): SchemaResource<MigrationRow> {
  return {
    /** 取一页，并记下每行所在的库 */
    page: async (params: SchemaQueryParams) => {
      const result = await migrationsApi.list(toMigrationsRequest(params))
      for (const row of result.items)
        databases.set(row.id, row.database)
      return toSchemaPageResult(result, params)
    },
  }
}

/** 详情：按记录 ID 与所在的库取（含失败原因与执行的 SQL） */
export async function getMigration(id: string, database: string): Promise<MigrationDetail> {
  const detail = await migrationsApi.get({
    id,
    database: database === PLATFORM_DATABASE
      ? null
      : database,
  })
  return { ...detail.migration, sqlText: detail.sqlText ?? null }
}

/** 一次取的台账条数：后端一页最多 500 */
const DATABASE_PAGE_SIZE = 500

/** 库的选项：平台库与已就绪的租户独立库（取自版本台账），独立库多时翻页取全 */
export async function databaseOptions(platformLabel: string): Promise<{ label: string, value: string }[]> {
  const rows: { database: string }[] = []
  for (let index = 1; ; index++) {
    const page = await versionsApi.list({
      page: { index, size: DATABASE_PAGE_SIZE },
      filters: [],
      sorts: [],
    })
    rows.push(...page.items)
    // 没取满一页就是最后一页
    if (page.items.length < DATABASE_PAGE_SIZE)
      break
  }
  return rows.map(row => ({
    label: row.database === PLATFORM_DATABASE
      ? platformLabel
      : row.database,
    value: row.database,
  }))
}

/** 升级记录详情抽屉的定义，与审计包的日志详情同一套写法 */
export function migrationDetailSchema(t: Translate): LogDetailSchema {
  return {
    header: {
      title: ['version', 'scriptName'],
      status: 'success',
      badges: ['durationMs'],
      meta: ['executedAt', 'nodeName'],
    },
    fields: [
      {
        key: 'version',
        label: t('maintenance.migrations.version'),
      },
      {
        key: 'scriptName',
        label: t('maintenance.migrations.script_name'),
      },
      {
        key: 'success',
        label: t('maintenance.migrations.success'),
        type: 'boolean',
        trueText: t('maintenance.migrations.success_yes'),
        falseText: t('maintenance.migrations.success_no'),
        tone: booleanTone,
      },
      {
        key: 'executedAt',
        label: t('maintenance.migrations.executed_time'),
        type: 'date',
      },
      {
        key: 'durationMs',
        label: t('maintenance.migrations.duration'),
        type: 'duration',
      },
      {
        key: 'nodeName',
        label: t('maintenance.migrations.node_name'),
      },
      {
        key: 'database',
        label: t('maintenance.migrations.database'),
        group: 'trace',
      },
      {
        key: 'id',
        label: t('maintenance.migrations.record_id'),
        group: 'trace',
        mono: true,
      },
      {
        key: 'runId',
        label: t('maintenance.migrations.run_id'),
        group: 'trace',
        mono: true,
      },
      {
        key: 'errorMessage',
        label: t('maintenance.migrations.error_message'),
        type: 'code',
      },
      {
        key: 'sqlText',
        label: t('maintenance.migrations.sql_text'),
        type: 'code',
      },
    ],
  }
}
