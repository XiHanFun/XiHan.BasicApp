import type { RouteDef } from '~/request/client'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError, buildRequest, configureRequest, DEFAULT_TIMEOUT_MS, downloadEndpoint, ErrorCodes, invoke, uploadForm } from '~/request/client'

const create: RouteDef = {
  method: 'POST',
  template: '/api/users',
  path: [],
  query: [],
  success: 201,
}
const get: RouteDef = {
  method: 'GET',
  template: '/api/users/{id}',
  path: ['id'],
  query: [],
  success: 200,
}
const list: RouteDef = {
  method: 'POST',
  template: '/api/users:list',
  path: [],
  query: [],
  success: 200,
}

function problem(status: number, body: object): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  })
}

describe('buildRequest', () => {
  it('fills path parameters and moves the rest of a GET into the query string', () => {
    configureRequest({ baseUrl: '' })
    const { url, body } = buildRequest('users.get', get, {
      id: 'u-1',
      keyword: 'a b',
      tags: ['x', 'y'],
    })
    expect(url).toBe('/api/users/u-1?keyword=a+b&tags=x&tags=y')
    expect(body).toBeUndefined()
  })

  it('sends the whole request as the JSON body for POST', () => {
    configureRequest({ baseUrl: 'https://api.example' })
    const { url, body } = buildRequest('users.list', list, {
      page: { index: 1, size: 20 },
      keyword: 'x',
    })
    expect(url).toBe('https://api.example/api/users:list')
    expect(JSON.parse(body!)).toEqual({
      page: { index: 1, size: 20 },
      keyword: 'x',
    })
  })

  it('rejects a missing path parameter', () => {
    expect(() => buildRequest('users.get', get, {})).toThrow(/'users.get'.*path parameter 'id'/)
  })
})

describe('invoke', () => {
  it('puts the token, locale and traceparent on the request and returns the JSON body', async () => {
    const fetchMock = vi.fn(async (_url: RequestInfo | URL, init?: RequestInit) => {
      const headers = init!.headers as Record<string, string>
      expect(headers.Authorization).toBe('Bearer t-1')
      expect(headers['Accept-Language']).toBe('zh-CN')
      expect(headers.traceparent).toMatch(/^00-[0-9a-f]{32}-[0-9a-f]{16}-01$/)
      expect(headers['Content-Type']).toBe('application/json')
      return new Response(JSON.stringify({ id: 'u-1', userName: 'alice' }), {
        status: 201,
        headers: { 'Content-Type': 'application/json' },
      })
    })
    configureRequest({
      baseUrl: '',
      fetch: fetchMock as unknown as typeof fetch,
      getToken: () => 't-1',
      getLocale: () => 'zh-CN',
    })
    const user = await invoke<{ userName: string }, { id: string, userName: string }>('users.create', create, { userName: 'alice' })
    expect(user).toEqual({ id: 'u-1', userName: 'alice' })
    expect(fetchMock).toHaveBeenCalledOnce()
  })

  it('unpacks Problem Details into ApiError with field errors', async () => {
    configureRequest({
      baseUrl: '',
      fetch: (async () => problem(400, {
        type: 'urn:xihan:error:KERNEL_VALIDATION_003',
        title: 'VALIDATION',
        status: 400,
        detail: '请求不合法。',
        code: 'KERNEL_VALIDATION_003',
        traceId: 'abc',
        errors: {
          userName: ['长度必须 >= 3'],
          displayName: ['必填'],
        },
      })) as unknown as typeof fetch,
      getToken: () => null,
    })
    const error = (await invoke('users.create', create, { userName: 'a' }).then(() => null, (e: unknown) => e)) as ApiError
    expect(error).toBeInstanceOf(ApiError)
    expect(error.code).toBe('KERNEL_VALIDATION_003')
    // 页面直接把 message 给用户看，错误码不进去
    expect(error.message).toBe('请求不合法。')
    expect(error.detail).toBe('请求不合法。')
    expect(error.status).toBe(400)
    expect(error.kind).toBe('VALIDATION')
    expect(error.traceId).toBe('abc')
    expect(error.hasFieldErrors).toBe(true)
    expect(error.fieldError('userName')).toBe('长度必须 >= 3')
    expect(error.fieldError('email')).toBeUndefined()
  })

  it('refreshes once on SECURITY_DENIED_001 and replays with the new token', async () => {
    const seen: string[] = []
    const fetchMock = vi.fn(async (_url: RequestInfo | URL, init?: RequestInit) => {
      const auth = (init!.headers as Record<string, string>).Authorization ?? 'none'
      seen.push(auth)
      return auth === 'Bearer fresh'
        ? new Response(JSON.stringify({ ok: true }), { status: 200 })
        : problem(401, { code: 'SECURITY_DENIED_001', status: 401, detail: 'auth' })
    })
    const onUnauthenticated = vi.fn(async () => 'fresh')
    configureRequest({
      baseUrl: '',
      fetch: fetchMock as unknown as typeof fetch,
      getToken: () => 'stale',
      hooks: { onUnauthenticated },
    })
    const result = await invoke<object, { ok: boolean }>('users.list', list, {})
    expect(result).toEqual({ ok: true })
    expect(seen).toEqual(['Bearer stale', 'Bearer fresh'])
    expect(onUnauthenticated).toHaveBeenCalledOnce()
  })

  it('treats a rejected access token (SECURITY_DENIED_003, e.g. expired) like unauthenticated: refresh once, then replay', async () => {
    const seen: string[] = []
    const fetchMock = vi.fn(async (_url: RequestInfo | URL, init?: RequestInit) => {
      const auth = (init!.headers as Record<string, string>).Authorization ?? 'none'
      seen.push(auth)
      return auth === 'Bearer fresh'
        ? new Response(JSON.stringify({ ok: true }), { status: 200 })
        : problem(403, { code: 'SECURITY_DENIED_003', status: 403, detail: 'expired' })
    })
    const onUnauthenticated = vi.fn(async () => 'fresh')
    configureRequest({
      baseUrl: '',
      fetch: fetchMock as unknown as typeof fetch,
      getToken: () => 'expired',
      hooks: { onUnauthenticated },
    })
    expect(await invoke<object, { ok: boolean }>('users.list', list, {})).toEqual({ ok: true })
    expect(seen).toEqual(['Bearer expired', 'Bearer fresh'])

    // 刷新也换不回令牌：钩子返回 null（由它清会话回登录页），原错误照常抛出
    onUnauthenticated.mockResolvedValueOnce(null as unknown as string)
    await expect(invoke('users.list', list, {})).rejects.toMatchObject({ code: 'SECURITY_DENIED_003' })
  })

  it('sends anonymous calls without a token and never refreshes them', async () => {
    const fetchMock = vi.fn(async (_url: RequestInfo | URL, init?: RequestInit) => {
      expect((init!.headers as Record<string, string>).Authorization).toBeUndefined()
      return problem(401, { code: 'SECURITY_DENIED_001', status: 401, detail: 'auth' })
    })
    const onUnauthenticated = vi.fn(async () => 'fresh')
    configureRequest({
      baseUrl: '',
      fetch: fetchMock as unknown as typeof fetch,
      getToken: () => 'stale',
      hooks: { onUnauthenticated },
    })
    await expect(invoke('auth.login', list, {}, { anonymous: true })).rejects.toMatchObject({ code: 'SECURITY_DENIED_001' })
    expect(fetchMock).toHaveBeenCalledOnce()
    expect(onUnauthenticated).not.toHaveBeenCalled()
  })

  it('invokes the session hook on IDENTITY_DENIED_001 and still throws', async () => {
    const onSessionInvalid = vi.fn()
    configureRequest({
      baseUrl: '',
      fetch: (async () => problem(403, { code: 'IDENTITY_DENIED_001', status: 403, detail: 'revoked' })) as unknown as typeof fetch,
      getToken: () => 't',
      hooks: { onSessionInvalid },
    })
    await expect(invoke('users.list', list, {})).rejects.toMatchObject({ code: 'IDENTITY_DENIED_001' })
    expect(onSessionInvalid).toHaveBeenCalledOnce()
  })

  it('invokes the sign-in IP hook on IDENTITY_DENIED_030, also when the refresh is refused, but not for the sign-in itself', async () => {
    const onLoginIpDenied = vi.fn()
    const onSessionInvalid = vi.fn()
    configureRequest({
      baseUrl: '',
      fetch: (async () => problem(403, { code: 'IDENTITY_DENIED_030', status: 403, detail: 'not in the list' })) as unknown as typeof fetch,
      getToken: () => 't',
      hooks: { onLoginIpDenied, onSessionInvalid },
    })
    await expect(invoke('users.list', list, {})).rejects.toMatchObject({ code: 'IDENTITY_DENIED_030' })
    expect(onLoginIpDenied).toHaveBeenCalledTimes(1)
    await expect(invoke('auth.refresh', list, {}, { anonymous: true })).rejects.toMatchObject({ code: 'IDENTITY_DENIED_030' })
    expect(onLoginIpDenied).toHaveBeenCalledTimes(2)
    // 登录被拒由登录页自己显示
    await expect(invoke('auth.login', list, {}, { anonymous: true })).rejects.toMatchObject({ code: 'IDENTITY_DENIED_030' })
    expect(onLoginIpDenied).toHaveBeenCalledTimes(2)
    expect(onSessionInvalid).not.toHaveBeenCalled()
  })

  it('invokes the lock hook on IDENTITY_DENIED_002 and still throws', async () => {
    const onLocked = vi.fn()
    configureRequest({
      baseUrl: '',
      fetch: (async () => problem(403, { code: 'IDENTITY_DENIED_002', status: 403, detail: 'locked' })) as unknown as typeof fetch,
      getToken: () => 't',
      hooks: { onLocked },
    })
    await expect(invoke('users.list', list, {})).rejects.toMatchObject({ code: 'IDENTITY_DENIED_002' })
    expect(onLocked).toHaveBeenCalledOnce()
  })

  it('invokes the maintenance hook while the database is upgraded or the kernel is not serving, and still throws', async () => {
    const onMaintenance = vi.fn()
    let code = 'RUNTIME_UNAVAILABLE_003'
    configureRequest({
      baseUrl: '',
      fetch: (async () => problem(503, { code, status: 503, detail: 'upgrading' })) as unknown as typeof fetch,
      getToken: () => 't',
      hooks: { onMaintenance },
    })
    await expect(invoke('users.list', list, {})).rejects.toMatchObject({ code: 'RUNTIME_UNAVAILABLE_003' })
    code = 'KERNEL_UNAVAILABLE_001'
    await expect(invoke('users.list', list, {})).rejects.toMatchObject({ code: 'KERNEL_UNAVAILABLE_001' })
    code = 'KERNEL_UNEXPECTED_001'
    await expect(invoke('users.list', list, {})).rejects.toMatchObject({ code: 'KERNEL_UNEXPECTED_001' })
    expect(onMaintenance).toHaveBeenCalledTimes(2)
  })
})

describe('invoke step-up', () => {
  /** 二次验证的质询：401、错误码、详情与 RFC 9470 的 WWW-Authenticate */
  function stepUpRequired(maxAge = 300, code: string | undefined = 'SECURITY_DENIED_007'): Response {
    return new Response(JSON.stringify({
      code,
      status: 401,
      detail: 'verify again',
      details: { maxAge },
    }), {
      status: 401,
      headers: {
        'Content-Type': 'application/problem+json',
        'WWW-Authenticate': `Bearer error="insufficient_user_authentication", max_age="${maxAge}"`,
      },
    })
  }

  /** 拿新令牌即成功、拿旧令牌即要求二次验证的后端 */
  function stepUpBackend(seen: string[]) {
    return vi.fn(async (_url: RequestInfo | URL, init?: RequestInit) => {
      const auth = (init!.headers as Record<string, string>).Authorization ?? 'none'
      seen.push(auth)
      return auth === 'Bearer stepped'
        ? new Response(JSON.stringify({ ok: true }), { status: 200 })
        : stepUpRequired()
    })
  }

  it('asks for a step-up on SECURITY_DENIED_007 and replays the call with the token it returns', async () => {
    const seen: string[] = []
    const onStepUpRequired = vi.fn(async (error: ApiError) => {
      expect(error).toMatchObject({
        code: 'SECURITY_DENIED_007',
        status: 401,
        details: { maxAge: 300 },
      })
      return 'stepped'
    })
    const onUnauthenticated = vi.fn(async () => 'fresh')
    configureRequest({
      baseUrl: '',
      fetch: stepUpBackend(seen) as unknown as typeof fetch,
      getToken: () => 'stale',
      hooks: { onStepUpRequired, onUnauthenticated },
    })
    expect(await invoke<object, { ok: boolean }>('users.reset-password', create, {})).toEqual({ ok: true })
    expect(seen).toEqual(['Bearer stale', 'Bearer stepped'])
    expect(onStepUpRequired).toHaveBeenCalledOnce()
    expect(onUnauthenticated).not.toHaveBeenCalled()
  })

  it('recognizes the insufficient_user_authentication challenge even without the error code', async () => {
    const seen: string[] = []
    const fetchMock = vi.fn(async (_url: RequestInfo | URL, init?: RequestInit) => {
      const auth = (init!.headers as Record<string, string>).Authorization ?? 'none'
      seen.push(auth)
      return auth === 'Bearer stepped'
        ? new Response(JSON.stringify({ ok: true }), { status: 200 })
        : stepUpRequired(60, undefined)
    })
    const onStepUpRequired = vi.fn(async () => 'stepped')
    configureRequest({
      baseUrl: '',
      fetch: fetchMock as unknown as typeof fetch,
      getToken: () => 'stale',
      hooks: { onStepUpRequired },
    })
    expect(await invoke<object, { ok: boolean }>('users.create', create, {})).toEqual({ ok: true })
    expect(seen).toEqual(['Bearer stale', 'Bearer stepped'])
    expect(onStepUpRequired).toHaveBeenCalledOnce()
  })

  it('shares one step-up among concurrent calls and replays them all once it passes', async () => {
    const seen: string[] = []
    let pass: (token: string | null) => void = () => {}
    const onStepUpRequired = vi.fn(() => new Promise<string | null>((resolve) => {
      pass = resolve
    }))
    configureRequest({
      baseUrl: '',
      fetch: stepUpBackend(seen) as unknown as typeof fetch,
      getToken: () => 'stale',
      hooks: { onStepUpRequired },
    })
    const calls = Promise.all([
      invoke<object, { ok: boolean }>('users.reset-password', create, {}),
      invoke<object, { ok: boolean }>('tenants.delete', create, {}),
      invoke<object, { ok: boolean }>('oauth-apps.create', create, {}),
    ])
    await vi.waitFor(() => expect(seen).toHaveLength(3))
    await vi.waitFor(() => expect(onStepUpRequired).toHaveBeenCalledOnce())
    pass('stepped')
    expect(await calls).toEqual([
      { ok: true },
      { ok: true },
      { ok: true },
    ])
    expect(onStepUpRequired).toHaveBeenCalledOnce()
    expect(seen.filter(auth => auth === 'Bearer stepped')).toHaveLength(3)

    // 下一轮再撞上要求即再问一次（上一轮的单飞已结束）
    const next = invoke<object, { ok: boolean }>('users.reset-password', create, {})
    await vi.waitFor(() => expect(onStepUpRequired).toHaveBeenCalledTimes(2))
    pass('stepped')
    expect(await next).toEqual({ ok: true })
  })

  it('ends the call with the original error when the step-up is cancelled, and never loops on a second challenge', async () => {
    const seen: string[] = []
    const onStepUpRequired = vi.fn(async (): Promise<string | null> => null)
    configureRequest({
      baseUrl: '',
      fetch: stepUpBackend(seen) as unknown as typeof fetch,
      getToken: () => 'stale',
      hooks: { onStepUpRequired },
    })
    await expect(invoke('users.reset-password', create, {})).rejects.toMatchObject({ code: 'SECURITY_DENIED_007', status: 401 })
    expect(seen).toEqual(['Bearer stale'])

    // 换发的令牌仍不满足（规则在这期间又收紧了）：原样抛出，不再弹第二次
    onStepUpRequired.mockResolvedValueOnce('still-stale')
    await expect(invoke('users.reset-password', create, {})).rejects.toMatchObject({ code: 'SECURITY_DENIED_007' })
    expect(onStepUpRequired).toHaveBeenCalledTimes(2)
    expect(seen).toEqual(['Bearer stale', 'Bearer stale', 'Bearer still-stale'])
  })

  it('never asks anonymous calls for a step-up', async () => {
    const onStepUpRequired = vi.fn(async () => 'stepped')
    configureRequest({
      baseUrl: '',
      fetch: (async () => stepUpRequired()) as unknown as typeof fetch,
      getToken: () => 'stale',
      hooks: { onStepUpRequired },
    })
    await expect(invoke('auth.login', create, {}, { anonymous: true })).rejects.toMatchObject({ code: 'SECURITY_DENIED_007' })
    expect(onStepUpRequired).not.toHaveBeenCalled()
  })

  it('explains SECURITY_DENIED_008 with the front-end message and does not ask for a step-up', async () => {
    const onStepUpRequired = vi.fn(async () => 'stepped')
    configureRequest({
      baseUrl: '',
      fetch: (async () => problem(403, {
        code: 'SECURITY_DENIED_008',
        status: 403,
        detail: 'delegated',
        traceId: 'trace-1',
      })) as unknown as typeof fetch,
      getToken: () => 'impersonating',
      getStepUpDelegatedMessage: () => 'Stop impersonating first.',
      hooks: { onStepUpRequired },
    })
    const error = await invoke('users.reset-password', create, {}).catch((e: unknown) => e)
    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({
      code: 'SECURITY_DENIED_008',
      status: 403,
      message: 'Stop impersonating first.',
      traceId: 'trace-1',
    })
    expect(onStepUpRequired).not.toHaveBeenCalled()
    configureRequest({ getStepUpDelegatedMessage: undefined })
  })

  it('treats an exhausted step-up (IDENTITY_DENIED_025) like an invalid session', async () => {
    const onSessionInvalid = vi.fn()
    configureRequest({
      baseUrl: '',
      fetch: (async () => problem(403, { code: 'IDENTITY_DENIED_025', status: 403, detail: 'revoked' })) as unknown as typeof fetch,
      getToken: () => 't',
      hooks: { onSessionInvalid },
    })
    await expect(invoke('auth.step-up', create, {})).rejects.toMatchObject({ code: 'IDENTITY_DENIED_025' })
    expect(onSessionInvalid).toHaveBeenCalledOnce()
  })
})

describe('invoke deadline', () => {
  /** 不回应、只在被中止时以中止原因拒绝的 fetch：模拟后端挂死 */
  function hangingFetch() {
    return vi.fn((_url: RequestInfo | URL, init?: RequestInit) => new Promise<Response>((_resolve, reject) => {
      init!.signal!.addEventListener('abort', () => reject(init!.signal!.reason), { once: true })
    }))
  }

  afterEach(() => {
    vi.useRealTimers()
    configureRequest({ timeoutMs: undefined, getTimeoutMessage: undefined })
  })

  it('writes the deadline into xihan-deadline: the configured timeout, or the per-call one, from now', async () => {
    vi.useFakeTimers({
      now: new Date('2026-11-21T08:00:00Z'),
      toFake: ['Date', 'setTimeout', 'clearTimeout'],
    })
    const deadlines: (string | undefined)[] = []
    configureRequest({
      baseUrl: '',
      fetch: (async (_url: RequestInfo | URL, init?: RequestInit) => {
        deadlines.push((init!.headers as Record<string, string>)['xihan-deadline'])
        return new Response('{}', { status: 200 })
      }) as unknown as typeof fetch,
      getToken: () => 't',
    })

    await invoke('users.list', list, {})
    configureRequest({ timeoutMs: 5_000 })
    await invoke('users.list', list, {})
    await invoke('users.list', list, {}, { timeoutMs: 300_000 })
    await invoke('users.list', list, {}, { timeoutMs: 0 })

    expect(deadlines).toEqual([
      new Date(Date.parse('2026-11-21T08:00:00Z') + DEFAULT_TIMEOUT_MS).toISOString(),
      '2026-11-21T08:00:05.000Z',
      '2026-11-21T08:05:00.000Z',
      undefined,
    ])
  })

  it('aborts a call that outlives its deadline and reports it with the backend timeout code', async () => {
    vi.useFakeTimers({
      toFake: ['setTimeout', 'clearTimeout'],
    })
    const fetchMock = hangingFetch()
    configureRequest({
      baseUrl: '',
      fetch: fetchMock as unknown as typeof fetch,
      getToken: () => 't',
      timeoutMs: 1_000,
      getTimeoutMessage: () => '请求超时',
    })

    const call = invoke('users.list', list, {})
    const settled = expect(call).rejects.toMatchObject({ name: 'ApiError', code: 'KERNEL_TIMEOUT_001', message: '请求超时' })
    // 截止时间到了还在宽限期里：后端可能正在回超时，前端不抢先中止
    await vi.advanceTimersByTimeAsync(1_000)
    expect(fetchMock.mock.calls[0]![1]!.signal!.aborted).toBe(false)
    await vi.advanceTimersByTimeAsync(5_000)
    await settled
  })

  it('passes a caller abort through as it is, not as a timeout', async () => {
    configureRequest({
      baseUrl: '',
      fetch: hangingFetch() as unknown as typeof fetch,
      getToken: () => 't',
    })
    const controller = new AbortController()

    const call = invoke('users.list', list, {}, { signal: controller.signal })
    controller.abort(new DOMException('left the page', 'AbortError'))

    const error = await call.catch((reason: unknown) => reason)
    expect(error).not.toBeInstanceOf(ApiError)
    expect(error).toMatchObject({ name: 'AbortError', message: 'left the page' })
  })
})

describe('downloadEndpoint', () => {
  it('sends the token to the plain endpoint and returns the content with the file name', async () => {
    const fetchMock = vi.fn(async (url: RequestInfo | URL, init?: RequestInit) => {
      expect(String(url)).toBe('https://api.example/api/codegen-histories/h-1/package')
      expect((init!.headers as Record<string, string>).Authorization).toBe('Bearer t-1')
      return new Response(new Uint8Array([80, 75]), {
        status: 200,
        headers: { 'Content-Type': 'application/zip', 'Content-Disposition': 'attachment; filename="x.zip"; filename*=UTF-8\'\'%E5%95%86%E5%93%81.zip' },
      })
    })
    configureRequest({
      baseUrl: 'https://api.example',
      fetch: fetchMock as unknown as typeof fetch,
      getToken: () => 't-1',
    })
    const file = await downloadEndpoint('/api/codegen-histories/h-1/package')
    expect(file.fileName).toBe('商品.zip')
    expect(file.blob.size).toBe(2)
  })

  it('throws the problem as an ApiError', async () => {
    configureRequest({
      baseUrl: '',
      fetch: (async () => problem(404, { code: 'CODEGENERATION_NOTFOUND_005', status: 404, detail: 'gone' })) as unknown as typeof fetch,
      getToken: () => 't',
    })
    await expect(downloadEndpoint('/api/codegen-histories/h-2/package')).rejects.toMatchObject({ code: 'CODEGENERATION_NOTFOUND_005' })
  })
})

describe('uploadForm 的取消', () => {
  /** XMLHttpRequest 替身：记下发出的请求，由用例决定怎么答复 */
  class FakeXhr {
    static sent: FakeXhr[] = []
    upload: { onprogress?: (event: ProgressEvent) => void } = {}
    status = 0
    responseText = ''
    aborted = false
    onload?: () => void
    onerror?: () => void
    onabort?: () => void
    onloadend?: () => void
    headers: Record<string, string> = {}
    open() {}
    setRequestHeader(name: string, value: string) {
      this.headers[name] = value
    }

    getResponseHeader() {
      return 'application/json'
    }

    send() {
      FakeXhr.sent.push(this)
    }

    abort() {
      this.aborted = true
      this.onabort?.()
      this.onloadend?.()
    }

    /** 服务端答复 */
    respond(status: number, body: object) {
      this.status = status
      this.responseText = JSON.stringify(body)
      this.onload?.()
      this.onloadend?.()
    }
  }

  beforeEach(() => {
    FakeXhr.sent = []
    vi.stubGlobal('XMLHttpRequest', FakeXhr)
    configureRequest({
      baseUrl: '',
      getToken: () => 't-1',
    })
  })

  it('开始之前就取消了：不发请求，按取消失败', async () => {
    const abort = new AbortController()
    abort.abort()

    await expect(uploadForm('/api/files/upload', new FormData(), { signal: abort.signal })).rejects.toMatchObject({ name: 'AbortError' })
    expect(FakeXhr.sent).toHaveLength(0)
  })

  it('换令牌期间取消：不再重传', async () => {
    const abort = new AbortController()
    configureRequest({
      baseUrl: '',
      getToken: () => 't-1',
      hooks: {
        onUnauthenticated: async () => {
          abort.abort()
          return 't-2'
        },
      },
    })

    const uploading = uploadForm('/api/files/upload', new FormData(), { signal: abort.signal })
    FakeXhr.sent[0]!.respond(401, { code: ErrorCodes.unauthenticated, status: 401 })

    await expect(uploading).rejects.toMatchObject({ name: 'AbortError' })
    expect(FakeXhr.sent).toHaveLength(1)
  })

  it('传到一半取消：中止那次请求；传完后再取消不碰已结束的请求', async () => {
    const midway = new AbortController()
    const uploading = uploadForm('/api/files/upload', new FormData(), { signal: midway.signal })
    midway.abort()
    await expect(uploading).rejects.toMatchObject({ name: 'AbortError' })
    expect(FakeXhr.sent[0]!.aborted).toBe(true)

    const late = new AbortController()
    const done = uploadForm('/api/files/upload', new FormData(), { signal: late.signal })
    FakeXhr.sent[1]!.respond(201, { id: 'f-1' })
    await expect(done).resolves.toEqual({ id: 'f-1' })
    late.abort()
    expect(FakeXhr.sent[1]!.aborted).toBe(false)
  })
})
