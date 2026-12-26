import type { APIRequestContext, Page } from '@playwright/test'
import { expect, test } from '@playwright/test'
import { BACKEND_URL, INITIAL_PASSWORD, SUPER_ADMIN } from './env.ts'
import { createUser, expectWorkbench, fillLogin, login, openPage, RUN } from './support.ts'

// 登录失效：被强制下线后标签页留给本人，同一个人重新登录接着做；换成别人登录则清掉，从首页开始
// 后一步用前一步建的账号，串行跑，前一步失败后面跳过
test.describe.configure({ mode: 'serial' })

const successor = {
  username: `expiry-${RUN}`,
  displayName: `E2E 接班 ${RUN}`,
  email: `expiry-${RUN}@e2e.test`,
  password: INITIAL_PASSWORD,
}

/** 从另一台设备登录超管，把它的其他会话全部下线 */
async function revokeFromElsewhere(request: APIRequestContext) {
  const signedIn = await request.post(`${BACKEND_URL}/api/auth:login`, {
    data: { userName: SUPER_ADMIN.username, password: SUPER_ADMIN.password },
  })
  expect(signedIn.ok(), await signedIn.text()).toBe(true)
  const { token } = await signedIn.json()
  const revoked = await request.post(`${BACKEND_URL}/api/profile:revoke-other-sessions`, {
    data: {},
    headers: { Authorization: `Bearer ${token.accessToken}` },
  })
  expect(revoked.ok(), await revoked.text()).toBe(true)
}

/** 下线说明的弹窗 */
function offlineNotice(page: Page) {
  return page.getByRole('alertdialog', { name: '会话已失效' }).or(page.getByRole('dialog', { name: '会话已失效' }))
}

/** 弹出下线说明，确认后回登录页，地址上带着失效时所在的页面 */
async function confirmOffline(page: Page, path = '/settings/dicts') {
  await expect(offlineNotice(page)).toBeVisible()
  await offlineNotice(page).getByRole('button', { name: '确定' }).click()
  await expect(page).toHaveURL(url => url.hash.startsWith(`#/auth/login?redirect=${path}`))
}

/** 标签栏上的标签 */
function tabs(page: Page, title?: string) {
  const all = page.locator('[data-tab-item]')
  return title
    ? all.filter({ hasText: title })
    : all
}

test('超管建一个接着登录的账号', async ({ page }) => {
  await login(page, SUPER_ADMIN)
  await createUser(page, successor)
})

test('被强制下线后本人重新登录接着做，换人登录看不到上一个人的标签页', async ({ page, context, request }) => {
  await login(page, SUPER_ADMIN)
  await openPage(page, '/identity/users')
  await openPage(page, '/settings/dicts')
  // 同一个浏览器里的另一个标签页
  const other = await context.newPage()
  await openPage(other, '/settings/configs')

  // 本人重新登录：回到原来的页面，标签页都在
  await revokeFromElsewhere(request)
  await confirmOffline(page)
  await fillLogin(page, SUPER_ADMIN)
  await expect(page).toHaveURL(/#\/settings\/dicts/)
  await expect(tabs(page, '用户管理')).toBeVisible()
  await expect(tabs(page, '字典管理')).toBeVisible()

  // 另一个标签页接过这次登录，不用再登一遍，还在原来的页面
  await expect(other).toHaveURL(/#\/settings\/configs/)
  await expect(other.getByRole('grid').first()).toBeVisible()
  await expect(tabs(other, '参数配置')).toBeVisible()
  // 那边的下线说明可能还开着：确认只是收起它，不把刚登录的会话清掉
  if (await offlineNotice(other).isVisible()) {
    await offlineNotice(other).getByRole('button', { name: '确定' }).click()
    await expect(offlineNotice(other)).toBeHidden()
  }
  await page.reload()
  await expect(page).toHaveURL(/#\/settings\/dicts/)
  await expect(page.getByRole('grid').first()).toBeVisible()

  // 再次下线，这次换别人登录：两个标签页都从首页开始，没有上一个人的标签页
  await revokeFromElsewhere(request)
  await confirmOffline(page)
  await fillLogin(page, successor)
  await expectWorkbench(page)
  await expect(tabs(page)).toHaveCount(1)
  await expect(tabs(other, '参数配置')).toHaveCount(0)
})

test('收不到下线推送的标签页：跟着别的标签页失效，同样说明原因', async ({ page, context, request }) => {
  await login(page, SUPER_ADMIN)
  await openPage(page, '/settings/dicts')
  // 拦掉另一个标签页的实时连接：它只能从别的标签页清掉的会话知道自己失效了
  const other = await context.newPage()
  await other.route('**/hubs/notification/**', route => route.abort())
  await openPage(other, '/settings/configs')

  await revokeFromElsewhere(request)
  await confirmOffline(other, '/settings/configs')
  await confirmOffline(page)
})

test('停用自己的账号：回到登录页，标签页清空，不留下线说明', async ({ page }) => {
  await login(page, successor)
  await page.goto('/#/profile?tab=security')
  await page.getByRole('button', { name: '停用', exact: true }).click()
  const dialog = page.getByRole('dialog', { name: '停用账号' })
  await dialog.getByPlaceholder('请输入当前密码').fill(successor.password)
  await dialog.getByRole('button', { name: '确认停用' }).click()

  await expect(page).toHaveURL(/#\/auth\/login/)
  await expect(page.getByRole('button', { name: '登录', exact: true })).toBeEnabled()
  await expect(offlineNotice(page)).toBeHidden()
  expect(await page.evaluate(() => Object.keys(sessionStorage))).not.toContain('xihan_tabs_list')
})
