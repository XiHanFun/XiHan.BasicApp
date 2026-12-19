/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { PermissionGrantItem } from '~/components'
import type { ResponseOf } from '~/contracts'
import { computed, ref } from 'vue'
import { partitionApprovals } from '@/modules/access/views/constraint-rules/constraint-rule'
import { applyPermissionTransfer, diffPermissionGrants } from '@/modules/access/views/permissions/grant-actions'
import { permissions as permissionsApi, userGrants as userGrantsApi } from '~/contracts'
import { ApiError } from '~/request'
import { useAppStore } from '~/stores'

export type GrantAction = ResponseOf<'user-grants.list'>['grants'][number]['action']
type CatalogItem = ResponseOf<'permissions.list'>['items'][number]
type UserRow = ResponseOf<'users.list'>['items'][number]

/** 穿梭框条目：权限码即主键；当前有、本侧目录里没有的码（如超管的 `*`）也列出来，标 outside，免得一动穿梭框就被悄悄撤掉 */
export interface UserGrantItem extends PermissionGrantItem {
  basicId: string
  outside: boolean
}

/** 目录 + 当前直接授权 → 穿梭框条目，按「包.资源」分段、段名取资源显示名 */
export function toGrantItems(catalog: readonly CatalogItem[], current: Iterable<string>, outsideGroup: string): UserGrantItem[] {
  const items: UserGrantItem[] = catalog.map(item => ({
    basicId: item.code,
    permissionCode: item.code,
    permissionName: item.displayName,
    groupCode: `${item.package}.${item.resource}`,
    groupName: item.resourceName,
    outside: false,
  }))
  // 当前有、目录里没有的码补在后面，单独归一组
  const known = new Set(catalog.map(item => item.code))
  for (const code of current) {
    if (!known.has(code)) {
      items.push({
        basicId: code,
        permissionCode: code,
        permissionName: code,
        groupCode: outsideGroup,
        groupName: outsideGroup,
        outside: true,
      })
    }
  }
  return items
}

/** 报错文案：问题详情只取已本地化的正文，其余转成文字 */
function describe(error: unknown): string {
  return error instanceof ApiError
    ? error.detail
    : String(error)
}

/** 逐项失败的权限码与原因，一项一句 */
function reasonsOf(failed: readonly { permission: string, message: string }[]): string[] {
  return failed.map(f => `${f.permission}: ${f.message}`)
}

/** 直接授权抽屉：授予与拒绝两个页签共用一份草稿，保存时按差量提交 */
export function useUserGrants(outsideGroup: () => string) {
  const open = ref(false)
  const user = ref<UserRow | null>(null)
  const tab = ref<'deny' | 'grant'>('grant')
  const loading = ref(false)
  const error = ref<null | string>(null)
  const catalog = ref<CatalogItem[]>([])
  /** 目录是按哪种界面语言取的：显示名随语言变，换了语言再取 */
  let catalogLocale: null | string = null
  const current = ref(new Map<string, GrantAction>())
  const actions = ref(new Map<string, GrantAction>())
  const dirty = ref(false)
  // 第几次打开：连点两行或保存途中换了人时，前一次的结果回来不写进后打开的那个人
  let seq = 0

  const items = computed(() => toGrantItems(catalog.value, current.value.keys(), outsideGroup()))
  const grantIds = computed(() => [...actions.value].filter(([, action]) => action === 'Grant').map(([code]) => code))
  const denyIds = computed(() => [...actions.value].filter(([, action]) => action === 'Deny').map(([code]) => code))

  /** 重取此人的直接授权，草稿回到已保存的样子；opened 不是最近一次打开的就不写 */
  async function reloadGrants(userId: string, opened: number) {
    const { grants } = await userGrantsApi.list({ userId })
    if (opened !== seq)
      return
    current.value = new Map(grants.map(grant => [grant.permission, grant.action] as const))
    actions.value = new Map(current.value)
    dirty.value = false
  }

  /** 打开抽屉，装载此人的直接授权与权限目录；取数失败把原因留在 error 上 */
  async function start(row: UserRow) {
    const opened = ++seq
    user.value = row
    open.value = true
    tab.value = 'grant'
    error.value = null
    current.value = new Map()
    actions.value = new Map()
    loading.value = true
    try {
      const locale = useAppStore().locale
      const [, list] = await Promise.all([
        reloadGrants(row.id, opened),
        // 同一种界面语言的目录取过就不再取
        catalogLocale === locale
          ? Promise.resolve(null)
          : permissionsApi.list({}),
      ])
      if (list) {
        catalog.value = [...list.items]
        catalogLocale = locale
      }
    }
    catch (e) {
      if (opened === seq)
        error.value = describe(e)
    }
    finally {
      if (opened === seq)
        loading.value = false
    }
  }

  /** 穿梭框改动写进草稿：一个权限只能落在授予或拒绝一边，后选的为准；装载中不收 */
  function transfer(action: GrantAction, next: readonly string[]) {
    if (loading.value)
      return
    actions.value = applyPermissionTransfer(actions.value, action, next)
    dirty.value = true
  }

  /**
   * 保存：按差量依次撤销、授予、拒绝；没有变化返回 null
   * 返回各类的条数与转为审批的说明（触犯需审批的约束规则，已替用户发起授权申请，不算授予）
   * 有没成的就重取之后抛出，抽屉里是服务端的现状，原因与转审批的说明都写在报错里
   */
  async function save(): Promise<{ grant: number, deny: number, revoke: number, submitted: string[] } | null> {
    const target = user.value
    if (!target || loading.value)
      return null
    const diff = diffPermissionGrants(actions.value, current.value)
    // 改了又改回来，没有差量：只清掉未保存标记，不发请求
    if (diff.grant.length === 0 && diff.deny.length === 0 && diff.revoke.length === 0) {
      dirty.value = false
      return null
    }
    const opened = seq
    loading.value = true
    try {
      const failed: string[] = []
      const submitted: string[] = []
      try {
        // 三步依次提交，逐项被拒的记下原因，别的照常提交
        if (diff.revoke.length > 0)
          failed.push(...reasonsOf((await userGrantsApi.revoke({ userId: target.id, permissions: diff.revoke })).failed))
        if (diff.grant.length > 0) {
          // 转为审批的不算失败，说明单独带回
          const granted = partitionApprovals((await userGrantsApi.grant({ userId: target.id, permissions: diff.grant })).failed)
          failed.push(...reasonsOf(granted.failed))
          submitted.push(...reasonsOf(granted.submitted))
        }
        if (diff.deny.length > 0)
          failed.push(...reasonsOf((await userGrantsApi.deny({ userId: target.id, permissions: diff.deny })).failed))
      }
      catch (e) {
        // 整个请求失败（断网、没权限）：后面的步骤不再提交
        failed.push((e as Error).message)
      }
      // 没全成时前面几步也可能已落地：先按服务端重取，再把原因抛给页面
      await reloadGrants(target.id, opened)
      if (failed.length > 0) {
        throw new Error([
          ...failed,
          ...submitted,
        ].join('; '))
      }
      return {
        grant: diff.grant.length - submitted.length,
        deny: diff.deny.length,
        revoke: diff.revoke.length,
        submitted,
      }
    }
    finally {
      // 途中换了人，那边自己的装载还没完，不替它收起
      if (opened === seq)
        loading.value = false
    }
  }

  return {
    open,
    user,
    tab,
    loading,
    error,
    items,
    actions,
    grantIds,
    denyIds,
    dirty,
    start,
    transfer,
    save,
  }
}
