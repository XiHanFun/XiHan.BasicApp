import { expect, test } from '@playwright/test'
import { FRONTEND_PORT, SUPER_ADMIN } from './env.ts'
import { expectToast, login } from './support.ts'

// 没有启用 HTTPS 的部署：浏览器不给剪贴板接口，复制照样可用
// 用一个非本机的 IP 地址访问（解析回本机的预览服务），浏览器才当成不安全的站点
const PLAIN_HOST = '203.0.113.10'

test.use({
  baseURL: `http://${PLAIN_HOST}:${FRONTEND_PORT}`,
  launchOptions: {
    args: [`--host-resolver-rules=MAP ${PLAIN_HOST} localhost`],
  },
})

test('在抽屉里复制偏好设置，粘贴出来是完整的 JSON', async ({ page, context }) => {
  await login(page, SUPER_ADMIN)
  expect(await page.evaluate(() => window.isSecureContext)).toBe(false)

  await page.getByRole('button', { name: '偏好设置' }).click()
  const drawer = page.getByRole('dialog', { name: '偏好设置' })
  const copy = drawer.getByRole('button', { name: '复制偏好设置' })
  await copy.click()
  await expectToast(page, '偏好设置已复制')
  // 焦点回到按钮上，键盘操作接得下去
  await expect(copy).toBeFocused()

  // 换一个空白页粘贴出来核对
  const pad = await context.newPage()
  await pad.setContent('<textarea></textarea>')
  await pad.locator('textarea').press('ControlOrMeta+V')
  expect(JSON.parse(await pad.locator('textarea').inputValue())).toHaveProperty('layoutMode')
})
