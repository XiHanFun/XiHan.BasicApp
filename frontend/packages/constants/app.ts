/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

// ==================== 主题模式 ====================

export const THEME_DARK = 'dark'
export const THEME_LIGHT = 'light'
export const THEME_AUTO = 'auto'

// ==================== 默认配置 ====================

export const DEFAULT_LOCALE = 'en-US'
/** 已上架语言（与 i18n 实例载入的语言包一一对应，由 i18n-instance.test.ts 守门） */
export const SUPPORTED_LOCALES = [
  'en-US',
  'zh-CN',
  'zh-TW',
  'ja-JP',
  'ko-KR',
  'de-DE',
  'es-ES',
  'fr-FR',
  'pt-BR',
  'ru-RU',
] as const
/**
 * 每种语言用它自己的名字，不随界面语言翻译：看不懂当前界面的人也认得出自己的语言
 * 次序即下拉里的次序
 */
export const LOCALE_NAMES = {
  'zh-CN': '简体中文',
  'zh-TW': '正體中文',
  'en-US': 'English',
  'ja-JP': '日本語',
  'ko-KR': '한국어',
  'de-DE': 'Deutsch',
  'es-ES': 'Español',
  'fr-FR': 'Français',
  'pt-BR': 'Português (Brasil)',
  'ru-RU': 'Русский',
} as const satisfies Record<(typeof SUPPORTED_LOCALES)[number], string>
/** 语言下拉的候选，用各自的本名 */
export const LOCALE_OPTIONS = Object.entries(LOCALE_NAMES).map(([value, label]) => ({ value, label }))
/** 浏览器语言全部不受支持时的退回语言：外语用户读英文比读中文容易 */
export const FALLBACK_LOCALE = 'en-US'
export const DEFAULT_THEME = THEME_LIGHT
export const DEFAULT_PAGE_SIZE = 20
export const TOKEN_EXPIRES_IN = 7 * 24 * 60 * 60 * 1000
export const DEFAULT_THEME_COLOR = '#5887f7'
export const DEFAULT_LAYOUT_MODE = 'side'
export const DEFAULT_UI_RADIUS = 0.25
export const DEFAULT_FONT_SIZE = 14

// ==================== 界面密度 ====================

/** 对应 XiHan.UI 的 data-density 轴：comfortable 控件 sm 28 / md 32 / lg 36，compact 收到 24 / 28 / 32 */
export const UI_DENSITY_COMFORTABLE = 'comfortable'
export const UI_DENSITY_COMPACT = 'compact'
export const UI_DENSITIES = [UI_DENSITY_COMFORTABLE, UI_DENSITY_COMPACT] as const
export type UiDensity = (typeof UI_DENSITIES)[number]
/** 缺省宽松：组件库的宽松档即字段 28 / 按钮 32 */
export const DEFAULT_UI_DENSITY: UiDensity = UI_DENSITY_COMFORTABLE

// ==================== 字重 ====================

/**
 * 全站文字的粗细：细 / 标准 / 加粗
 *
 * 只分三档：界面用系统字体，微软雅黑只有细、常规、粗三种字形，再细分也看不出差别
 */
export const FONT_WEIGHTS = ['light', 'regular', 'bold'] as const
export type FontWeight = (typeof FONT_WEIGHTS)[number]
/** 缺省标准：不写 data-font-weight 时就是组件库的字重 */
export const DEFAULT_FONT_WEIGHT: FontWeight = 'regular'

// ==================== 图表 ====================

/** 对应 XiHan.UI 的 data-xh-chart-palette：主题单色 / 多彩分类 / 柔和品牌 / 莫兰迪柔彩，整套换掉图表的分类色槽与色块内文字 */
export const CHART_PALETTES = [
  'monochrome',
  'categorical',
  'brand',
  'muted',
] as const
export type ChartPalette = (typeof CHART_PALETTES)[number]
/** 缺省多彩分类：组件库不写 data-xh-chart-palette 时就是这套 */
export const DEFAULT_CHART_PALETTE: ChartPalette = 'categorical'

// ==================== 主题颜色预设 ====================

export interface ThemeColorPreset {
  color: string
  nameKey: string
}

/** 默认色之外的预设：饱和、明亮而不刺眼的常见现代色，不分色系；其余颜色走自定义取色 */
export const THEME_COLOR_PRESETS: ThemeColorPreset[] = [
  { color: '#8B5CF6', nameKey: 'preference.appearance.color.preset.violet' },
  { color: '#EC4899', nameKey: 'preference.appearance.color.preset.rose' },
  { color: '#EF4444', nameKey: 'preference.appearance.color.preset.vermilion' },
  { color: '#F97316', nameKey: 'preference.appearance.color.preset.orange' },
  { color: '#F59E0B', nameKey: 'preference.appearance.color.preset.amber' },
  { color: '#10B981', nameKey: 'preference.appearance.color.preset.emerald' },
  { color: '#06B6D4', nameKey: 'preference.appearance.color.preset.cyan' },
]

export const ALL_THEME_COLORS = [
  DEFAULT_THEME_COLOR,
  ...THEME_COLOR_PRESETS.map(preset => preset.color),
]
