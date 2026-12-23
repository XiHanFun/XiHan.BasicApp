/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 白名单标签的分隔：逗号、分号与空白都断成一条，粘贴一串也能一次成条 */
export const IP_DELIMITERS = [',', ';', ' ', '\t', '\r', '\n']

/** 一份白名单最多几条，与后端 `ApiIpAllowList.MaxEntries` 一致 */
export const IP_ALLOW_LIST_MAX = 50

/** IPv4 换成 32 位整数，不合法为 null */
function ipv4Bits(text: string): bigint | null {
  const parts = text.split('.')
  if (parts.length !== 4 || parts.some(part => !/^\d{1,3}$/.test(part) || Number(part) > 255))
    return null
  return parts.reduce((bits, part) => (bits << 8n) | BigInt(part), 0n)
}

/** IPv6 换成 128 位整数，认 :: 缩写与末尾嵌入的 IPv4，不合法为 null */
function ipv6Bits(text: string): bigint | null {
  if (!/^[\da-f:.]+$/i.test(text) || text.split('::').length > 2)
    return null
  // 末尾嵌入的 IPv4 换成两组十六进制再解析
  const lastColon = text.lastIndexOf(':')
  let body = text
  if (text.slice(lastColon + 1).includes('.')) {
    const v4 = ipv4Bits(text.slice(lastColon + 1))
    if (v4 === null)
      return null
    body = `${text.slice(0, lastColon + 1)}${(v4 >> 16n).toString(16)}:${(v4 & 0xFFFFn).toString(16)}`
  }
  const [head, rest] = body.split('::') as [string, string | undefined]
  const group = (part: string) => part === ''
    ? []
    : part.split(':')
  const left = group(head)
  const right = rest === undefined
    ? []
    : group(rest)
  if ([
    ...left,
    ...right,
  ].some(part => !/^[\da-f]{1,4}$/i.test(part))) {
    return null
  }
  const total = left.length + right.length
  if (rest === undefined
    ? total !== 8
    : total > 7) {
    return null
  }
  return [
    ...left,
    ...Array.from<string>({ length: 8 - total }).fill('0'),
    ...right,
  ].reduce((bits, part) => (bits << 16n) | BigInt(`0x${part}`), 0n)
}

/**
 * 是不是一个 IP 地址（IPv4 或 IPv6）
 * @param text 输入
 */
export function isIpAddress(text: string): boolean {
  return ipv4Bits(text) !== null || (text.includes(':') && ipv6Bits(text) !== null)
}

/**
 * 是不是一个 IP 或 CIDR 网段；网段的主机位要全是 0，与后端同一规则
 * @param text 输入
 */
export function isIpOrCidr(text: string): boolean {
  const slash = text.indexOf('/')
  if (slash < 0)
    return isIpAddress(text)
  const address = text.slice(0, slash)
  const prefixText = text.slice(slash + 1)
  if (!/^\d{1,3}$/.test(prefixText))
    return false
  const prefix = Number(prefixText)
  const v4 = ipv4Bits(address)
  const [bits, width] = v4 !== null
    ? [v4, 32]
    : [
        address.includes(':')
          ? ipv6Bits(address)
          : null,
        128,
      ]
  if (bits === null || prefix > width)
    return false
  const hostMask = (1n << BigInt(width - prefix)) - 1n
  return (bits & hostMask) === 0n
}

/**
 * 白名单标签规整：去掉首尾空白、空串与重复的
 * @param values 标签
 */
export function ipAllowListEntries(values: readonly string[]): string[] {
  return [
    ...new Set(values.map(value => value.trim()).filter(value => value !== '')),
  ]
}

/**
 * 把多行文本框里的白名单拆成各条：一行一条，逗号、分号与空白也断开，去掉空的与重复的
 * @param text 文本框的内容
 */
export function ipAllowListFromText(text: string): string[] {
  return ipAllowListEntries(text.split(/[\s,;]+/))
}

/**
 * 白名单的问题：指出第几条写错了，超过上限时给出上限
 * @param t 翻译
 * @param entries 标签
 * @param max 最多几条；不限时不传
 */
export function ipAllowListProblem(t: Translate, entries: readonly string[], max?: number): null | string {
  const index = entries.findIndex(entry => !isIpOrCidr(entry))
  if (index >= 0)
    return t('common.ip_allow_list.invalid_entry', { index: index + 1, value: entries[index] })
  return max !== undefined && entries.length > max
    ? t('common.ip_allow_list.too_many', { max })
    : null
}
