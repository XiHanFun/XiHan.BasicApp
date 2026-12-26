/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { RouteLocation, RouteLocationNormalized, Router, RouteRecordRaw } from 'vue-router'
import type { MenuRoute, TabItem } from '~/types'

import { dialog, isLockedState, loadingBar, setDocumentTitle } from '~/composables'
import { AUTH_PATH, FORBIDDEN_PATH, HOME_PATH, LOGIN_PATH, NOT_FOUND_PATH, OAUTH_CALLBACK_PATH, SERVER_ERROR_PATH } from '~/constants'
import { $t, i18n } from '~/locales'
import {
  hydratePreferencesFromBackend,
  markPreferenceIdentitySwitched,
  takeIdentitySwitchedMarker,
  useAccessStore,
  useAppStore,
  useAuthStore,
  useSiteStore,
  useTabbarStore,
  useUserStore,
} from '~/stores'
import { mapMenuToRoutes, menuComponents } from './dynamic'
import { prepareViewSources } from './views'

const WHITE_LIST = [FORBIDDEN_PATH, NOT_FOUND_PATH, SERVER_ERROR_PATH]

/**
 * 按路由与站点设置的系统名写浏览器标题：路由切换后与系统名变了（登录、换租户、改站点设置）时调用
 * 关了动态标题只写系统名；路由没有标题时不动
 */
export function applyDocumentTitle(to: Pick<RouteLocationNormalized, 'meta'>): void {
  const name = useSiteStore().name
  if (!useAppStore().dynamicTitle) {
    setDocumentTitle(name)
    return
  }
  const title = to.meta?.title as string | undefined
  if (title) {
    // 标题可能是文案键，也可能是运营自定的原文，是键才翻译
    const translated = i18n.global.te(title)
      ? i18n.global.t(title)
      : title
    setDocumentTitle(`${translated} - ${name}`)
  }
}

/**
 * 路由对应的标签项
 * 标题存国际化键而不是解析出的文本：标签栏与标签总览都按「是键就翻译、不是键就原样显示」渲染，
 * 提前解析会把语言固化在打开标签的那一刻，之后切换语言标签栏不再跟随
 */
function toTab(route: Pick<RouteLocation, 'fullPath' | 'name' | 'meta'>): TabItem {
  const affix = Boolean(route.meta?.affixTab)
  return {
    key: route.fullPath,
    // 路由名 + keepAlive 标记：供 KeepAlive 的 include 构建（见 tabbarStore.cachedTabNames）
    name: route.name
      ? String(route.name)
      : undefined,
    title: (route.meta?.title as string) || (route.name as string) || 'Untitled',
    path: route.fullPath,
    pinned: affix,
    affix,
    closable: !affix,
    keepAlive: Boolean(route.meta?.keepAlive),
    meta: {
      icon: route.meta?.icon as string | undefined,
    },
  }
}

/**
 * 菜单里设为固定标签的页面，按菜单顺序（深度优先）
 */
function affixTabsOf(router: Router, routes: readonly MenuRoute[]): TabItem[] {
  const tabs: TabItem[] = []
  /** 深度优先走一遍菜单，收下设为固定的页面 */
  const walk = (items: readonly MenuRoute[]) => {
    for (const item of items) {
      if ((item.component || item.meta.iframeSrc) && item.meta.affixTab) {
        const route = router.resolve(item.path)
        // 路由没装上的不放，免得固定一个点开就是 404 的标签
        if (!isNotFoundRoute(route)) {
          tabs.push(toTab(route))
        }
      }
      walk(item.children ?? [])
    }
  }
  walk(routes)
  return tabs
}

/** 是不是落到了 404：兜底路由，或一条都没匹配上 */
function isNotFoundRoute(route: Pick<RouteLocation, 'name'> & { matched: readonly unknown[] }): boolean {
  return route.name === 'NotFound'
    || route.name === 'NotFoundCatchAll'
/**
 * 提示页面没能打开，用户确认就刷新并直接进这一页
 * 常见于发了新版：已经打开的旧页面还在要旧文件，服务器上却没有了，只有刷新才能换到新文件；断网时同样打不开
 * @param router 路由实例
 * @param to 没能打开的那一页
 */
async function promptReload(router: Router, to: RouteLocationNormalized): Promise<void> {
  await dialog.confirm({
    title: $t('page_load_failed.title'),
    content: $t('page_load_failed.description'),
    badge: 'warning',
    okText: $t('check_updates.refresh'),
    onOk: () => {
      // 导航没成，地址栏还是原来那页；hash 模式下只改地址不会重载，所以先写地址再重载
      // 状态留空，重载后由路由自己建，否则它会认成原来那条历史记录
      window.history.pushState(null, '', router.resolve(to.fullPath).href)
      window.location.reload()
    },
  })
}

    || route.matched.length === 0
}

/** 装上全局守卫：登录判定、首次装载动态路由、落点纠正、权限检查、登记标签，以及进度条与标题的收尾 */
export function setupRouterGuard(router: Router) {
  // 本次页面生命周期里由菜单装上的路由名：换账号后重新装载前先卸掉上一份
  let installedNames: string[] = []

  /** 卸掉上一份菜单路由，再把这一份挂到主布局下；路径已存在或缺路由名的跳过 */
  const installDynamicRoutes = (routes: RouteRecordRaw[]) => {
    for (const name of installedNames) {
      if (router.hasRoute(name)) {
        router.removeRoute(name)
      }
    }
    installedNames = []
    for (const route of routes) {
      const routeName = route.name
        ? String(route.name)
        : ''
      const routePathExists = router.getRoutes().some(item => item.path === route.path)
      if (routePathExists) {
        // 路径已装载：正常的去重，静默跳过
        continue
      }
      if (!routeName) {
        // 菜单缺路由名就装不上。侧边栏照样渲染出条目，点进去却落 404，
        // 而整条链路一行日志都没有——配错的人无从查起。这里必须出声，与下面加载失败的日志同级
        console.error('[router] 菜单缺少路由名，已跳过装载，导航到该路径会落 404', route.path)
        continue
      }
      if (!router.hasRoute(routeName)) {
        router.addRoute('RootLayout', route)
        installedNames.push(routeName)
      }
    }
  }

  router.beforeEach(async (to) => {
    const accessStore = useAccessStore()
    const appStore = useAppStore()
    const authStore = useAuthStore()
    const userStore = useUserStore()
    const tabbarStore = useTabbarStore()

    // 先亮进度条与加载遮罩，afterEach 或 onError 里收起
    if (appStore.transitionProgress) {
      loadingBar.start()
    }
    if (appStore.transitionLoading) {
      appStore.setPageLoading(true)
    }

    const isAuthPage = to.path.startsWith(AUTH_PATH)
    const isWhiteListed = isAuthPage || WHITE_LIST.includes(to.path)

    // 未登录
    if (!accessStore.accessToken) {
      if (isWhiteListed) {
        return true
      }
      return {
        path: LOGIN_PATH,
        query: { redirect: to.fullPath },
        replace: true,
      }
    }

    // 第三方回调页对已登录的人是终点：个人中心发起的绑定回来时要在这里确认（profile.link-external），
    // 弹回首页就丢了票据；它不挂主布局、不进标签栏，也不必先装载菜单
    if (to.path === OAUTH_CALLBACK_PATH) {
      return true
    }

    // 已登录访问认证页
    if (isAuthPage) {
      return { path: accessStore.homePath || HOME_PATH, replace: true }
    }

    // 用户上下文随会话一起保存（auth.login / auth.refresh 的结果），不另拉用户信息；
    // 权限与菜单（auth.permissions）每次整页加载重取一次，换上下文后的平台 / 租户标识随之更新
    //
    // 白名单页对已登录用户同样是终点，不能再触发装载：
    // 装载失败时会重定向到 /500，若 /500 自身又进装载分支（isRoutesLoaded 仍为假），
    // 就是失败 → /500 → 再装载 → 再失败的自我循环，最终被 vue-router 判为无限重定向而中止，
    // 用户既看不到 500 页也停在白屏，权限接口还被连打多次。后端菜单接口整体不可用时必然命中
    if (!accessStore.isRoutesLoaded && !WHITE_LIST.includes(to.path)) {
      try {
        const loaded = await authStore.loadPermissions()
        if (!loaded) {
          return {
            path: LOGIN_PATH,
            query: { redirect: to.fullPath },
            replace: true,
          }
        }
        // 动态模式：后端菜单驱动（accessRoutes 是 auth.permissions 菜单树的投影）
        // 模块视图表之外的组件（插件页面）先交给视图来源准备，装路由时才解析得到
        await prepareViewSources(menuComponents(accessStore.accessRoutes))
        installDynamicRoutes(mapMenuToRoutes(accessStore.accessRoutes))
        tabbarStore.syncAffixTabs(affixTabsOf(router, accessStore.accessRoutes))
      }
      catch (error) {
        // 会话锁定（423）：权限/菜单接口在解锁前拿不到，直接放行挂壳（遮罩盖住空白内容区），
        // 解锁改密成功后重新走守卫即可完整加载
        if (isLockedState()) {
          return true
        }

        // 会话已失效（刷新令牌也换不回访问令牌，请求层已清掉会话）：回登录页，带上原路径
        if (!authStore.isAuthenticated) {
          return {
            path: LOGIN_PATH,
            query: { redirect: to.fullPath },
            replace: true,
          }
        }

        // 不能静默吞掉：这里失败等于整个会话拿不到任何动态路由，
        // 之后每次导航都匹配不到而落 404，且无从查起
        // 失败时权限没写进 store，isRoutesLoaded 仍为假，下一次导航会重试，一次偶发失败不会把应用锁死在 404
        console.error('[router] 动态路由加载失败', error)
        return { path: SERVER_ERROR_PATH, replace: true }
      }

      // 刚经模仿换了身份：不拿本地那份偏好给新身份播种
      if (takeIdentitySwitchedMarker()) {
        markPreferenceIdentitySwitched()
      }
      // 刷新恢复会话：进入应用前拉取后端偏好并应用（覆盖本地），避免闪烁
      // 单独 try：偏好同步是锦上添花，失败不该连累已经建好的路由表
      try {
        await hydratePreferencesFromBackend()
      }
      catch (error) {
        console.error('[preferences] 偏好同步失败，已跳过', error)
      }
      // 按 path + query + hash 三段重进，两种写法都不能用：
      // 1) { path: to.fullPath }：vue-router 不解析 path 里的查询串，含 ?query#hash 的 fullPath
      //    塞进 path 会把两者静默丢掉。这条分支只在「本次会话首次装载动态路由」时命中，
      //    也就是刷新页面/直接打开深链——正是查询参数最要紧的场景：带筛选条件的分享链接、
      //    OAuth 回调的 ?code=、登录后按 redirect 回跳的带参地址
      // 2) { ...to }：会把 name 与 matched 一并带上，而 vue-router 优先按 name 解析；
      //    此刻动态路由刚装好、to 仍是装载前的匹配结果（通常是 404 兜底），重进会直接落回 404
      return {
        path: to.path,
        query: to.query,
        hash: to.hash,
        replace: true,
      }
    }

    // 落点纠正：根路径去首页；默认首页不在菜单里就换成这个人的首页；其余没匹配上的去 404
    const resolvedHomePath = accessStore.homePath || HOME_PATH
    if (to.path === '/') {
      return { path: resolvedHomePath, replace: true }
    }
    const notFound = isNotFoundRoute(to)
    if (to.path === HOME_PATH && resolvedHomePath !== HOME_PATH && notFound) {
      return { path: resolvedHomePath, replace: true }
    }
    if (notFound && to.path !== NOT_FOUND_PATH) {
      return { path: NOT_FOUND_PATH, replace: true }
    }

    // 权限检查
    const { roles, permissions } = to.meta as {
      roles?: string[]
      permissions?: string[]
    }

    // 路由声明了角色或权限码，满足任意一个即可进入
    if (roles?.length || permissions?.length) {
      const hasAccess = roles?.some(r => userStore.hasRole(r))
        || permissions?.some(p => userStore.hasPermission(p))

      if (!hasAccess) {
        return { path: FORBIDDEN_PATH, replace: true }
      }
    }

    // 独立公共页（控制中心等，meta.standalone）不挂主布局、不进入标签栏
    // 403 / 404 / 500 同样不挂主布局：进了标签栏，回到主布局还留着一个点回去就是错误页的标签
    if (to.meta?.standalone || WHITE_LIST.includes(to.path)) {
      return true
    }

    tabbarStore.ensureTab(toTab(to))
    // 关了访问历史：只留当前页与不能关的标签
    if (!appStore.tabbarVisitHistory) {
      tabbarStore.closeOthers(to.fullPath)
    }
    // 超过标签上限：关掉最靠前的一个可关闭标签
    if (appStore.tabbarMaxCount > 0 && tabbarStore.tabs.length > appStore.tabbarMaxCount) {
      const removable = tabbarStore.tabs.find(tab => tab.closable && tab.path !== to.fullPath)
      if (removable) {
        tabbarStore.removeTab(removable.path)
      }
    }

    return true
  })

  // 导航落定：收起进度条与加载遮罩，写浏览器标题
  router.afterEach((to) => {
    const appStore = useAppStore()

    // 重定向链上 beforeEach 会连开好几笔而 afterEach 只走一次，一次清干净
    loadingBar.finishAll()
    if (appStore.transitionLoading) {
      appStore.setPageLoading(false)
    }

    applyDocumentTitle(to)
  })

  /** 「页面打不开」的提示还开着：连着点几个打不开的页面只提示一次 */
  let loadFailurePrompted = false

  // 导航抛错（多半是页面代码加载失败）：进度条报错，遮罩同样收起，再提示用户刷新
  router.onError((_error, to) => {
    const appStore = useAppStore()
    loadingBar.error()
    if (loadFailurePrompted) {
      return
    }
    loadFailurePrompted = true
    void promptReload(router, to).finally(() => {
      loadFailurePrompted = false
    })
    if (appStore.transitionLoading) {
      appStore.setPageLoading(false)
    }
  })
}
