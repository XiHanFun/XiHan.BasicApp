/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 把个人设置里还没有的条目放到缺省位置：跟在缺省顺序里它前面那一项的后面，本来排第一的放最前
 * @param saved 按个人设置排好的条目，相互的先后不变
 * @param defaults 按缺省顺序排的全部条目
 */
export function insertByDefaultOrder<T extends { key: string }>(saved: T[], defaults: T[]): T[] {
  const known = new Set(saved.map(item => item.key))
  const merged = [...saved]
  defaults.forEach((item, index) => {
    // 个人设置里有的，位置听用户的
    if (known.has(item.key)) {
      return
    }
    // 从前往后补，前一项这时一定已经在里面；没有前一项时查不到，得到 -1，正好插在最前
    const previous = defaults[index - 1]?.key
    merged.splice(merged.findIndex(other => other.key === previous) + 1, 0, item)
  })
  return merged
}
