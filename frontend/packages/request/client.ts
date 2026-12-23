/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { ApiError, parseProblem } from './problem'

/**
 * 运行时客户端只做四件事：按路由表拼请求、放头（Authorization、Accept-Language、traceparent、可选 xihan-deadline）、
 * 把 Problem Details 解包成 `ApiError`、按错误码触发刷新令牌、二次验证与锁屏钩子。生成的 operations.ts 把路由与类型交到这里
 */
export interface RouteDef {
  readonly method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'
  readonly template: string
  /** 从请求里取出写进路由模板的字段名 */
  readonly path: readonly string[]
  /** 从请求里取出写进查询串的字段名（GET / DELETE 的其余标量字段也进查询串） */
  readonly query: readonly string[]
  /** 成功状态码：create 201，其余 200 */
  readonly success: number
}

export interface CallOptions {
  signal?: AbortSignal
  headers?: Record<string, string>
  /** 截止时间，写进 xihan-deadline（RFC 3339，UTC）；给了即以它为准，不再按超时推 */
  deadline?: Date
  /** 本次调用的超时（毫秒）：缺省取 `RequestConfig.timeoutMs`，再缺省是 `DEFAULT_TIMEOUT_MS`；0 表示不设截止时间 */
  timeoutMs?: number
  /** 覆盖本次调用的区域 */
  locale?: string
  /** 匿名调用（登录、刷新令牌）：不带 Authorization，未认证也不走刷新钩子 */
  anonymous?: boolean
}

export interface RequestHooks {
  /** 未认证（SECURITY_DENIED_001）或访问令牌被拒（SECURITY_DENIED_003：过期、签名不符）：返回新令牌则重放一次，返回 null 即登出 */
  onUnauthenticated?: () => Promise<string | null>
  /** 会话已吊销或过期（IDENTITY_DENIED_001，或二次验证连错用完 IDENTITY_DENIED_025）：刷新令牌同样失效，清会话回登录页 */
  onSessionInvalid?: (error: ApiError) => void
  /** 来源地址不在账号的登录 IP 白名单里（IDENTITY_DENIED_030，含续签被拒）：会话还在，但这个地址用不了，清本机会话回登录页并说明原因 */
  onLoginIpDenied?: (error: ApiError) => void
  /**
   * 敏感操作要求最近验证过身份（SECURITY_DENIED_007，401 带 insufficient_user_authentication 质询）：
   * 弹验证框，通过即返回换发的访问令牌、原调用以它重放一次（截止时间重新算），取消返回 null、原调用以这个错误结束
   * 并发撞上的几个调用共用一次（单飞），通过后一起重放
   */
  onStepUpRequired?: (error: ApiError) => Promise<string | null>
  /** 会话锁定（IDENTITY_DENIED_002）：拉起锁屏 */
  onLocked?: (error: ApiError) => void
  /** 暂时不可用：别的节点在升级共享库（RUNTIME_UNAVAILABLE_003），或内核还没就绪 / 正在停机（KERNEL_UNAVAILABLE_001） */
  onMaintenance?: (error: ApiError) => void
}

export interface RequestConfig {
  /** 请求前缀；留空即同源 */
  baseUrl?: string
  getToken?: () => string | null
  getLocale?: () => string
  fetch?: typeof fetch
  hooks?: RequestHooks
  /** 普通调用的超时（毫秒），缺省 `DEFAULT_TIMEOUT_MS` */
  timeoutMs?: number
  /** 前端自己中止超时调用时给用户看的文案（后端没来得及回本地化正文） */
  getTimeoutMessage?: () => string
  /** 模仿状态下调敏感操作（SECURITY_DENIED_008）时给用户看的文案：换掉后端的正文，带上该怎么办 */
  getStepUpDelegatedMessage?: () => string
}

/**
 * 普通调用缺省的超时
 * 截止时间写进 xihan-deadline，后端到点取消调用并回 `KERNEL_TIMEOUT_001`
 */
export const DEFAULT_TIMEOUT_MS = 60_000

/**
 * 跑得久的调用用的超时
 * 调模型（知识库导入、问答、连通测试、助手回复）、生成代码、随文件大小增长的存储操作（合并分片、跨存储复制、校验）、重试升级独立库
 */
export const LONG_TIMEOUT_MS = 300_000

/**
 * 截止时间过后再等这么久仍没有响应，前端自己中止
 * 后端挂死或网络中断时它回不了超时，留出余量让它正常回的先到
 */
const TIMEOUT_GRACE_MS = 5_000

export const ErrorCodes = {
  unauthenticated: 'SECURITY_DENIED_001',
  /** 认证处理器拒收所带凭据（JWT 过期、签名不符、缺主体声明）：与未认证一样先用刷新令牌换一次 */
  tokenRejected: 'SECURITY_DENIED_003',
  sessionInvalid: 'IDENTITY_DENIED_001',
  locked: 'IDENTITY_DENIED_002',
  /** 来源地址不在账号的登录 IP 白名单里 */
  loginIpDenied: 'IDENTITY_DENIED_030',
  /** 敏感操作要求最近验证过身份：401，走二次验证钩子 */
  stepUpRequired: 'SECURITY_DENIED_007',
  /** 以他人身份（模仿）调敏感操作：403，不弹验证框 */
  stepUpDelegated: 'SECURITY_DENIED_008',
  /** 二次验证连错用完，会话已吊销：同会话失效 */
  stepUpExhausted: 'IDENTITY_DENIED_025',
  /** 只读演示环境：写入一律 403，记不上的状态（已读、看过）只在本机算数 */
  demoReadOnly: 'RUNTIME_DENIED_001',
  /** 维护模式：别的节点正在升级共享的库，除健康检查外一律 503 */
  maintenance: 'RUNTIME_UNAVAILABLE_003',
  /** 调用超过截止时间：后端回的，或前端等不到响应自己中止的 */
  timeout: 'KERNEL_TIMEOUT_001',
  /** 内核还没就绪或正在停机（滚动重启的间隙），同样稍后重试 */
  notServing: 'KERNEL_UNAVAILABLE_001',
} as const

let config: RequestConfig = {}

/** 回的是要求二次验证的错误（错误码或质询判定），由 `invoke` 拉起验证后重放 */
const stepUpErrors = new WeakSet<ApiError>()

/** 正在进行的二次验证：并发撞上的调用共用它 */
let stepUpPending: Promise<string | null> | null = null

/** 拉起二次验证；已经有一次在进行时共用它的结果，并发的调用只弹一个验证框 */
function stepUp(error: ApiError): Promise<string | null> {
  stepUpPending ??= config.hooks!.onStepUpRequired!(error).finally(() => {
    stepUpPending = null
  })
  return stepUpPending
}

/** 应用启动时注入令牌、区域与钩子；测试里也用它换掉 fetch */
export function configureRequest(next: RequestConfig): void {
  config = {
    ...config,
    ...next,
  }
}

/**
 * 生成 W3C traceparent（32 位 trace-id + 16 位 span-id）
 * 排障以它为准，失败响应的 traceId 由 Problem Details 携带
 */
export function newTraceparent(): string {
  return `00-${hex(16)}-${hex(8)}-01`
}

/** 指定字节数的随机十六进制串 */
function hex(bytes: number): string {
  const buffer = new Uint8Array(bytes)
  crypto.getRandomValues(buffer)
  return Array.from(buffer, b => b.toString(16).padStart(2, '0')).join('')
}

/** 能写进查询串的标量 */
function isScalar(value: unknown): value is string | number | boolean {
  return typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean'
}

/** 按路由表把请求拆成 URL（路由值、查询串）与请求体 */
export function buildRequest(id: string, route: RouteDef, request: unknown): { url: string, body: string | undefined } {
  const data: Record<string, unknown> = request && typeof request === 'object'
    ? { ...(request as Record<string, unknown>) }
    : {}
  let path = route.template
  // 路由值写进路径，并从剩下的字段里拿掉
  for (const name of route.path) {
    const value = data[name]
    if (value === undefined || value === null)
      throw new TypeError(`Operation '${id}' (${route.method} ${route.template}) requires path parameter '${name}'`)
    path = path.replace(`{${name}}`, encodeURIComponent(String(value)))
    delete data[name]
  }

  // GET / DELETE 没有请求体，其余字段都进查询串；别的方法只有路由表列出的才进
  const query = new URLSearchParams()
  const readsBody = route.method !== 'GET' && route.method !== 'DELETE'
  for (const [name, value] of Object.entries(data)) {
    const toQuery = route.query.includes(name) || !readsBody
    if (!toQuery || value === undefined || value === null)
      continue
    // 数组写成多个同名参数
    if (Array.isArray(value)) {
      for (const item of value) {
        if (isScalar(item))
          query.append(name, String(item))
      }
    }
    else if (isScalar(value)) {
      query.append(name, String(value))
    }
    delete data[name]
  }

  const search = query.toString()
  const url = `${config.baseUrl ?? ''}${path}${search
    ? `?${search}`
    : ''}`
  return {
    url,
    body: readsBody
      ? JSON.stringify(data)
      : undefined,
  }
}

/**
 * 截止时间的看守：到点再过宽限期仍没结束就中止请求
 * 调用方自己的取消照常传过来；`expired` 区分是看守中止的还是调用方取消的
 */
function watchDeadline(deadline: Date, outer: AbortSignal | undefined) {
  const controller = new AbortController()
  let expired = false
  const timer = setTimeout(() => {
    expired = true
    controller.abort(new DOMException('The request timed out.', 'TimeoutError'))
  }, Math.max(0, deadline.getTime() - Date.now()) + TIMEOUT_GRACE_MS)
  /** 把调用方的取消连同原因传给内部信号 */
  const forward = () => controller.abort(outer?.reason)
  // 发起前就已取消：abort 事件不会再来，直接传
  if (outer?.aborted)
    forward()
  else
    outer?.addEventListener('abort', forward, { once: true })
  return {
    signal: controller.signal,
    get expired() {
      return expired
    },
    /** 调用结束：停表，不再跟着调用方的信号 */
    dispose() {
      clearTimeout(timer)
      outer?.removeEventListener('abort', forward)
    },
  }
}

/**
 * 调用一个操作：成功返回响应 DTO（无正文时为 undefined），失败抛 `ApiError`
 * 要求二次验证时等验证框的结果：通过即以换发的令牌重放一次，等待的时间不算进原来的截止时间
 */
export async function invoke<TRequest, TResponse>(id: string, route: RouteDef, request: TRequest, options: CallOptions = {}): Promise<TResponse> {
  try {
    return await invokeWithin<TResponse>(id, route, request, options)
  }
  catch (error) {
    // 不是要求二次验证、匿名调用，或没装验证框：原样抛出
    if (!(error instanceof ApiError) || !stepUpErrors.has(error) || options.anonymous || !config.hooks?.onStepUpRequired)
      throw error
    const token = await stepUp(error)
    // 取消了验证：以原来的错误结束
    if (!token)
      throw error
    // 用换发的令牌重放一次，再被要求验证也不再弹
    return await invokeWithin<TResponse>(id, route, request, options, token)
  }
}

/** 在截止时间内发出一次调用；`bearer` 给了即用它（二次验证换发的），否则取当前的令牌 */
async function invokeWithin<TResponse>(id: string, route: RouteDef, request: unknown, options: CallOptions, bearer?: string): Promise<TResponse> {
  const timeout = options.timeoutMs ?? config.timeoutMs ?? DEFAULT_TIMEOUT_MS
  const deadline = options.deadline ?? (timeout > 0
    ? new Date(Date.now() + timeout)
    : undefined)
  const watch = deadline
    ? watchDeadline(deadline, options.signal)
    : undefined
  try {
    return await invokeOnce<TResponse>(id, route, request, options, deadline, watch?.signal ?? options.signal, bearer)
  }
  catch (error) {
    // 看守中止的是超时：换成与后端同码的错误，调用方取消的照原样抛
    if (watch?.expired)
      throw new ApiError(504, { code: ErrorCodes.timeout, detail: config.getTimeoutMessage?.() ?? 'The request timed out.' })
    throw error
  }
  finally {
    watch?.dispose()
  }
}

/** 发出一次调用（未认证时换令牌重放一次），截止时间与取消信号由 `invokeWithin` 定好 */
async function invokeOnce<TResponse>(id: string, route: RouteDef, request: unknown, options: CallOptions, deadline: Date | undefined, signal: AbortSignal | undefined, bearer?: string): Promise<TResponse> {
  const { url, body } = buildRequest(id, route, request)
  const traceparent = newTraceparent()
  /** 发一次请求；重放时只换令牌，traceparent 不变 */
  const send = async (token: string | null): Promise<Response> => {
    const headers: Record<string, string> = {
      'Accept': 'application/json',
      'Accept-Language': options.locale ?? config.getLocale?.() ?? 'en-US',
      traceparent,
      ...options.headers,
    }
    if (body !== undefined)
      headers['Content-Type'] = 'application/json'
    if (token)
      headers.Authorization = `Bearer ${token}`
    if (deadline)
      headers['xihan-deadline'] = deadline.toISOString()
    return (config.fetch ?? fetch)(url, {
      method: route.method,
      headers,
      body,
      signal,
    })
  }

  // 匿名调用不带令牌；二次验证后的重放用换发的令牌，其余取当前的
  let response = await send(options.anonymous
    ? null
    : bearer ?? config.getToken?.() ?? null)
  if (!response.ok) {
    let error = await parseProblem(response, traceparent.split('-')[1] ?? '')
    // 令牌过期或被拒：换一次令牌重放；换不到就按原来的错误往下走
    if ((error.code === ErrorCodes.unauthenticated || error.code === ErrorCodes.tokenRejected) && !options.anonymous && config.hooks?.onUnauthenticated) {
      const refreshed = await config.hooks.onUnauthenticated()
      if (refreshed) {
        response = await send(refreshed)
        if (response.ok)
          return readBody<TResponse>(response)
        error = await parseProblem(response, traceparent.split('-')[1] ?? '')
      }
    }
    // 按错误码分派：要二次验证的做标记由 invoke 处理，其余换文案或通知对应钩子，最后都抛出
    if (isStepUpRequired(response, error))
      stepUpErrors.add(error)
    if (error.code === ErrorCodes.stepUpDelegated && config.getStepUpDelegatedMessage)
      error = withDetail(error, config.getStepUpDelegatedMessage())
    if ((error.code === ErrorCodes.sessionInvalid || error.code === ErrorCodes.stepUpExhausted) && !options.anonymous)
      config.hooks?.onSessionInvalid?.(error)
    // 匿名调用里只有续签要通知：登录被拒由登录页自己显示
    if (error.code === ErrorCodes.loginIpDenied && (!options.anonymous || id === 'auth.refresh'))
      config.hooks?.onLoginIpDenied?.(error)
    if (error.code === ErrorCodes.locked)
      config.hooks?.onLocked?.(error)
    if (error.code === ErrorCodes.maintenance || error.code === ErrorCodes.notServing)
      config.hooks?.onMaintenance?.(error)
    throw error
  }
  return readBody<TResponse>(response)
}

/** 要求二次验证：错误码，或 401 带 RFC 9470 的 insufficient_user_authentication 质询（跨源时质询头可能读不到，错误码兜着） */
function isStepUpRequired(response: Response, error: ApiError): boolean {
  return error.code === ErrorCodes.stepUpRequired
    || (response.status === 401 && (response.headers.get('WWW-Authenticate') ?? '').includes('insufficient_user_authentication'))
}

/** 换掉正文的同一个错误 */
function withDetail(error: ApiError, detail: string): ApiError {
  return new ApiError(error.status, {
    code: error.code,
    detail,
    traceId: error.traceId,
    errors: error.errors,
    details: error.details,
  })
}

/** 读成功响应的正文；204 或空正文为 undefined */
async function readBody<T>(response: Response): Promise<T> {
  if (response.status === 204)
    return undefined as T
  const text = await response.text()
  return (text.length === 0
    ? undefined
    : JSON.parse(text)) as T
}

export { ApiError }
export type { ProblemDetails } from './problem'

/**
 * 普通端点（不在路由表里的）补上接口前缀
 * 后端签发的相对地址（如签名下载地址）也经这里补
 */
export function endpointUrl(path: string): string {
  return /^https?:\/\//i.test(path)
    ? path
    : `${config.baseUrl ?? ''}${path}`
}

export interface UploadOptions {
  /** 上传进度（0–100） */
  onProgress?: (percent: number) => void
  signal?: AbortSignal
}

/**
 * 以 multipart 表单上传到普通端点，失败抛 `ApiError`
 * 带令牌、区域与 traceparent，未认证时同 `invoke` 先换令牌重放一次
 * 用 XMLHttpRequest 是为拿上传进度（fetch 没有）
 */
export async function uploadForm<TResponse>(path: string, form: FormData, options: UploadOptions = {}): Promise<TResponse> {
  const traceparent = newTraceparent()
  const aborted = () => new DOMException('The upload was aborted.', 'AbortError')
  /** 上传一次；XHR 的结果包成 Response，后面与 fetch 走同一套错误解析 */
  const send = (token: string | null): Promise<Response> => new Promise((resolve, reject) => {
    // 已经取消的信号不会再触发 abort 事件，先看一眼：没开始传就取消、等换令牌时取消都不再发
    if (options.signal?.aborted) {
      reject(aborted())
      return
    }
    const xhr = new XMLHttpRequest()
    xhr.open('POST', endpointUrl(path))
    xhr.setRequestHeader('Accept', 'application/json')
    xhr.setRequestHeader('Accept-Language', config.getLocale?.() ?? 'en-US')
    xhr.setRequestHeader('traceparent', traceparent)
    if (token)
      xhr.setRequestHeader('Authorization', `Bearer ${token}`)
    xhr.upload.onprogress = (event) => {
      if (event.lengthComputable)
        options.onProgress?.(Math.round((event.loaded / event.total) * 100))
    }
    xhr.onload = () => resolve(new Response(xhr.responseText, {
      status: xhr.status,
      headers: { 'Content-Type': xhr.getResponseHeader('Content-Type') ?? 'application/json' },
    }))
    xhr.onerror = () => reject(new TypeError('Network request failed'))
    xhr.onabort = () => reject(aborted())
    const abort = () => xhr.abort()
    options.signal?.addEventListener('abort', abort, { once: true })
    // 这次请求有了结果就不再听取消，同一信号可能还管着别的上传
    xhr.onloadend = () => options.signal?.removeEventListener('abort', abort)
    xhr.send(form)
  })

  let response = await send(config.getToken?.() ?? null)
  if (!response.ok) {
    let error = await parseProblem(response, traceparent.split('-')[1] ?? '')
    // 令牌过期或被拒：换一次令牌，把表单重传一遍
    if ((error.code === ErrorCodes.unauthenticated || error.code === ErrorCodes.tokenRejected) && config.hooks?.onUnauthenticated) {
      const refreshed = await config.hooks.onUnauthenticated()
      if (refreshed) {
        response = await send(refreshed)
        if (response.ok)
          return readBody<TResponse>(response)
        error = await parseProblem(response, traceparent.split('-')[1] ?? '')
      }
    }
    if (error.code === ErrorCodes.sessionInvalid)
      config.hooks?.onSessionInvalid?.(error)
    if (error.code === ErrorCodes.loginIpDenied)
      config.hooks?.onLoginIpDenied?.(error)
    throw error
  }
  return readBody<TResponse>(response)
}

/** 普通端点下载的结果：内容与响应头给的文件名（没有时为空） */
export interface DownloadedFile {
  blob: Blob
  fileName: string | null
}

/** Content-Disposition 的文件名：优先 filename*（RFC 5987），否则 filename */
function fileNameOf(disposition: string | null): string | null {
  if (!disposition)
    return null
  const encoded = /filename\*\s*=\s*UTF-8''([^;]+)/i.exec(disposition)
  if (encoded?.[1]) {
    try {
      return decodeURIComponent(encoded[1].trim())
    }
    catch {
      // 编码坏了当作没给文件名
      return null
    }
  }
  const plain = /filename\s*=\s*"?([^";]+)"?/i.exec(disposition)
  return plain?.[1]?.trim() || null
}

/**
 * 从普通端点下载文件，失败抛 `ApiError`
 * 带令牌、区域与 traceparent，未认证时同 `invoke` 先换令牌重放一次
 */
export async function downloadEndpoint(path: string, options: { signal?: AbortSignal } = {}): Promise<DownloadedFile> {
  const traceparent = newTraceparent()
  /** 发一次下载请求；重放时只换令牌 */
  const send = (token: string | null): Promise<Response> => {
    const headers: Record<string, string> = {
      'Accept-Language': config.getLocale?.() ?? 'en-US',
      traceparent,
    }
    if (token)
      headers.Authorization = `Bearer ${token}`
    return (config.fetch ?? fetch)(endpointUrl(path), { method: 'GET', headers, signal: options.signal })
  }

  let response = await send(config.getToken?.() ?? null)
  if (!response.ok) {
    let error = await parseProblem(response, traceparent.split('-')[1] ?? '')
    // 令牌过期或被拒：换一次令牌重新下载
    if ((error.code === ErrorCodes.unauthenticated || error.code === ErrorCodes.tokenRejected) && config.hooks?.onUnauthenticated) {
      const refreshed = await config.hooks.onUnauthenticated()
      if (refreshed) {
        response = await send(refreshed)
        if (response.ok) {
          return {
            blob: await response.blob(),
            fileName: fileNameOf(response.headers.get('Content-Disposition')),
          }
        }
        error = await parseProblem(response, traceparent.split('-')[1] ?? '')
      }
    }
    if (error.code === ErrorCodes.sessionInvalid)
      config.hooks?.onSessionInvalid?.(error)
    if (error.code === ErrorCodes.loginIpDenied)
      config.hooks?.onLoginIpDenied?.(error)
    throw error
  }
  return {
    blob: await response.blob(),
    fileName: fileNameOf(response.headers.get('Content-Disposition')),
  }
}
