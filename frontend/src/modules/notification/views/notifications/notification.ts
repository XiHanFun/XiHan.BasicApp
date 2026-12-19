/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Translate } from '../../labels'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { DeliveryChannel, NotificationContentFormat, NotificationPriority, NotificationRecipientFilter, NotificationTargetType, NotificationTenantDeliveryStatus, NotificationType, PageQueryMapping, RequestOf, ResponseOf, TenantAudience } from '~/contracts'
import { DeliveryChannel as DELIVERY_CHANNELS, departments as departmentsApi, editions as editionsApi, exportCenter, notifications as notificationsApi, roles as rolesApi, tenants as tenantsApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { csvNeutralize } from '~/utils'

export type NotificationRow = ResponseOf<'notifications.list'>['items'][number]
export type NotificationDetail = ResponseOf<'notifications.get'>
export type ReadStats = ResponseOf<'notifications.read-stats'>
export type RecipientRow = ResponseOf<'notifications.recipients'>['items'][number]
export type RecipientPage = ResponseOf<'notifications.recipients'>
export type TenantDeliveryRow = ResponseOf<'notifications.tenant-deliveries'>['items'][number]
export type TenantDeliveryPage = ResponseOf<'notifications.tenant-deliveries'>
type DepartmentNode = ResponseOf<'departments.tree'>['items'][number]

/** 列表的后端筛选：关键字匹配标题与正文；类型多选（合成 in），是否发布按 true / false 精确匹配 */
export const NOTIFICATION_QUERY: PageQueryMapping = {
  multiples: ['notificationType'],
  filters: { isPublished: 'eq' },
}

/** 运营数据抽屉里接收人列表与租户投递列表的页大小 */
export const RECIPIENT_PAGE_SIZE = 10
/** 导出未读至多多少人 */
export const EXPORT_LIMIT = 1000
/** 后端 `PageInfo.MaxSize`：导出与目标候选一次取的上限 */
const PAGE_MAX_SIZE = 500

/** 角色、部门与用户目标的 ID 是 GUID */
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

/** 投递目标要不要选具体对象：全员与全部租户不要，角色、部门、用户、套餐、租户至少一个 */
export function needsTargets(type: NotificationTargetType): boolean {
  return type !== 'All' && type !== 'AllTenants'
}

/** 投给租户的目标（只在平台一侧、另要群发权限）：全部租户、按套餐、指定租户 */
export function isTenantTarget(type: NotificationTargetType): boolean {
  return type === 'AllTenants' || type === 'Editions' || type === 'Tenants'
}

/** 投给租户的不走机器人渠道：群机器人是各租户自己的，后端拒绝（NOTIFICATION_VALIDATION_020） */
export function channelsFor(type: NotificationTargetType, channels: readonly string[] | null | undefined): DeliveryChannel[] {
  const normalized = normalizeChannels(channels)
  return isTenantTarget(type)
    ? normalized.filter(channel => channel !== 'Bot')
    : normalized
}

/**
 * 勾选的渠道规整成提交与展示用的：并入站内信、去重、按契约顺序排
 * 站内信始终投递，后端拒绝不含站内信的（NOTIFICATION_VALIDATION_010）
 */
export function normalizeChannels(channels: readonly string[] | null | undefined): DeliveryChannel[] {
  const picked = new Set<string>(channels ?? [])
  return DELIVERY_CHANNELS.filter(channel => channel === 'InApp' || picked.has(channel))
}

/** 编辑弹窗的表单（时间是毫秒时间戳，喂日期选择器） */
export interface NotificationForm {
  id: null | string
  title: string
  content: string
  contentFormat: NotificationContentFormat
  notificationType: NotificationType
  priority: NotificationPriority
  targetType: NotificationTargetType
  /** 角色、部门或用户的 ID；全员时不带 */
  targetIds: string[]
  /** 投递渠道（站内信固定在内） */
  deliveryChannels: DeliveryChannel[]
  /** 投给租户时每个租户里发给谁 */
  tenantAudience: TenantAudience
  icon: string
  link: string
  startsAt: null | number
  expiresAt: null | number
  needConfirm: boolean
  isMandatory: boolean
  isBanner: boolean
  isPopup: boolean
  // 表单不暴露、编辑时原样带回，免得整体覆盖时丢掉
  businessType: null | string
  businessId: null | string
  remark: null | string
}

/** 新建时的初值：Markdown 正文、普通优先级、发给全员、只走站内信 */
export function emptyNotificationForm(): NotificationForm {
  return {
    id: null,
    title: '',
    content: '',
    contentFormat: 'Markdown',
    notificationType: 'System',
    priority: 'Normal',
    targetType: 'All',
    targetIds: [],
    deliveryChannels: ['InApp'],
    tenantAudience: 'AllUsers',
    icon: '',
    link: '',
    startsAt: null,
    expiresAt: null,
    needConfirm: false,
    isMandatory: false,
    isBanner: false,
    isPopup: false,
    businessType: null,
    businessId: null,
    remark: null,
  }
}

/** 后端的时间转成日期选择器用的毫秒；没有或解析不了为 null */
function toTimestamp(value: null | string | undefined): null | number {
  if (!value)
    return null
  const time = Date.parse(value)
  return Number.isNaN(time)
    ? null
    : time
}

/** 草稿回填表单：详情带投递目标，编辑时原目标一并回填 */
export function toNotificationForm(detail: NotificationDetail): NotificationForm {
  return {
    id: detail.id,
    title: detail.title,
    content: detail.content ?? '',
    contentFormat: detail.contentFormat,
    notificationType: detail.notificationType,
    priority: detail.priority,
    targetType: detail.targetType,
    targetIds: needsTargets(detail.targetType)
      ? [...detail.targetIds]
      : [],
    deliveryChannels: normalizeChannels(detail.deliveryChannels),
    tenantAudience: detail.tenantAudience,
    icon: detail.icon ?? '',
    link: detail.link ?? '',
    startsAt: toTimestamp(detail.startsAt),
    expiresAt: toTimestamp(detail.expiresAt),
    needConfirm: detail.needConfirm,
    isMandatory: detail.isMandatory,
    isBanner: detail.isBanner,
    isPopup: detail.isPopup,
    businessType: detail.businessType ?? null,
    businessId: detail.businessId ?? null,
    remark: detail.remark ?? null,
  }
}

/** 提交前要校验的字段 */
export type NotificationField = 'targetIds' | 'title'

/**
 * 表单的全部问题（提交前校验；用户 ID 是 GUID），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 */
export function notificationProblems(t: Translate, form: NotificationForm): FieldProblems<NotificationField> {
  return {
    title: !form.title.trim() && t('notification.notifications.msg_title_required'),
    targetIds: targetProblem(t, form),
  }
}

/** 投递目标的问题；不需要选对象或已选好为 false */
function targetProblem(t: Translate, form: NotificationForm): false | string {
  if (!needsTargets(form.targetType))
    return false
  const ids = form.targetIds.map(id => id.trim()).filter(Boolean)
  // 一个都没选：按目标类型说清缺的是什么
  if (ids.length === 0) {
    switch (form.targetType) {
      case 'Role': return t('notification.notifications.msg_role_required')
      case 'Department': return t('notification.notifications.msg_department_required')
      case 'Editions': return t('notification.notifications.msg_edition_required')
      case 'Tenants': return t('notification.notifications.msg_tenant_required')
      default: return t('notification.notifications.msg_user_required')
    }
  }
  // 用户 ID 是手填的才逐个核对格式；角色、部门、套餐与租户是选出来的
  return form.targetType === 'User' && ids.some(id => !GUID.test(id)) && t('notification.notifications.msg_user_id_invalid')
}

/** 去掉首尾空白，空的写 null */
function blankToNull(value: null | string): null | string {
  return value?.trim() || null
}

/** 日期选择器的毫秒转成提交用的 UTC 时间，没选为 null */
function toIso(value: null | number): null | string {
  return value === null
    ? null
    : new Date(value).toISOString()
}

/** 新建与修改共用的字段；目标 ID 去空白、去重，全员与全部租户时为空；渠道总带站内信，投给租户的不带机器人 */
function commonBody(form: NotificationForm) {
  return {
    title: form.title.trim(),
    content: blankToNull(form.content),
    contentFormat: form.contentFormat,
    notificationType: form.notificationType,
    priority: form.priority,
    targetType: form.targetType,
    targetIds: needsTargets(form.targetType)
      ? [
          ...new Set(form.targetIds.map(id => id.trim()).filter(Boolean)),
        ]
      : [],
    deliveryChannels: channelsFor(form.targetType, form.deliveryChannels),
    tenantAudience: isTenantTarget(form.targetType)
      ? form.tenantAudience
      : 'AllUsers',
    icon: blankToNull(form.icon),
    link: blankToNull(form.link),
    businessType: form.businessType,
    businessId: form.businessId,
    needConfirm: form.needConfirm,
    isMandatory: form.isMandatory,
    isBanner: form.isBanner,
    isPopup: form.isPopup,
    startsAt: toIso(form.startsAt),
    expiresAt: toIso(form.expiresAt),
    remark: form.remark,
  }
}

/** 新建只存草稿，在列表里再发布 */
export function toCreateBody(form: NotificationForm): RequestOf<'notifications.create'> {
  return {
    ...commonBody(form),
    publishImmediately: false,
  }
}

/** 编辑：整体覆盖草稿 */
export function toUpdateBody(form: NotificationForm & { id: string }): RequestOf<'notifications.update'> {
  return {
    id: form.id,
    ...commonBody(form),
  }
}

/** SchemaPage 的资源：分页与删除（删除逐项拒绝的原因拼成一条报错） */
export function notificationResource(): SchemaResource<NotificationRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await notificationsApi.list(toPageRequest(params, NOTIFICATION_QUERY)), params),
    export: exportCenter('notifications.list', NOTIFICATION_QUERY),
    remove: async (id) => {
      throwOnFailed(await notificationsApi.delete({
        ids: [
          String(id),
        ],
      }))
    },
  }
}

/** 已读率（百分比取整）；没有接收人时为 0 */
export function readRate(stats: Pick<ReadStats, 'readCount' | 'recipientCount'>): number {
  return stats.recipientCount > 0
    ? Math.round((stats.readCount / stats.recipientCount) * 100)
    : 0
}

/** 催办会推给几个人（与后端 notifications.remind 同一口径）：要求确认的是还没确认的（没读的都没确认），其余是未读的 */
export function pendingRecipients(stats: Pick<ReadStats, 'confirmedCount' | 'needConfirm' | 'recipientCount' | 'unreadCount'>): number {
  return stats.needConfirm
    ? stats.recipientCount - stats.confirmedCount
    : stats.unreadCount
}

/** 租户投递的状态筛选：全部、失败、已送达、排队中（撤回的不会出现：群发已删即查不到） */
export const TENANT_DELIVERY_FILTERS = [
  'All',
  'Failed',
  'Delivered',
  'Pending',
] as const
export type TenantDeliveryFilter = (typeof TENANT_DELIVERY_FILTERS)[number]

/** 一页租户投递（运营数据抽屉，群发） */
export function loadTenantDeliveries(id: string, filter: TenantDeliveryFilter, page: number): Promise<TenantDeliveryPage> {
  return notificationsApi.tenantDeliveries({
    id,
    status: filter === 'All'
      ? null
      : filter as NotificationTenantDeliveryStatus,
    page: { index: page, size: RECIPIENT_PAGE_SIZE },
  })
}

/** 重投全部失败的租户，返回改回排队的家数 */
export async function redeliverFailed(id: string): Promise<number> {
  return (await notificationsApi.redeliver({ id, tenantIds: null })).tenantCount
}

/** 接收人筛选：要求确认的通知才有「未确认」一档 */
export function recipientFilters(needConfirm: boolean): readonly NotificationRecipientFilter[] {
  return needConfirm
    ? ['Unread', 'Read', 'Unconfirmed', 'All']
    : ['Unread', 'Read', 'All']
}

/** 接收人筛选各档的文案 */
export function recipientFilterLabel(t: Translate, filter: NotificationRecipientFilter): string {
  switch (filter) {
    case 'Unread': return t('notification.notifications.stats_filter_unread')
    case 'Read': return t('notification.notifications.stats_filter_read')
    case 'Unconfirmed': return t('notification.notifications.stats_filter_unconfirmed')
    default: return t('notification.notifications.stats_filter_all')
  }
}

/** 一页接收人（运营数据抽屉） */
export function loadRecipients(id: string, filter: NotificationRecipientFilter, page: number): Promise<RecipientPage> {
  return notificationsApi.recipients({
    id,
    filter,
    page: { index: page, size: RECIPIENT_PAGE_SIZE },
  })
}

/**
 * 按后端页上限逐页取导出用的未读人员，至多 {@link EXPORT_LIMIT} 人
 * `truncated` 表示还有没取到的
 */
export async function loadUnreadForExport(id: string): Promise<{ rows: RecipientRow[], truncated: boolean }> {
  const rows: RecipientRow[] = []
  let total = 0
  // 一页页取，攒够上限就停
  for (let page = 1; rows.length < EXPORT_LIMIT; page++) {
    const result = await notificationsApi.recipients({
      id,
      filter: 'Unread',
      page: { index: page, size: PAGE_MAX_SIZE },
    })
    total = Number(result.total)
    rows.push(...result.items)
    // 这一页没装满，或已经取到总数，后面没有了
    if (result.items.length < PAGE_MAX_SIZE || rows.length >= total)
      break
  }
  return {
    rows: rows.slice(0, EXPORT_LIMIT),
    truncated: total > EXPORT_LIMIT,
  }
}

/** 一格 CSV：先中和会被表格软件当公式执行的开头，再转义引号并加上引号 */
function csvCell(value: string): string {
  return `"${csvNeutralize(value).replaceAll('"', '""')}"`
}

/** 未读人员 CSV：带 BOM 防中文乱码，CRLF 换行，每格加引号 */
export function unreadCsv(header: readonly [string, string, string], rows: readonly RecipientRow[], formatTime: (value: string) => string): string {
  const lines = [
    header,
    ...rows.map(row => [
      row.userName,
      row.displayName || '-',
      formatTime(row.receivedAt),
    ] as const),
  ]
    .map(cells => cells.map(csvCell).join(','))
  return `${String.fromCharCode(0xFEFF)}${lines.join('\r\n')}`
}

/** 角色目标的候选：本侧启用的角色 */
export async function loadRoleOptions(): Promise<{ label: string, value: string }[]> {
  const result = await rolesApi.list({
    page: { index: 1, size: PAGE_MAX_SIZE },
    filters: [
      { field: 'status', operator: 'eq', value: 'Active' },
    ],
    sorts: [],
    keyword: null,
  })
  return result.items.map(role => ({ label: role.name, value: role.id }))
}

/** 部门树展平成候选：停用的部门不列出（下级照常列） */
export function flattenDepartments(nodes: readonly DepartmentNode[]): { label: string, value: string }[] {
  return nodes.flatMap(node => [
    ...(node.department.status === 'Active'
      ? [
          { label: node.department.name, value: node.department.id },
        ]
      : []),
    ...flattenDepartments(node.children),
  ])
}

/** 部门目标的候选（只在租户一侧：平台没有部门） */
export async function loadDepartmentOptions(): Promise<{ label: string, value: string }[]> {
  return flattenDepartments((await departmentsApi.tree({})).items)
}

/** 套餐目标的候选：全部套餐（发布时只投生效的租户） */
export async function loadEditionOptions(): Promise<{ label: string, value: string }[]> {
  return (await editionsApi.list({})).items.map(edition => ({ label: edition.name, value: edition.id }))
}

/** 租户目标的候选：生效的租户，名称后带租户 ID */
export async function loadTenantOptions(): Promise<{ label: string, value: string }[]> {
  const result = await tenantsApi.list({
    page: { index: 1, size: PAGE_MAX_SIZE },
    filters: [
      { field: 'status', operator: 'eq', value: 'Active' },
    ],
    sorts: [],
    keyword: null,
  })
  return result.items.map(tenant => ({ label: `${tenant.name}（${tenant.tenantId}）`, value: tenant.id }))
}
