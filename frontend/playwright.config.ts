import process from 'node:process'
import { fileURLToPath, URL } from 'node:url'
import { defineConfig, devices } from '@playwright/test'
import { BACKEND_GRPC_PORT, BACKEND_URL, DATABASE, FRONTEND_PORT, FRONTEND_URL, SUPER_ADMIN } from './e2e/env.ts'
import { PLUGIN_PUBLISHER, trustedPublicKey } from './e2e/plugin-signing.ts'

const hostDir = fileURLToPath(new URL('../backend/src/XiHan.BasicApp.Host', import.meta.url))
const ci = !!process.env.CI

/**
 * 端到端冒烟：自起后端（Development 环境、专用库、关掉图形验证码）与前端生产构建的预览，按真实用户的操作走主干流程
 */
export default defineConfig({
  testDir: './e2e',
  // 用例之间共享开通出来的租户与账号，串行跑
  fullyParallel: false,
  workers: 1,
  forbidOnly: ci,
  retries: 0,
  timeout: 60_000,
  expect: { timeout: 15_000 },
  // 失败时的轨迹与截图收进 playwright-report，CI 上作为产物上传
  reporter: [
    ['list'],
    [
      'html',
      { open: 'never' },
    ],
  ],
  use: {
    baseURL: FRONTEND_URL,
    locale: 'zh-CN',
    timezoneId: 'Asia/Shanghai',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    {
      name: 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        // 通话用例要麦克风：给假的媒体设备、授权提示自动同意，别的用例不受影响
        launchOptions: {
          args: [
            '--use-fake-ui-for-media-stream',
            '--use-fake-device-for-media-stream',
          ],
        },
      },
    },
  ],
  webServer: [
    {
      command: 'dotnet run -c Release --no-launch-profile',
      cwd: hostDir,
      url: `${BACKEND_URL}/health/live`,
      // 端点先于种子开始服务，等到种子跑完才算就绪
      wait: { stdout: /Startup seeding completed\./ },
      reuseExistingServer: !ci,
      timeout: 300_000,
      gracefulShutdown: { signal: 'SIGINT', timeout: 10_000 },
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        XiHan__Bindings__db__value: DATABASE,
        // Development 配置绑着本机的 Redis：冒烟不连外部的缓存与队列，CI 上没有，本机的也不与开发服务器共用缓存
        XiHan__Bindings__cache__value: '',
        XiHan__Bindings__queue__value: '',
        Kestrel__Endpoints__Http__Url: BACKEND_URL,
        Kestrel__Endpoints__Grpc__Url: `http://127.0.0.1:${BACKEND_GRPC_PORT}`,
        BasicApp__Auth__CaptchaEnabled: 'false',
        // 冒烟要写数据：本机开发配置开着只读演示时也关掉
        BasicApp__Demo__ReadOnly: 'false',
        BasicApp__Seed__SuperAdminPassword: SUPER_ADMIN.password,
        // 示例插件带脚本页面，要受信任的签名：信任端到端的发布者密钥（plugin-package.ts 用它签包）
        BasicApp__Plugins__TrustedPublishers__0__Name: PLUGIN_PUBLISHER,
        BasicApp__Plugins__TrustedPublishers__0__PublicKey: trustedPublicKey(),
      },
    },
    {
      command: `pnpm run build && pnpm exec vite preview --port ${FRONTEND_PORT} --strictPort`,
      url: FRONTEND_URL,
      reuseExistingServer: !ci,
      timeout: 300_000,
      env: {
        VITE_DEV_PROXY_TARGET: BACKEND_URL,
        // 正式构建会读本机不入库的 .env.production：这份构建固定同源、hash 路由、根路径，经预览代理连端到端后端
        VITE_API_BASE_URL: '',
        VITE_ROUTER_HISTORY: 'hash',
        VITE_BASE: '/',
        // 首次进入自动播放的界面引导会用遮罩挡住用例的点击：这份构建关掉它，引导自己的行为由单测与浏览器验证覆盖
        VITE_APP_GUIDE: 'false',
      },
    },
  ],
})
