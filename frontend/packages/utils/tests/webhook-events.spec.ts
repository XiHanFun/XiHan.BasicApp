import { describe, expect, it } from 'vitest'
import { webhookEventLabels, webhookEventNamesText, webhookEventTypesHint } from '~/utils'

const CATALOG = [
  { type: 'basicapp.identity.user-created', name: '用户已创建' },
  { type: 'basicapp.tenancy.tenant-created', name: '租户已开通' },
]

describe('订阅事件的显示名', () => {
  it('按订阅里的顺序换成名称，主题作悬停提示', () => {
    const labels = webhookEventLabels(['basicapp.tenancy.tenant-created', 'basicapp.identity.user-created'], CATALOG)
    expect(labels).toEqual([
      { type: 'basicapp.tenancy.tenant-created', name: '租户已开通', named: true },
      { type: 'basicapp.identity.user-created', name: '用户已创建', named: true },
    ])
    expect(webhookEventNamesText(labels)).toBe('租户已开通, 用户已创建')
    expect(webhookEventTypesHint(labels)).toBe('basicapp.tenancy.tenant-created\nbasicapp.identity.user-created')
  })

  it('目录里没有的主题（事件已下线）照旧显示主题', () => {
    const labels = webhookEventLabels(['basicapp.identity.user-created', 'basicapp.crm.retired'], CATALOG)
    expect(labels[1]).toEqual({ type: 'basicapp.crm.retired', name: 'basicapp.crm.retired', named: false })
    expect(webhookEventNamesText(labels)).toBe('用户已创建, basicapp.crm.retired')
    expect(webhookEventTypesHint(labels)).toBe('basicapp.identity.user-created\nbasicapp.crm.retired')
  })

  it('目录还没取回时显示主题、不出悬停提示', () => {
    const labels = webhookEventLabels(['basicapp.identity.user-created'], [])
    expect(webhookEventNamesText(labels)).toBe('basicapp.identity.user-created')
    expect(webhookEventTypesHint(labels)).toBe('')
    expect(webhookEventLabels([], CATALOG)).toEqual([])
  })
})
