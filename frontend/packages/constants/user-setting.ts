/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

// ==================== 用户设置（全场景跨端同步） ====================
// 与后端 XiHan.BasicApp.Identity 的 UserSettingScene 枚举对齐：
// 一条用户设置记录由 (scene, settingKey) 唯一定位，覆盖偏好设置 / 页面设置等全部场景

/**
 * 用户设置场景（值与后端 UserSettingScene 枚举一致）
 */
export const UserSettingScene = {
  /** 偏好/全局：应用偏好（主题/外观/布局/组件/快捷键）、收藏夹等全局用户级设置，按 settingKey 区分 */
  Preference: 0,
  /** 页面设置：列表页列设置/视图/搜索等（settingKey 为 pageCode） */
  Page: 1,
} as const

/** 用户设置场景取值类型（与同名常量对象有意合并声明） */
// eslint-disable-next-line ts/no-redeclare
export type UserSettingScene = typeof UserSettingScene[keyof typeof UserSettingScene]

/** 应用偏好设置键（主题/外观/布局/组件/快捷键，偏好场景下） */
export const PREFERENCE_SETTING_KEY = 'global'

/** 收藏夹设置键（偏好场景下） */
export const FAVORITES_SETTING_KEY = 'favorites'

/**
 * 本端会话标识（每标签页唯一）：保存用户设置时随请求上行，
 * 后端推送 UserSettingChanged 时原样回传 sourceClientId，本端据此过滤自身回显
 */
export const USER_SETTING_CLIENT_ID = globalThis.crypto?.randomUUID?.() ?? `${Date.now()}-${Math.random().toString(36).slice(2)}`

/** UserSettingChanged 实时推送载荷（后端 user-settings.update 写入后推送，枚举按名称，与契约一致） */
export interface UserSettingChangedPayload {
  scene: 'Page' | 'Preference'
  settingKey: string
  settingValue?: null | string
  sourceClientId?: null | string
  /** 变更来源标记：主题切换的点击位置（视口百分比 'x,y'），由发起端携带、服务端原样中转 */
  origin?: null | string
}
