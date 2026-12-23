/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 生成临时密码：大小写、数字、符号各至少一个，不含易混淆字符（0O1lI）
 * 须满足后端「至少 8 位、含字母与数字」的策略
 */
export function generateTempPassword(length = 12): string {
  const upper = 'ABCDEFGHJKMNPQRSTUVWXYZ'
  const lower = 'abcdefghjkmnpqrstuvwxyz'
  const digits = '23456789'
  const symbols = '!@#$%&*'
  const all = upper + lower + digits + symbols
  const buf = new Uint32Array(length)
  crypto.getRandomValues(buf)
  const pick = (set: string, seed: number) => set[seed % set.length]!
  const chars = [
    pick(upper, buf[0]!),
    pick(lower, buf[1]!),
    pick(digits, buf[2]!),
    pick(symbols, buf[3]!),
  ]
  for (let i = chars.length; i < length; i++)
    chars.push(pick(all, buf[i]!))
  // Fisher-Yates 打乱（复用随机源）
  for (let i = chars.length - 1; i > 0; i--) {
    const j = buf[i]! % (i + 1)
    ;[chars[i], chars[j]] = [chars[j]!, chars[i]!]
  }
  return chars.join('')
}
