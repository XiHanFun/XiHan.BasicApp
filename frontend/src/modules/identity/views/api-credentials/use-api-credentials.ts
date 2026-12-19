/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { apiCredentials, exportCenter, toPageRequest, toSchemaPageResult } from '~/contracts'

export type ApiCredentialRow = ResponseOf<'api-credentials.list'>['items'][number]
export type ApiCredentialRateLimitMode = RequestOf<'api-credentials.set-rate-limit'>['mode']

/** 额度的三种取法，顺序即下拉的顺序 */
export const RATE_LIMIT_MODES: readonly ApiCredentialRateLimitMode[] = ['Default', 'Custom', 'Unlimited']

/** 单独设的额度上限，与后端校验一致 */
export const MAX_PERMITS = 1_000_000
export const MAX_PERIOD_SECONDS = 86_400

/** 列表的筛选登记：启停与归属人精确匹配；关键字匹配凭证名、AppKey 与归属人 */
export const API_CREDENTIAL_QUERY: PageQueryMapping = {
  filters: { isEnabled: 'eq', userId: 'eq' },
}

/** SchemaPage 的资源：分页与提交到导出中心 */
export function apiCredentialsResource(): SchemaResource<ApiCredentialRow> {
  return {
    page: async params => toSchemaPageResult(await apiCredentials.list(toPageRequest(params, API_CREDENTIAL_QUERY)), params),
    export: exportCenter('api-credentials.list', API_CREDENTIAL_QUERY),
  }
}

/** 额度取法的文案 */
export function modeLabel(mode: ApiCredentialRateLimitMode, t: (key: string) => string): string {
  switch (mode) {
    case 'Custom': return t('identity.api_credentials.mode_custom')
    case 'Unlimited': return t('identity.api_credentials.mode_unlimited')
    default: return t('identity.api_credentials.mode_default')
  }
}

/** 列表里额度一列的文案：单独设的写出次数与周期，其余写取法 */
export function quotaText(row: Pick<ApiCredentialRow, 'rateLimitMode' | 'rateLimitPermits' | 'rateLimitPeriodSeconds'>, t: (key: string, values?: Record<string, unknown>) => string): string {
  return row.rateLimitMode === 'Custom' && row.rateLimitPermits != null && row.rateLimitPeriodSeconds != null
    ? t('identity.api_credentials.quota_text', { permits: row.rateLimitPermits, seconds: row.rateLimitPeriodSeconds })
    : modeLabel(row.rateLimitMode, t)
}

/** 批量结果里第一个失败的原因；全成功为空 */
export function firstFailure(result: ResponseOf<'api-credentials.set-status'>): null | string {
  return result.failed.length > 0
    ? result.failed[0]!.message
    : null
}

/** 额度弹窗提交前要校验的字段 */
export type RateLimitField = 'periodSeconds' | 'permits'

/** 额度弹窗的问题：单独设时次数与周期都要填，字段名 → 文案 */
export function rateLimitProblems(
  t: (key: string, values?: Record<string, unknown>) => string,
  form: { mode: ApiCredentialRateLimitMode, permits: null | number, periodSeconds: null | number },
): FieldProblems<RateLimitField> {
  const custom = form.mode === 'Custom'
  return {
    permits: custom && form.permits == null && t('common.messages.field_required', {
      field: t('identity.api_credentials.field_permits'),
    }),
    periodSeconds: custom && form.periodSeconds == null && t('common.messages.field_required', {
      field: t('identity.api_credentials.field_period'),
    }),
  }
}

/** 给一批凭证设额度：单独设才带次数与周期 */
export function setRateLimit(ids: string[], mode: ApiCredentialRateLimitMode, permits: null | number, periodSeconds: null | number): Promise<ResponseOf<'api-credentials.set-rate-limit'>> {
  return apiCredentials.setRateLimit(mode === 'Custom'
    ? { ids, mode, permits, periodSeconds }
    : { ids, mode })
}

/** 启用或停用一批凭证 */
export function setStatus(ids: string[], isEnabled: boolean): Promise<ResponseOf<'api-credentials.set-status'>> {
  return apiCredentials.setStatus({ ids, isEnabled })
}
