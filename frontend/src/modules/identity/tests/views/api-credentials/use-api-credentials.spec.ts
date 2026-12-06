import { afterEach, describe, expect, it, vi } from 'vitest'
import { firstFailure, modeLabel, quotaText, rateLimitProblems, setRateLimit } from '@/modules/identity/views/api-credentials/use-api-credentials'

const ops = vi.hoisted(() => ({
  setRateLimit: vi.fn(),
}))

vi.mock('~/contracts', async importOriginal => ({
  ...await importOriginal<typeof import('~/contracts')>(),
  apiCredentials: ops,
}))

afterEach(() => {
  vi.clearAllMocks()
})

/** 把键与参数原样写出来，便于断言选了哪条文案 */
function t(key: string, values?: Record<string, unknown>) {
  return values
    ? `${key}${JSON.stringify(values)}`
    : key
}

describe('开放接口凭证的额度', () => {
  it('单独设的额度写出次数与周期，其余写取法', () => {
    expect(quotaText({ rateLimitMode: 'Custom', rateLimitPermits: 100, rateLimitPeriodSeconds: 60 }, t))
      .toBe('identity.api_credentials.quota_text{"permits":100,"seconds":60}')
    expect(quotaText({ rateLimitMode: 'Default', rateLimitPermits: null, rateLimitPeriodSeconds: null }, t))
      .toBe('identity.api_credentials.mode_default')
    expect(quotaText({ rateLimitMode: 'Unlimited' }, t)).toBe(modeLabel('Unlimited', t))
  })

  it('只有单独设才带次数与周期，其余取法不带', async () => {
    ops.setRateLimit.mockResolvedValue({
      succeeded: ['a'],
      failed: [],
    })
    await setRateLimit(['a'], 'Custom', 5, 60)
    await setRateLimit(['a', 'b'], 'Unlimited', 5, 60)
    expect(ops.setRateLimit.mock.calls).toEqual([
      [
        {
          ids: ['a'],
          mode: 'Custom',
          permits: 5,
          periodSeconds: 60,
        },
      ],
      [
        {
          ids: ['a', 'b'],
          mode: 'Unlimited',
        },
      ],
    ])
  })

  it('单独设额度时次数与周期都要填，报在各自的字段上；其余取法不查', () => {
    const problemsOf = (form: Parameters<typeof rateLimitProblems>[1]) =>
      Object.fromEntries(Object.entries(rateLimitProblems(t, form)).filter(([, message]) => message))
    expect(problemsOf({ mode: 'Custom', permits: null, periodSeconds: null })).toEqual({
      permits: 'common.messages.field_required{"field":"identity.api_credentials.field_permits"}',
      periodSeconds: 'common.messages.field_required{"field":"identity.api_credentials.field_period"}',
    })
    expect(problemsOf({ mode: 'Custom', permits: 5, periodSeconds: null })).toEqual({
      periodSeconds: 'common.messages.field_required{"field":"identity.api_credentials.field_period"}',
    })
    expect(problemsOf({ mode: 'Custom', permits: 5, periodSeconds: 60 })).toEqual({})
    expect(problemsOf({ mode: 'Default', permits: null, periodSeconds: null })).toEqual({})
  })

  it('批量结果取第一条失败的原因，全成功为空', () => {
    expect(firstFailure({
      succeeded: ['a'],
      failed: [],
    })).toBeNull()
    expect(firstFailure({
      succeeded: [],
      failed: [
        { id: 'b', code: 'IDENTITY_NOTFOUND_003', message: '凭证不存在或无权操作。' },
        { id: 'c', code: 'IDENTITY_NOTFOUND_003', message: '另一条' },
      ],
    })).toBe('凭证不存在或无权操作。')
  })
})
