/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/** 权限授予条目最小契约：权限目录项与各类已授予项都满足 */
export interface PermissionGrantItem {
  basicId: number | string
  permissionCode: string
  permissionName: string
  groupCode?: null | string
  groupName?: null | string
  moduleCode?: null | string
  resourceName?: null | string
}

/** 一组权限按资源聚出来的段 */
export interface PermissionGroup<T extends PermissionGrantItem> {
  key: string
  name: string
  /** 组名是后端给的显示名时，组码作为次要信息跟在后面 */
  description?: string
  items: T[]
}

/** 取权限码的资源段作为分组键：saas:{resource}:{action} → resource */
function resourceKey(code: string): string {
  const parts = (code ?? '').split(':')
  return parts.length >= 3
    ? parts[1]!
    : (parts[0] ?? '')
}

/** 一组权限名的公共前缀，作为功能块显示名 */
function commonPrefix(names: string[]): string {
  if (names.length === 0) {
    return ''
  }
  let prefix = names[0]!
  // 逐个比对，前缀只会越截越短；截空了就不用再比
  for (const name of names) {
    let i = 0
    while (i < prefix.length && i < name.length && prefix[i] === name[i]) {
      i++
    }
    prefix = prefix.slice(0, i)
    if (!prefix) {
      break
    }
  }
  return prefix
}

/**
 * 按资源分组：组码优先用后端 groupCode，缺省回退资源段推导
 * 角色、用户直授与版本权限的穿梭框共用这份口径，各推一遍会让同一批权限在几个界面分组不同，像数据变了
 */
export function groupPermissions<T extends PermissionGrantItem>(
  items: readonly T[],
  otherGroupLabel = 'other',
): PermissionGroup<T>[] {
  const map = new Map<string, T[]>()
  for (const item of items) {
    // 组码依次取：后端分组、资源名、权限码的资源段、模块，都没有归到「其他」
    const key = item.groupCode
      || item.resourceName
      || resourceKey(item.permissionCode)
      || item.moduleCode
      || otherGroupLabel
    const list = map.get(key)
    if (list) {
      list.push(item)
    }
    else {
      map.set(key, [item])
    }
  }
  return [
    ...map.entries(),
  ].map(([key, groupItems]) => {
    // 组名用后端给的，没有就取组内权限名的公共前缀
    const groupName = groupItems[0]?.groupName
    return {
      key,
      name: groupName
        || commonPrefix(groupItems.map(groupItem => groupItem.permissionName))
        || key,
      description: groupName && groupName !== key
        ? key
        : undefined,
      items: groupItems,
    }
  })
}
