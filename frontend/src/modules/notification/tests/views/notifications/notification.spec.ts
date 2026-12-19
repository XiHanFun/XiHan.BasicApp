import type { NotificationDetail, NotificationForm, RecipientRow } from '@/modules/notification/views/notifications/notification'
import { describe, expect, it } from 'vitest'
import { contentFormatLabel, deliveryChannelLabel, notificationTypeLabel, notificationTypeTone, priorityLabel, targetTypeLabel, tenantAudienceLabel, tenantDeliveryStatusLabel, tenantDeliveryStatusTone } from '@/modules/notification/labels'
import {
  channelsFor,
  emptyNotificationForm,
  EXPORT_LIMIT,
  flattenDepartments,
  isTenantTarget,
  loadDepartmentOptions,
  loadEditionOptions,
  loadRecipients,
  loadRoleOptions,
  loadTenantDeliveries,
  loadTenantOptions,
  loadUnreadForExport,
  needsTargets,
  normalizeChannels,
  NOTIFICATION_QUERY,
  notificationProblems,
  notificationResource,
  pendingRecipients,
  readRate,
  recipientFilters,
  redeliverFailed,
  toCreateBody,
  toNotificationForm,
  toUpdateBody,
  unreadCsv,
} from '@/modules/notification/views/notifications/notification'
import { toPageRequest } from '~/contracts'
import { configureRequest } from '~/request'
import { QueryOperator } from '~/types/contracts'

/** 假翻译：键原样返回，带参数时拼上参数 */
function t(key: string, values?: Record<string, unknown>): string {
  return values
    ? `${key}${JSON.stringify(values)}`
    : key
}

function json(status: number, body: object): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

/** 记下请求（方法、地址、请求体），按顺序回给定的响应 */
function stub(...responses: object[]): { method: string, url: string, body: unknown }[] {
  const calls: { method: string, url: string, body: unknown }[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      calls.push({
        method: init?.method ?? 'GET',
        url: String(url),
        body: init?.body
          ? JSON.parse(String(init.body))
          : undefined,
      })
      return json(200, responses[calls.length - 1] ?? {})
    }) as unknown as typeof fetch,
  })
  return calls
}

const USER_A = '0b8e6a52-3f5c-4f7e-9a1d-2c4b6e8f0a11'
const USER_B = '7d2f4c19-8a3b-4e6d-b5c1-9e0f2a4b6c22'

function form(patch: Partial<NotificationForm> = {}): NotificationForm {
  return {
    ...emptyNotificationForm(),
    title: '系统维护',
    ...patch,
  }
}

function recipient(index: number): RecipientRow {
  return {
    userId: `u${index}`,
    userName: `user${index}`,
    displayName: '',
    status: 'Unread',
    readAt: null,
    confirmedAt: null,
    receivedAt: '2026-10-29T00:00:00Z',
  }
}

describe('通知公告的列表筛选', () => {
  it('类型多选合成 in，是否发布按 true / false 精确匹配，关键字单独下发，发布时间可排序', () => {
    const request = toPageRequest({
      page: 2,
      pageSize: 20,
      filters: {
        keyword: ' 维护 ',
        notificationType: ['System', 'Emergency'],
        isPublished: 'false',
      },
      conditionFilters: [
        {
          field: 'notificationType',
          operator: QueryOperator.In,
          values: ['System', 'Emergency'],
        },
      ],
      sorts: [
        { field: 'publishedAt', order: 'desc' },
      ],
    }, NOTIFICATION_QUERY)
    expect(request).toEqual({
      page: { index: 2, size: 20 },
      keyword: '维护',
      filters: [
        { field: 'notificationType', operator: 'in', value: 'System,Emergency' },
        { field: 'isPublished', operator: 'eq', value: 'false' },
      ],
      sorts: [
        { field: 'publishedAt', descending: true },
      ],
    })
  })

  it('列表走 notifications.list；删除逐项拒绝时带着原因抛出', async () => {
    const calls = stub(
      {
        items: [],
        total: 0,
        page: { index: 1, size: 20 },
      },
      {
        succeeded: ['n1'],
        failed: [],
      },
      {
        succeeded: [],
        failed: [
          { id: 'n2', code: 'NOTIFICATION_NOTFOUND_001', message: 'NOTIFICATION_NOTFOUND_001 的原因' },
        ],
      },
    )
    const resource = notificationResource()
    await resource.page!({ page: 1, pageSize: 20, filters: {} })
    await resource.remove!('n1')
    await expect(resource.remove!('n2')).rejects.toThrow('NOTIFICATION_NOTFOUND_001 的原因')
    expect(calls.map(call => `${call.method} ${call.url}`)).toEqual([
      'POST /api/notifications:list',
      'DELETE /api/notifications?ids=n1',
      'DELETE /api/notifications?ids=n2',
    ])
  })
})

/** 只留报了问题的字段 */
function problemsOf(value: NotificationForm) {
  return Object.fromEntries(Object.entries(notificationProblems(t, value)).filter(([, message]) => message))
}

describe('通知公告的表单', () => {
  it('提交前查出全部问题：标题空白、目标没选对象、手填的用户 ID 不是 GUID', () => {
    expect(problemsOf(form())).toEqual({})
    expect(problemsOf(form({ title: '  ' }))).toEqual({ title: 'notification.notifications.msg_title_required' })
    expect(problemsOf(form({ targetType: 'User', targetIds: [] }))).toEqual({ targetIds: 'notification.notifications.msg_user_required' })
    expect(problemsOf(form({
      targetType: 'User',
      targetIds: [' '],
    }))).toEqual({ targetIds: 'notification.notifications.msg_user_required' })
    expect(problemsOf(form({ targetType: 'Role', targetIds: [] }))).toEqual({ targetIds: 'notification.notifications.msg_role_required' })
    expect(problemsOf(form({ targetType: 'Department', targetIds: [] }))).toEqual({ targetIds: 'notification.notifications.msg_department_required' })
    expect(problemsOf(form({ targetType: 'Editions', targetIds: [] }))).toEqual({ targetIds: 'notification.notifications.msg_edition_required' })
    expect(problemsOf(form({ targetType: 'Tenants', targetIds: [] }))).toEqual({ targetIds: 'notification.notifications.msg_tenant_required' })
    expect(problemsOf(form({ targetType: 'AllTenants', targetIds: [] }))).toEqual({})
    // 正整数 ID 不合法
    expect(problemsOf(form({
      targetType: 'User',
      targetIds: ['10086'],
    }))).toEqual({ targetIds: 'notification.notifications.msg_user_id_invalid' })
    expect(problemsOf(form({
      targetType: 'User',
      targetIds: [USER_A, ` ${USER_B.toUpperCase()} `],
    }))).toEqual({})
    // 角色、部门是选出来的，不核对格式
    expect(problemsOf(form({
      targetType: 'Role',
      targetIds: ['r1'],
    }))).toEqual({})
    expect(Object.keys(problemsOf(form({ title: '', targetType: 'Role', targetIds: [] })))).toEqual(['title', 'targetIds'])
  })

  it('新建只存草稿：去空白写 null、目标 ID 去重、时间转 ISO，全员时不带目标', () => {
    const startsAt = Date.parse('2026-11-01T00:00:00Z')
    expect(toCreateBody(form({
      title: ' 系统维护 ',
      content: ' ',
      icon: ' lucide:megaphone ',
      targetType: 'User',
      targetIds: [USER_A, ` ${USER_A} `, USER_B],
      startsAt,
    }))).toEqual({
      title: '系统维护',
      content: null,
      contentFormat: 'Markdown',
      notificationType: 'System',
      priority: 'Normal',
      targetType: 'User',
      targetIds: [USER_A, USER_B],
      deliveryChannels: ['InApp'],
      tenantAudience: 'AllUsers',
      icon: 'lucide:megaphone',
      link: null,
      businessType: null,
      businessId: null,
      needConfirm: false,
      isMandatory: false,
      isBanner: false,
      isPopup: false,
      startsAt: '2026-11-01T00:00:00.000Z',
      expiresAt: null,
      remark: null,
      publishImmediately: false,
    })
    expect(toCreateBody(form({
      targetType: 'All',
      targetIds: [USER_A],
    })).targetIds).toEqual([])
  })

  it('草稿回填表单带上原目标与时间；修改原样带回表单不暴露的业务字段、不带立即发布', () => {
    const detail: NotificationDetail = {
      id: 'n1',
      title: '演练',
      content: '# 标题',
      contentFormat: 'Markdown',
      notificationType: 'Emergency',
      priority: 'Urgent',
      icon: null,
      link: '/workbench',
      businessType: 'drill',
      businessId: 'd-1',
      deliveryChannels: ['Sms', 'InApp'],
      tenantAudience: 'AllUsers',
      targetType: 'Role',
      targetIds: ['r1', 'r2'],
      needConfirm: true,
      isMandatory: true,
      isBanner: false,
      isPopup: true,
      startsAt: null,
      expiresAt: '2026-12-31T16:00:00Z',
      isPublished: false,
      publishedAt: null,
      publisherId: null,
      recipientCount: 0,
      remark: '季度演练',
      createdAt: '2026-10-29T00:00:00Z',
      modifiedAt: null,
    }
    const filled = toNotificationForm(detail)
    expect(filled).toMatchObject({
      id: 'n1',
      targetType: 'Role',
      targetIds: ['r1', 'r2'],
      deliveryChannels: ['InApp', 'Sms'],
      icon: '',
      link: '/workbench',
      startsAt: null,
      expiresAt: Date.parse('2026-12-31T16:00:00Z'),
    })
    const body = toUpdateBody({ ...filled, id: 'n1' })
    expect(body).toMatchObject({
      id: 'n1',
      targetIds: ['r1', 'r2'],
      deliveryChannels: ['InApp', 'Sms'],
      businessType: 'drill',
      businessId: 'd-1',
      remark: '季度演练',
      expiresAt: '2026-12-31T16:00:00.000Z',
    })
    expect(body).not.toHaveProperty('publishImmediately')
  })
})

describe('通知公告投给租户', () => {
  it('全部租户不选对象，按套餐与指定租户要选；三档都算投给租户', () => {
    expect(needsTargets('AllTenants')).toBe(false)
    expect(needsTargets('Editions')).toBe(true)
    expect(needsTargets('Tenants')).toBe(true)
    expect([
      'AllTenants',
      'Editions',
      'Tenants',
      'All',
      'User',
    ].map(type => isTenantTarget(type as never))).toEqual([true, true, true, false, false])
  })

  it('投给租户的去掉机器人渠道、带上租户内接收人；全部租户不带目标', () => {
    expect(channelsFor('AllTenants', ['InApp', 'Bot', 'Email'])).toEqual(['InApp', 'Email'])
    expect(channelsFor('All', ['Bot'])).toEqual(['InApp', 'Bot'])
    expect(toCreateBody(form({
      targetType: 'AllTenants',
      targetIds: ['t1'],
      deliveryChannels: ['InApp', 'Bot'],
      tenantAudience: 'Admins',
    }))).toMatchObject({
      targetType: 'AllTenants',
      targetIds: [],
      deliveryChannels: ['InApp'],
      tenantAudience: 'Admins',
    })
    expect(toCreateBody(form({
      targetType: 'Tenants',
      targetIds: ['t1', ' t1 ', 't2'],
    }))).toMatchObject({
      targetIds: ['t1', 't2'],
      tenantAudience: 'AllUsers',
    })
    // 本租户内的目标不管租户内接收人，总写缺省
    expect(toCreateBody(form({
      targetType: 'All',
      tenantAudience: 'Admins',
    })).tenantAudience).toBe('AllUsers')
  })

  it('候选：套餐全部列出；租户只取生效的、名称后带租户 ID', async () => {
    const calls = stub(
      {
        items: [
          { id: 'e1', name: '企业版', code: 'enterprise' },
        ],
      },
      {
        items: [
          { id: 'g1', tenantId: 'contoso', name: '康托索' },
        ],
        total: 1,
        page: { index: 1, size: 500 },
      },
    )
    expect(await loadEditionOptions()).toEqual([
      { label: '企业版', value: 'e1' },
    ])
    expect(await loadTenantOptions()).toEqual([
      { label: '康托索（contoso）', value: 'g1' },
    ])
    expect(calls[0]).toMatchObject({ method: 'GET', url: '/api/editions' })
    expect(calls[1]).toMatchObject({
      method: 'POST',
      url: '/api/tenants:list',
      body: {
        filters: [
          { field: 'status', operator: 'eq', value: 'Active' },
        ],
      },
    })
  })

  it('租户投递按状态与页码分页取，「全部」不带状态；重投全部失败的', async () => {
    const calls = stub(
      {
        items: [],
        total: 0,
        page: { index: 1, size: 10 },
      },
      {
        items: [],
        total: 0,
        page: { index: 2, size: 10 },
      },
      { id: 'n1', tenantCount: 2 },
    )
    await loadTenantDeliveries('n1', 'All', 1)
    await loadTenantDeliveries('n1', 'Failed', 2)
    expect(await redeliverFailed('n1')).toBe(2)
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/notifications/n1:tenant-deliveries',
      body: {
        status: null,
        page: { index: 1, size: 10 },
      },
    })
    expect(calls[1]).toMatchObject({
      body: {
        status: 'Failed',
        page: { index: 2, size: 10 },
      },
    })
    expect(calls[2]).toMatchObject({
      method: 'POST',
      url: '/api/notifications/n1:redeliver',
      body: { tenantIds: null },
    })
  })
})

describe('通知公告的投递渠道', () => {
  it('站内信总在内、去重并按契约顺序排（站内信、邮件、短信、机器人）；缺省只有站内信', () => {
    expect(emptyNotificationForm().deliveryChannels).toEqual(['InApp'])
    expect(normalizeChannels(['Sms', 'Email', 'Sms'])).toEqual(['InApp', 'Email', 'Sms'])
    expect(normalizeChannels(['Bot', 'Sms'])).toEqual(['InApp', 'Sms', 'Bot'])
    expect(normalizeChannels([])).toEqual(['InApp'])
    expect(normalizeChannels(null)).toEqual(['InApp'])
    // 不认得的值不带上去
    expect(normalizeChannels(['Telegram'])).toEqual(['InApp'])
    // 表单里被取消的站内信在提交时补回（后端拒绝不含站内信的 NOTIFICATION_VALIDATION_010）
    expect(toCreateBody(form({
      deliveryChannels: ['Email'],
    })).deliveryChannels).toEqual(['InApp', 'Email'])
    expect(toCreateBody(form({
      deliveryChannels: ['InApp', 'Bot'],
    })).deliveryChannels).toEqual(['InApp', 'Bot'])
    expect(deliveryChannelLabel(t, 'Sms')).toBe('notification.notifications.channel_sms')
    expect(deliveryChannelLabel(t, 'Bot')).toBe('notification.notifications.channel_bot')
    expect(deliveryChannelLabel(t, 'InApp')).toBe('notification.notifications.channel_in_app')
  })
})

describe('通知公告的运营数据', () => {
  it('已读率取整，没有接收人时为 0；要求确认的才有「未确认」一档', () => {
    expect(readRate({ recipientCount: 3, readCount: 2 })).toBe(67)
    expect(readRate({ recipientCount: 0, readCount: 0 })).toBe(0)
    expect(recipientFilters(false)).toEqual(['Unread', 'Read', 'All'])
    expect(recipientFilters(true)).toEqual(['Unread', 'Read', 'Unconfirmed', 'All'])
  })

  it('催办的人数：只要求阅读的是未读，要求确认的是还没确认的（读了没确认也算）', () => {
    const stats = {
      recipientCount: 10,
      readCount: 7,
      unreadCount: 3,
      confirmedCount: 4,
    }
    expect(pendingRecipients({ ...stats, needConfirm: false })).toBe(3)
    expect(pendingRecipients({ ...stats, needConfirm: true })).toBe(6)
  })

  it('接收人按筛选与页码分页取', async () => {
    const calls = stub({
      items: [
        recipient(1),
      ],
      total: 1,
      page: { index: 2, size: 10 },
    })
    const page = await loadRecipients('n1', 'Unconfirmed', 2)
    expect(page.items).toHaveLength(1)
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/notifications/n1:recipients',
      body: {
        filter: 'Unconfirmed',
        page: { index: 2, size: 10 },
      },
    })
  })

  it('导出未读逐页取到上限为止，超出即标记截断', async () => {
    const pageOf = (start: number) => Array.from({ length: 500 }, (_, i) => recipient(start + i))
    const calls = stub(
      {
        items: pageOf(0),
        total: 1200,
        page: { index: 1, size: 500 },
      },
      {
        items: pageOf(500),
        total: 1200,
        page: { index: 2, size: 500 },
      },
    )
    const result = await loadUnreadForExport('n1')
    expect(result.rows).toHaveLength(EXPORT_LIMIT)
    expect(result.truncated).toBe(true)
    expect(calls.map(call => (call.body as { filter: string, page: { index: number } }).page.index)).toEqual([1, 2])
    expect(calls.every(call => (call.body as { filter: string }).filter === 'Unread')).toBe(true)
  })

  it('人数不足一页时只取一次、不截断', async () => {
    const calls = stub({
      items: [
        recipient(1),
        recipient(2),
      ],
      total: 2,
      page: { index: 1, size: 500 },
    })
    expect(await loadUnreadForExport('n1')).toMatchObject({ truncated: false })
    expect(calls).toHaveLength(1)
  })

  it('未读 CSV 带 BOM、CRLF，每格加引号并转义，显示名为空写 -', () => {
    const csv = unreadCsv(['用户名', '显示名', '收到时间'], [
      {
        ...recipient(1),
        userName: 'a"b',
        displayName: '',
      },
    ], value => value.slice(0, 10))
    expect(csv.charCodeAt(0)).toBe(0xFEFF)
    expect(csv.slice(1)).toBe('"用户名","显示名","收到时间"\r\n"a""b","-","2026-10-29"')
  })
})

describe('通知公告的目标候选', () => {
  it('角色取本侧启用的；部门树展平，停用的不列出但下级照常列', async () => {
    const node = (id: string, status: 'Active' | 'Disabled', children: unknown[] = []) => ({
      department: { id, name: `D-${id}`, status },
      children,
    })
    const calls = stub(
      {
        items: [
          { id: 'r1', name: '管理员', code: 'admin' },
        ],
        total: 1,
        page: { index: 1, size: 500 },
      },
      {
        items: [
          node('a', 'Active', [
            node('b', 'Disabled', [
              node('c', 'Active'),
            ]),
          ]),
        ],
      },
    )
    expect(await loadRoleOptions()).toEqual([
      { label: '管理员', value: 'r1' },
    ])
    expect(await loadDepartmentOptions()).toEqual([
      { label: 'D-a', value: 'a' },
      { label: 'D-c', value: 'c' },
    ])
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/roles:list',
      body: {
        filters: [
          { field: 'status', operator: 'eq', value: 'Active' },
        ],
      },
    })
    expect(calls[1]).toMatchObject({ method: 'GET', url: '/api/departments:tree' })
    expect(flattenDepartments([])).toEqual([])
  })
})

describe('通知包的枚举文案', () => {
  it('每个契约字面量有自己的文案键与语气', () => {
    expect(notificationTypeLabel(t, 'Emergency')).toBe('notification.notifications.type_emergency')
    expect(notificationTypeTone('Emergency')).toBe('danger')
    expect(notificationTypeTone('Todo')).toBe('neutral')
    expect(targetTypeLabel(t, 'Department')).toBe('notification.notifications.target_department')
    expect(targetTypeLabel(t, 'AllTenants')).toBe('notification.notifications.target_all_tenants')
    expect(targetTypeLabel(t, 'Editions')).toBe('notification.notifications.target_editions')
    expect(targetTypeLabel(t, 'Tenants')).toBe('notification.notifications.target_tenants')
    expect(tenantAudienceLabel(t, 'Admins')).toBe('notification.notifications.audience_admins')
    expect(tenantDeliveryStatusLabel(t, 'Withdrawing')).toBe('notification.notifications.delivery_withdrawing')
    expect(tenantDeliveryStatusTone('Failed')).toBe('danger')
    expect(tenantDeliveryStatusTone('Withdrawn')).toBe('neutral')
    expect(priorityLabel(t, 'Urgent')).toBe('notification.notifications.priority_urgent')
    expect(contentFormatLabel(t, 'Html')).toBe('notification.notifications.format_html')
  })
})
