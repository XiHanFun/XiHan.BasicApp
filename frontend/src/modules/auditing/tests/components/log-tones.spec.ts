/**
 * 各日志的配色（log-tones.ts）
 *
 * 锁定：权限变更里授予与撤销的颜色，角色与用户直授同一套
 */
import type { PermissionChangeType } from '~/contracts'
import { describe, expect, it } from 'vitest'
import { permissionChangeTone } from '@/modules/auditing/components/log-tones'

describe('permissionChangeTone', () => {
  it.each<[PermissionChangeType, string]>([
    ['RoleGrant', 'success'],
    ['RoleAssign', 'success'],
    ['UserGrant', 'success'],
    ['RoleRevoke', 'warning'],
    ['RoleUnassign', 'warning'],
    ['UserRevoke', 'warning'],
    ['RoleDelete', 'danger'],
    ['RoleDeny', 'info'],
    ['UserDeny', 'info'],
    ['TenantEdition', 'info'],
  ])('%s 是 %s', (type, tone) => {
    expect(permissionChangeTone(type)).toBe(tone)
  })
})
