/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { MaybeRefOrGetter, Ref } from 'vue'
import { ref, toValue, watchEffect } from 'vue'
import { useAppContext } from '~/stores/app-context'
import { toAbsoluteFileUrl } from '~/utils'

/**
 * 头像 URL 解析
 *
 * user.avatar 的语义为「文件主键(fileId)」。但出于兼容考虑，avatar 也可能是：
 * - 空值 → 返回空字符串，由消费方（如 XUserAvatar）以首字母兜底
 * - http(s):// / data: / blob: / 开头（旧数据 / 外链 / dicebear 等）→ 不走预签名，直接显示
 * - 其它 → 视为 fileId，调用预签名 URL 端点换取临时可显示 URL
 *
 * 直链与换取结果统一经 utils/toAbsoluteFileUrl 解析：后端根相对路径（/uploads/...）
 * 会拼上后端源（生产环境前后端跨源），绝对 URL 原样返回
 * 预签名 URL 会过期，因此仅做内存缓存（同一 fileId 不重复请求）、到期前换新，不持久化
 */

/** 换到的签名地址，与该换新的时刻（毫秒） */
interface PresignedEntry {
  url: string
  renewAt: number
}

/** 有效期过了这个比例就换新：留出余量，拿到手的地址不会刚摆上就失效 */
const RENEW_RATIO = 0.8

const presignedCache = new Map<string, PresignedEntry>()
const inflight = new Map<string, Promise<string>>()

/** 缓存着、还没到换新时刻的地址；没有或该换新了为 undefined，由调用方去换 */
function cachedUrl(fileId: string): string | undefined {
  const entry = presignedCache.get(fileId)
  return entry && Date.now() < entry.renewAt
    ? entry.url
    : undefined
}

/** 记下换到的地址；按本机时钟算已经过期的不记，下次用时再换 */
function remember(fileId: string, url: string, expiresAt: string): void {
  const now = Date.now()
  const lifetime = new Date(expiresAt).getTime() - now
  if (lifetime > 0)
    presignedCache.set(fileId, { url, renewAt: now + lifetime * RENEW_RATIO })
}

/** 判断是否为可直接显示的 URL（外链 / 绝对路径 / data: 等），无需走预签名换取 */
function isDirectUrl(value: string): boolean {
  return /^(?:https?:\/\/|\/|data:|blob:)/i.test(value)
}

/**
 * 把 avatar 原始值解析成 <img src> 可用的 URL
 * 空值为 ''，直链原样返回，fileId 经预签名端点换取（内存缓存、到期前换新、并发去重）
 */
export async function resolveAvatarUrl(avatar: null | string | undefined): Promise<string> {
  const raw = (avatar ?? '').trim()
  if (!raw) {
    return ''
  }
  if (isDirectUrl(raw)) {
    return toAbsoluteFileUrl(raw)
  }

  const cached = cachedUrl(raw)
  if (cached) {
    return cached
  }

  let pending = inflight.get(raw)
  if (!pending) {
    const { apis } = useAppContext()
    pending = apis
      .getFilePresignedUrlApi(raw)
      .then(({ url, expiresAt }) => {
        const absolute = toAbsoluteFileUrl(url)
        if (absolute) {
          remember(raw, absolute, expiresAt)
        }
        return absolute
      })
      .finally(() => {
        inflight.delete(raw)
      })
    inflight.set(raw, pending)
  }

  try {
    return await pending
  }
  catch {
    // 换取失败时回退为空，由消费方（如 XUserAvatar）以首字母兜底
    return ''
  }
}

/**
 * 同步可得的 URL，还要异步换取时为 null
 * 空值为 ''，直链与已缓存的预签名地址直接给出，免得无谓的闪烁与请求
 */
function peekAvatarUrl(trimmed: string): null | string {
  if (!trimmed) {
    return ''
  }
  if (isDirectUrl(trimmed)) {
    return toAbsoluteFileUrl(trimmed)
  }
  return cachedUrl(trimmed) ?? null
}

/** 响应式头像 URL：解析中或失败时为 ''，由组件的 fallback-src 兜底 */
export function useAvatarUrl(source: MaybeRefOrGetter<null | string | undefined>): Ref<string> {
  const url = ref('')

  watchEffect(() => {
    const trimmed = (toValue(source) ?? '').trim()
    const known = peekAvatarUrl(trimmed)
    if (known !== null) {
      url.value = known
      return
    }
    // 需要异步换取：先清空，换到后再赋值（避免把上一个头像的 URL 错绑到新 fileId）
    url.value = ''
    void resolveAvatarUrl(trimmed).then((resolved) => {
      // 解析期间 source 可能已变化，仅当仍指向同一 fileId 时才赋值
      if ((toValue(source) ?? '').trim() === trimmed) {
        url.value = resolved
      }
    })
  })

  return url
}

/**
 * 一组文件引用（fileId 或直链）的响应式 URL，与入参逐项对应
 * 解析中或失败的项为 ''；与 useAvatarUrl 共用预签名缓存与并发去重，适合相册这类要一次拿全部地址的场景
 */
export function useAvatarUrls(source: MaybeRefOrGetter<readonly (null | string | undefined)[]>): Ref<string[]> {
  const urls = ref<string[]>([])

  watchEffect(() => {
    const trimmed = toValue(source).map(raw => (raw ?? '').trim())
    const key = trimmed.join('\n')
    const known = trimmed.map(raw => peekAvatarUrl(raw))
    urls.value = known.map(url => url ?? '')
    trimmed.forEach((raw, index) => {
      // 这里只看本地的 known，不读 urls：读了会被收集成依赖，异步回填又把本段重跑一遍
      if (known[index] !== null) {
        return
      }
      void resolveAvatarUrl(raw).then((resolved) => {
        // 解析期间入参可能已变化，仅当仍是同一组时才回填，免得把旧图的地址填进新相册
        if (toValue(source).map(item => (item ?? '').trim()).join('\n') === key) {
          urls.value[index] = resolved
        }
      })
    })
  })

  return urls
}
