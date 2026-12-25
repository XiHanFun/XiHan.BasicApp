/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/// <reference types="vite/client" />

/** 构建期由 vite.config 注入的应用版本（package.json 的 version） */
declare const __APP_VERSION__: string
declare const __APP_NAME__: string
declare const __APP_BUILD_TIME__: string
declare const __APP_BUILD_STAMP__: string
/** 构建期解析出的前端生产依赖：包名 → 真实版本 */
declare const __APP_DEPENDENCIES__: Record<string, string>
/** 构建期解析出的前端开发依赖：包名 → 真实版本 */
declare const __APP_DEV_DEPENDENCIES__: Record<string, string>

interface ImportMetaEnv {
  readonly VITE_API_BASE_URL?: string
  readonly VITE_DEV_PROXY_TARGET?: string
  readonly VITE_PORT?: string
  /** 缺省的系统名：站点设置里没有时用，index.html 的标题也取它 */
  readonly VITE_APP_TITLE: string
  /** 页面描述：只用在 index.html 的 description，供搜索引擎作结果摘要，界面上不显示 */
  readonly VITE_APP_META_DESCRIPTION: string
  /** 缺省的 Logo 与浏览器图标：站点设置里没有时用，index.html 的图标也取它 */
  readonly VITE_APP_LOGO: string
  /** 登录页缺省的标语：站点设置里没有时用；为空即用界面自带的各语言文案 */
  readonly VITE_APP_SUBTITLE?: string
  /** 登录页缺省的说明（标语下面那句）：站点设置里没有时用；为空即用界面自带的各语言文案 */
  readonly VITE_APP_DESCRIPTION?: string
  /** 登录相关页面缺省填进租户框的租户 ID：访问的域名没有绑定租户时用；为空即不填 */
  readonly VITE_APP_TENANT?: string
  /** 新版欢迎页开关：设为 false 即不出现（缺省开） */
  readonly VITE_APP_WELCOME?: string
  /** 界面与页面引导开关：设为 false 即不自动播放、也不出重看入口（缺省开） */
  readonly VITE_APP_GUIDE?: string
  /** 首页兜底路径（壳层固定首页标签、守卫重定向） */
  readonly VITE_HOME_PATH?: string
  /** 路由模式：history 用 HTML5 历史，其余（缺省 hash）用 # 路由；静态托管不配回退规则时用 hash */
  readonly VITE_ROUTER_HISTORY?: string
  /** 部署子路径（缺省 /） */
  readonly VITE_BASE?: string
  /** 实时 Hub 路径；为空即不建实时连接 */
  readonly VITE_REALTIME_HUB?: string
  readonly VITE_API_PREFIX?: string
}

interface ImportMeta {
  readonly env: ImportMetaEnv
}

declare module '*.vue' {
  import type { DefineComponent } from 'vue'

  const component: DefineComponent<object, object, unknown>
  export default component
}
