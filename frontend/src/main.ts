/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { createPinia } from 'pinia'
import { createApp, watch } from 'vue'
import { markLockedFromServer, requestStepUp, toast } from '~/composables'
import { setupIconifyOffline } from '~/iconify'
import { $t, DEFAULT_LOCALE, isLocale, setLocale, setupI18n } from '~/locales'
import { configureRequest } from '~/request'
import { applyDocumentTitle, setupRouterGuard } from '~/router/guard'
import { useAppStore, useAuthStore, useSiteStore } from '~/stores'
import { resetSetupStorePlugin } from '~/stores/plugins'
import App from './App.vue'
import { registerApplicationContext } from './app/context'
import { registerLanguages } from './app/languages'
import { router } from './router'
import './styles/index.css'

/** 同一种全局提示的最短间隔：一批请求同时撞上维护、或同时因 IP 被拒，只提示一次 */
const NOTICE_INTERVAL_MS = 10_000

/** 启动应用：装图标与状态库 → 登记语言与能力包 → 配请求层 → 装文案与站点设置 → 装路由，最后挂载 */
async function bootstrap() {
  // 图标集离线预载：Icon 组件对挂载后才到的图标集不重渲，先于挂载装好
  await setupIconifyOffline()
  const app = createApp(App)
  const pinia = createPinia()
  pinia.use(resetSetupStorePlugin())
  app.use(pinia)
  setupI18n(app)

  // 二开的附加语言（src/languages/<区域>/）：读界面语言偏好之前登记，切换器与浏览器语言协商都认它
  registerLanguages()

  // 能力包的启动钩子（src/modules/<包>/setup.ts 的默认导出）：登记文案、壳层扩展等；删除模块目录即随之消失
  for (const mod of Object.values(import.meta.glob<{ default?: () => void }>('/src/modules/*/setup.ts', { eager: true })))
    mod.default?.()

  const auth = useAuthStore()
  const appStore = useAppStore()
  let lastMaintenanceNotice = 0
  let lastLoginIpNotice = 0
  configureRequest({
    baseUrl: import.meta.env.VITE_API_BASE_URL ?? '',
    getToken: () => auth.accessToken,
    getLocale: () => appStore.locale,
    // 后端挂死或网络中断、等不到它回超时时，前端自己中止给的文案
    getTimeoutMessage: () => $t('error.request_timeout'),
    // 模仿状态下调敏感操作：后端的正文换成带出路的说明
    getStepUpDelegatedMessage: () => $t('error.step_up_delegated'),
    hooks: {
      // 访问令牌过期：用刷新令牌换一次并重放；刷新也失败即回登录页
      onUnauthenticated: async () => {
        const token = await auth.refresh()
        // 刷新令牌也换不出新的，只能重新登录；返回空，原调用按未认证失败
        if (!token)
          void auth.expire()
        return token
      },
      // 会话被吊销（注销、改密、锁定、重置密码、二次验证连错用完）：刷新令牌同样失效，直接回登录页
      onSessionInvalid: () => void auth.expire(),
      // 换了网络、当前 IP 不在登录 IP 白名单里：后端的文案带着当前 IP，提示一次并回登录页
      onLoginIpDenied: (error) => {
        const now = Date.now()
        if (now - lastLoginIpNotice >= NOTICE_INTERVAL_MS) {
          lastLoginIpNotice = now
          toast.danger(error.message)
        }
        void auth.expire()
      },
      // 敏感操作要求最近验证过身份：弹统一的验证框，通过即用新令牌重放原调用，取消即原调用失败
      onStepUpRequired: requestStepUp,
      // 会话被锁屏（IDENTITY_DENIED_002，带锁定原因）：拉回锁定态，锁屏遮罩接管
      onLocked: error => markLockedFromServer(typeof error.details?.reason === 'string'
        ? error.details.reason
        : null),
      // 别的节点在升级共享库或内核还没就绪：提示稍后重试（后端这条 503 不经管道、没有本地化正文，文案由前端出）
      onMaintenance: () => {
        const now = Date.now()
        // 刚提示过就不再弹
        if (now - lastMaintenanceNotice < NOTICE_INTERVAL_MS)
          return
        lastMaintenanceNotice = now
        toast.warning($t('error.maintenance'))
      },
    },
  })
  // 首屏文案先装好再挂载，否则会先渲一帧裸 key；之后切语言由偏好 store 的 locale 监听驱动
  await setLocale(isLocale(appStore.locale)
    ? appStore.locale
    : DEFAULT_LOCALE)

  // 壳层要的接口实现、路由实例与应用路由（packages 不直接依赖 src）
  registerApplicationContext(router)
  // 站点设置与租户品牌：挂载之前先取（登录页、标题与浏览器图标都要），登录态或所在租户变了再取；取不到时照常进应用，用 .env 里缺省的名称与图标
  const site = useSiteStore()
  const loadSite = () => site.load().catch(error => console.error('[site] failed to resolve the site settings', error))
  await loadSite()
  watch(() => [
    Boolean(auth.accessToken),
    auth.tenantId,
  ] as const, () => void loadSite())
  watch(() => site.name, () => applyDocumentTitle(router.currentRoute.value))
  // 守卫先于路由安装登记，首次导航就经过它；等导航落定再挂载，首屏不闪别的页面
  setupRouterGuard(router)
  app.use(router)
  // 首个页面的代码没加载下来时也照常挂载：守卫已经弹了提示，不挂载的话首屏加载层会一直盖在上面
  await router.isReady().catch(error => console.error('[router] failed to load the first page', error))
  app.mount('#app')
}

void bootstrap()
