/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Component } from 'vue'
import type { WelcomeChapterHighlight, WelcomeChapterItem, WelcomeDemoHighlight, WelcomeTone } from '~/stores'
import { registerWelcomeHighlights, useAppContext, useAppStore, useAuthStore, useLayoutBridgeStore } from '~/stores'
import { passkeysSupported } from '~/utils'

/** 壳层这几屏介绍的版本线 */
const RELEASE = '6.0'

/** 一条章节条目：标识、图标，挂在页面上时再给页面编码 */
type ItemEntry = readonly [key: string, icon: string, page?: string]

/** 章节里的一屏演示：标识、排序、图标、演示的条目与演示组件 */
interface TopicEntry {
  key: string
  order: number
  icon: string
  covers: readonly string[]
  demo: () => Promise<{ default: Component }>
  page?: string
  when?: () => boolean | Promise<boolean>
}

/** 四款设计器各自所在的页面：一个都看不到时设计器那一章不出现 */
const DESIGNER_PAGES = {
  flow: 'workflow.definitions',
  form: 'forms.templates',
  print: 'printing.print-templates',
  report: 'reporting.reports',
} as const

let registered = false

/** 当前用户看得到这些页面里的任意一个 */
function seesAnyPage(...codes: string[]): boolean {
  const pages = new Set(useAuthStore().permissions?.pages ?? [])
  return codes.some(code => pages.has(code))
}

/** 章节条目的标题按 welcome.chapters.<章>.items.<条目>.title 取 */
function chapterItems(chapter: string, entries: readonly ItemEntry[]): WelcomeChapterItem[] {
  return entries.map(([key, icon, page]) => ({
    key,
    icon,
    titleKey: `welcome.chapters.${chapter}.items.${key}.title`,
    ...(page
      ? { page }
      : {}),
  }))
}

/** 登记一个章节屏，分类、标题与说明的文案键都由 key 拼出 */
function chapter(
  key: string,
  order: number,
  icon: string,
  tone: WelcomeTone,
  entries: readonly ItemEntry[],
  extra: Partial<WelcomeChapterHighlight> = {},
): WelcomeChapterHighlight {
  return {
    release: RELEASE,
    key,
    order,
    icon,
    tone,
    categoryKey: `welcome.chapters.${key}.category`,
    titleKey: `welcome.chapters.${key}.title`,
    descriptionKey: `welcome.chapters.${key}.description`,
    items: chapterItems(key, entries),
    ...extra,
  }
}

/** 章节里的演示屏：类目沿用章的类目，要点由演示的条目的标题充当，文案键按 welcome.chapters.<章>.pages.<屏> 取 */
function topics(chapterKey: string, tone: WelcomeTone, entries: readonly TopicEntry[]): WelcomeDemoHighlight[] {
  return entries.map(entry => ({
    release: RELEASE,
    key: `${chapterKey}-${entry.key}`,
    order: entry.order,
    icon: entry.icon,
    tone,
    categoryKey: `welcome.chapters.${chapterKey}.category`,
    titleKey: `welcome.chapters.${chapterKey}.pages.${entry.key}.title`,
    descriptionKey: `welcome.chapters.${chapterKey}.pages.${entry.key}.description`,
    pointKeys: [],
    covers: entry.covers,
    demo: entry.demo,
    ...(entry.page
      ? { page: entry.page }
      : {}),
    ...(entry.when
      ? { when: entry.when }
      : {}),
  }))
}

/**
 * 登记壳层自己的亮点：四章（框架、组件库、设计器、应用），每章一个章节屏领起，后面是把相关条目并在一起演示的几屏
 * 应用那一章另有界面、命令面板、灵动岛、通行密钥几屏；聊天、工作台两屏由各自模块的 setup 钩子登记，排序号与这里穿插
 */
export function registerShellWelcomeHighlights(): void {
  if (registered)
    return
  registered = true
  const profile = useAppContext().shellRoutes.profile
  const designersVisible = (): boolean => seesAnyPage(...Object.values(DESIGNER_PAGES))

  registerWelcomeHighlights(
    chapter('framework', 100, 'lucide:cpu', 'info', [
      ['microkernel', 'lucide:cpu'],
      ['capability_graph', 'lucide:waypoints'],
      ['pipeline', 'lucide:workflow'],
      ['protocols', 'lucide:share-2'],
      ['ai_tools', 'lucide:bot'],
      ['errors', 'lucide:languages'],
      ['aot', 'lucide:zap'],
      ['defaults', 'lucide:boxes'],
      ['plugins', 'lucide:puzzle'],
      ['tenancy', 'lucide:building'],
      ['security', 'lucide:lock-keyhole'],
      ['caching', 'lucide:database-zap'],
      ['workflow', 'lucide:git-branch'],
      ['messaging', 'lucide:send'],
      ['scheduling', 'lucide:calendar-clock'],
    ], {
      art: () => import('~/components/glass-art/XLayersArt.vue'),
    }),
    ...topics('framework', 'info', [
      {
        key: 'kernel',
        order: 110,
        icon: 'lucide:cpu',
        covers: ['microkernel', 'capability_graph', 'pipeline'],
        demo: () => import('./demos/chapters/WelcomeFrameworkKernelDemo.vue'),
      },
      {
        key: 'contract',
        order: 120,
        icon: 'lucide:share-2',
        covers: ['protocols', 'ai_tools', 'errors'],
        demo: () => import('./demos/chapters/WelcomeFrameworkContractDemo.vue'),
      },
      {
        key: 'lean',
        order: 130,
        icon: 'lucide:zap',
        covers: ['aot', 'defaults', 'plugins'],
        demo: () => import('./demos/chapters/WelcomeFrameworkLeanDemo.vue'),
      },
      {
        key: 'data',
        order: 140,
        icon: 'lucide:building',
        covers: ['tenancy', 'security', 'caching'],
        demo: () => import('./demos/chapters/WelcomeFrameworkDataDemo.vue'),
      },
      {
        key: 'async',
        order: 150,
        icon: 'lucide:git-branch',
        covers: ['workflow', 'messaging', 'scheduling'],
        demo: () => import('./demos/chapters/WelcomeFrameworkAsyncDemo.vue'),
      },
    ]),
    chapter('ui', 200, 'lucide:component', 'success', [
      ['headless', 'lucide:brain-circuit'],
      ['parity', 'lucide:blocks'],
      ['zero_deps', 'lucide:package-check'],
      ['components', 'lucide:layout-grid'],
      ['charts', 'lucide:chart-column'],
      ['table', 'lucide:table'],
      ['environment', 'lucide:sun-moon'],
      ['tokens', 'lucide:swatch-book'],
      ['brand', 'lucide:palette'],
      ['skins', 'lucide:layers'],
      ['a11y', 'lucide:accessibility'],
      ['locales', 'lucide:globe'],
      ['backgrounds', 'lucide:sparkles'],
      ['sound', 'lucide:audio-lines'],
      ['designer_kit', 'lucide:drafting-compass'],
    ], {
      art: () => import('~/components/glass-art/XPillarsArt.vue'),
    }),
    ...topics('ui', 'success', [
      {
        key: 'headless',
        order: 210,
        icon: 'lucide:brain-circuit',
        covers: ['headless', 'parity', 'zero_deps'],
        demo: () => import('./demos/chapters/WelcomeUiHeadlessDemo.vue'),
      },
      {
        key: 'components',
        order: 220,
        icon: 'lucide:layout-grid',
        covers: ['components', 'charts', 'table'],
        demo: () => import('./demos/chapters/WelcomeUiComponentsDemo.vue'),
      },
      {
        key: 'theme',
        order: 230,
        icon: 'lucide:swatch-book',
        covers: ['environment', 'tokens', 'brand'],
        demo: () => import('./demos/chapters/WelcomeUiThemeDemo.vue'),
      },
      {
        key: 'craft',
        order: 240,
        icon: 'lucide:accessibility',
        covers: ['skins', 'a11y', 'locales'],
        demo: () => import('./demos/chapters/WelcomeUiCraftDemo.vue'),
      },
      {
        key: 'expressive',
        order: 250,
        icon: 'lucide:sparkles',
        covers: ['backgrounds', 'sound', 'designer_kit'],
        demo: () => import('./demos/chapters/WelcomeUiExpressiveDemo.vue'),
      },
    ]),
    chapter('designers', 300, 'lucide:pen-tool', 'warning', [
      ['shell', 'lucide:panels-top-left'],
      ['history', 'lucide:undo-2'],
      ['shortcuts', 'lucide:keyboard'],
      ['flow_canvas', 'lucide:workflow', DESIGNER_PAGES.flow],
      ['flow_engine', 'lucide:route', DESIGNER_PAGES.flow],
      ['flow_trace', 'lucide:activity', 'workflow.instances'],
      ['form_fields', 'lucide:blocks', DESIGNER_PAGES.form],
      ['form_rules', 'lucide:list-checks', DESIGNER_PAGES.form],
      ['form_preview', 'lucide:monitor-smartphone', DESIGNER_PAGES.form],
      ['print_paging', 'lucide:files', DESIGNER_PAGES.print],
      ['print_direct', 'lucide:printer', DESIGNER_PAGES.print],
      ['print_ruler', 'lucide:ruler', DESIGNER_PAGES.print],
      ['report_pivot', 'lucide:sheet', DESIGNER_PAGES.report],
      ['report_charts', 'lucide:chart-pie', DESIGNER_PAGES.report],
      ['report_linking', 'lucide:mouse-pointer-click', DESIGNER_PAGES.report],
    ], {
      // 四款设计器都随可选模块装配：一个都看不到时整章不出现
      when: designersVisible,
      art: () => import('~/components/glass-art/XPanelsArt.vue'),
    }),
    ...topics('designers', 'warning', [
      {
        key: 'shell',
        order: 310,
        icon: 'lucide:panels-top-left',
        covers: ['shell', 'history', 'shortcuts'],
        demo: () => import('./demos/chapters/WelcomeDesignerShellDemo.vue'),
        when: designersVisible,
      },
      {
        key: 'flow',
        order: 320,
        icon: 'lucide:workflow',
        covers: ['flow_canvas', 'flow_engine', 'flow_trace'],
        demo: () => import('./demos/chapters/WelcomeDesignerFlowDemo.vue'),
        page: DESIGNER_PAGES.flow,
      },
      {
        key: 'form',
        order: 330,
        icon: 'lucide:blocks',
        covers: ['form_fields', 'form_rules', 'form_preview'],
        demo: () => import('./demos/chapters/WelcomeDesignerFormDemo.vue'),
        page: DESIGNER_PAGES.form,
      },
      {
        key: 'print',
        order: 340,
        icon: 'lucide:printer',
        covers: ['print_paging', 'print_direct', 'print_ruler'],
        demo: () => import('./demos/chapters/WelcomeDesignerPrintDemo.vue'),
        page: DESIGNER_PAGES.print,
      },
      {
        key: 'report',
        order: 350,
        icon: 'lucide:chart-pie',
        covers: ['report_pivot', 'report_charts', 'report_linking'],
        demo: () => import('./demos/chapters/WelcomeDesignerReportDemo.vue'),
        page: DESIGNER_PAGES.report,
      },
    ]),
    chapter('app', 400, 'lucide:layout-template', 'brand', [
      ['contract', 'lucide:file-code-2'],
      ['database', 'lucide:database'],
      ['plugins', 'lucide:plug', 'plugins.installed'],
      ['tenancy', 'lucide:building-2'],
      ['permissions', 'lucide:shield-check'],
      ['field_security', 'lucide:eye-off'],
      ['protection', 'lucide:shield-alert'],
      ['auditing', 'lucide:scroll-text'],
      ['sign_in', 'lucide:key-round'],
      ['experience', 'lucide:paintbrush'],
      ['efficiency', 'lucide:command'],
      ['workbench', 'lucide:layout-dashboard', 'workbench.dashboard'],
      ['chat', 'lucide:messages-square', 'chat.conversations'],
      ['approvals', 'lucide:stamp', 'workflow.approvals'],
      ['ai', 'lucide:bot-message-square', 'ai.assistants'],
    ], {
      art: () => import('~/components/glass-art/XCubeArt.vue'),
    }),
    ...topics('app', 'brand', [
      {
        key: 'platform',
        order: 405,
        icon: 'lucide:file-code-2',
        covers: ['contract', 'database', 'plugins'],
        demo: () => import('./demos/chapters/WelcomeAppPlatformDemo.vue'),
      },
      {
        key: 'access',
        order: 410,
        icon: 'lucide:shield-check',
        covers: ['tenancy', 'permissions', 'field_security'],
        demo: () => import('./demos/chapters/WelcomeAppAccessDemo.vue'),
      },
      {
        key: 'security',
        order: 415,
        icon: 'lucide:scroll-text',
        covers: ['protection', 'auditing'],
        demo: () => import('./demos/chapters/WelcomeAppSecurityDemo.vue'),
      },
      {
        key: 'work',
        order: 450,
        icon: 'lucide:stamp',
        covers: ['approvals', 'ai'],
        demo: () => import('./demos/chapters/WelcomeAppWorkDemo.vue'),
        when: () => seesAnyPage('workflow.approvals', 'ai.assistants'),
      },
    ]),
    {
      release: RELEASE,
      key: 'passkey',
      order: 420,
      icon: 'lucide:key-round',
      tone: 'success',
      categoryKey: 'welcome.passkey.category',
      titleKey: 'welcome.passkey.title',
      descriptionKey: 'welcome.passkey.description',
      pointKeys: ['welcome.passkey.point_passkey', 'welcome.passkey.point_two_factor', 'welcome.passkey.point_devices'],
      covers: ['sign_in'],
      demo: () => import('./demos/WelcomePasskeyDemo.vue'),
      // 浏览器不支持、或登录方式里没开放通行密钥时，这一屏不出现
      when: async () => passkeysSupported() && (await useAppContext().apis.getLoginConfigApi()).loginMethods.includes('passkey'),
      // 通行密钥在个人中心里添加；应用没有登记个人中心的路由时不给入口
      action: profile
        ? { labelKey: 'welcome.passkey.action', to: profile }
        : undefined,
    },
    {
      release: RELEASE,
      key: 'shell',
      order: 425,
      icon: 'lucide:panel-left',
      tone: 'brand',
      categoryKey: 'welcome.shell.category',
      titleKey: 'welcome.shell.title',
      descriptionKey: 'welcome.shell.description',
      pointKeys: ['welcome.shell.point_layout', 'welcome.shell.point_theme', 'welcome.shell.point_sync'],
      covers: ['experience'],
      demo: () => import('./demos/WelcomeShellDemo.vue'),
      action: {
        labelKey: 'welcome.shell.action',
        run: () => useLayoutBridgeStore().requestOpenPreferenceDrawer(),
      },
    },
    {
      release: RELEASE,
      key: 'command',
      order: 430,
      icon: 'lucide:command',
      tone: 'info',
      categoryKey: 'welcome.command.category',
      titleKey: 'welcome.command.title',
      descriptionKey: 'welcome.command.description',
      pointKeys: ['welcome.command.point_palette', 'welcome.command.point_tabs', 'welcome.command.point_split'],
      covers: ['efficiency'],
      demo: () => import('./demos/WelcomeCommandDemo.vue'),
      // 偏好里把搜索入口关掉的人看不到命令面板，这一屏随之不出现
      when: () => useAppStore().widgetSearchPlacement !== 'hidden',
      action: {
        labelKey: 'welcome.command.action',
        run: () => useLayoutBridgeStore().requestOpenGlobalSearch(),
      },
    },
    {
      release: RELEASE,
      key: 'island',
      order: 435,
      icon: 'lucide:rectangle-horizontal',
      tone: 'success',
      categoryKey: 'welcome.island.category',
      titleKey: 'welcome.island.title',
      descriptionKey: 'welcome.island.description',
      pointKeys: ['welcome.island.point_export', 'welcome.island.point_sync', 'welcome.island.point_call'],
      covers: ['efficiency'],
      demo: () => import('./demos/WelcomeIslandDemo.vue'),
      when: () => useAppStore().widgetDynamicIsland,
    },
  )
}
