/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ResponseOf } from '~/contracts'

export type RoleHierarchy = ResponseOf<'roles.hierarchy'>
export type RoleRelative = RoleHierarchy['ancestors'][number]
export type InheritedPermission = RoleHierarchy['inherited'][number]
type RoleCandidate = Pick<ResponseOf<'roles.list'>['items'][number], 'id' | 'code' | 'isBuiltIn' | 'name' | 'status'>

/** 上级角色候选项：value 为角色主键 */
export interface RoleParentOption {
  value: string
  label: string
  description?: string
  disabled?: boolean
}

/** 候选项说明里的补充文字 */
export interface RoleParentOptionNotes {
  /** 已是本角色的下级：设为上级会形成环路 */
  descendant: string
  /** 已经间接继承：再直接继承是多余的 */
  indirectAncestor: string
  /** 现有直接上级已停用：不再传下授权，可以解除 */
  disabledParent: string
}

/**
 * 上级角色候选：启用的非内置角色并上现有直接上级，去掉自己
 * 下级与间接上级列出但不可选，说明原因
 * 停用的直接上级不并进来，就会在选择框里「消失」、保存时被当成解除
 */
export function buildRoleParentOptions(
  roleId: string,
  candidates: readonly RoleCandidate[],
  ancestors: readonly RoleRelative[],
  descendants: readonly RoleRelative[],
  notes: RoleParentOptionNotes,
): RoleParentOption[] {
  // 深度 1 是直接上级，更深的是经别的上级间接继承来的
  const directParents = new Map(ancestors.filter(item => item.depth === 1).map(item => [item.roleId, item] as const))
  const indirectAncestors = new Set(ancestors.filter(item => item.depth > 1).map(item => item.roleId))
  const descendantIds = new Set(descendants.map(item => item.roleId))

  const options: RoleParentOption[] = []
  const seen = new Set<string>([roleId])
  for (const role of candidates) {
    // 自己、内置的与停用的不能当上级
    if (seen.has(role.id) || role.isBuiltIn || role.status !== 'Active')
      continue
    seen.add(role.id)
    // 现有直接上级始终可选（要能取消勾选）；下级会形成环路、间接上级是多余的，列出但不可选并说明原因
    const blocked = directParents.has(role.id)
      ? undefined
      : descendantIds.has(role.id)
        ? notes.descendant
        : indirectAncestors.has(role.id)
          ? notes.indirectAncestor
          : undefined
    options.push({
      value: role.id,
      label: role.name,
      description: blocked
        ? `${role.code} · ${blocked}`
        : role.code,
      ...(blocked
        ? { disabled: true }
        : {}),
    })
  }

  // 现有直接上级不在候选里的（停用了，或候选没取全）补在最后，停用的加说明
  for (const [value, parent] of directParents) {
    if (seen.has(value))
      continue
    seen.add(value)
    const note = parent.status === 'Active'
      ? undefined
      : notes.disabledParent
    options.push({
      value,
      label: parent.name,
      description: note
        ? `${parent.code} · ${note}`
        : parent.code,
    })
  }

  return options
}

/** 现有直接上级 */
export function directParentIds(ancestors: readonly RoleRelative[]): string[] {
  return ancestors.filter(item => item.depth === 1).map(item => item.roleId)
}

/** 选择结果与现有直接上级是否相同（顺序无关） */
export function sameParents(current: readonly string[], selected: readonly string[]): boolean {
  const before = new Set(current)
  const after = new Set(selected)
  return before.size === after.size && [...after].every(id => before.has(id))
}

/** 一个权限从上级继承来的来源：授予它的上级、拒绝它的上级 */
export interface InheritedPermissionSources {
  grantedBy: string[]
  deniedBy: string[]
}

/** 继承来的授予与拒绝按权限码汇总来源上级的名称（同一上级只列一次） */
export function summarizeInheritedPermissions(items: readonly InheritedPermission[]): Map<string, InheritedPermissionSources> {
  const summary = new Map<string, InheritedPermissionSources>()
  for (const item of items) {
    // 授予与拒绝分开记；同一上级可能经多条继承路径重复出现，名称只留一个
    const entry = summary.get(item.permission) ?? { grantedBy: [], deniedBy: [] }
    const sources = item.action === 'Deny'
      ? entry.deniedBy
      : entry.grantedBy
    if (!sources.includes(item.sourceRoleName))
      sources.push(item.sourceRoleName)
    summary.set(item.permission, entry)
  }
  return summary
}
