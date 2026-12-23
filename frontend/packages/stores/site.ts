/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ResponseOf } from '~/contracts'
import { defineStore } from 'pinia'
import { computed, ref, shallowRef } from 'vue'
import { site as siteApi } from '~/contracts'
import { endpointUrl } from '~/request'
import { setDemoReadOnly } from './helpers'
import { SetupStoreId } from './store-ids'

/** 生效的站点设置（后端 site.resolve） */
export type SiteProfile = ResponseOf<'site.resolve'>['profile']

/** 站点设置里没有系统名时的名称，取 .env 的 VITE_APP_TITLE（index.html 的标题也用它） */
export const DEFAULT_SITE_NAME = import.meta.env.VITE_APP_TITLE

/** 站点设置里没有 Logo 时的图标，取 .env 的 VITE_APP_LOGO（index.html 的浏览器图标也用它） */
export const DEFAULT_SITE_LOGO = import.meta.env.VITE_APP_LOGO

/** 站点设置里没有登录页标语时的标语，取 .env 的 VITE_APP_SUBTITLE；没配为 null，登录页用界面自带的 */
export const DEFAULT_SITE_SUBTITLE = import.meta.env.VITE_APP_SUBTITLE || null

/** 站点设置里没有登录页说明时的说明，取 .env 的 VITE_APP_DESCRIPTION；没配为 null，登录页用界面自带的 */
export const DEFAULT_SITE_DESCRIPTION = import.meta.env.VITE_APP_DESCRIPTION || null

/** 登录相关页面缺省填进租户框的租户，取 .env 的 VITE_APP_TENANT；没配为空串，租户框留空 */
export const DEFAULT_SITE_TENANT = import.meta.env.VITE_APP_TENANT || ''

/** 站点素材的访问地址，没设置为 null */
function assetUrl(asset: { url: string } | null | undefined): null | string {
  return asset
    ? endpointUrl(asset.url)
    : null
}

/**
 * 版权的年份：起始年份到今年；没设起始年份或就是今年时只写今年
 * @param since 起始年份
 */
function copyrightYears(since: null | string | undefined): string {
  const current = String(new Date().getFullYear())
  return since && since !== current
    ? `${since}-${current}`
    : current
}

/** 把浏览器图标换成站点的 */
function applyFavicon(href: string): void {
  if (typeof document === 'undefined')
    return
  let link = document.querySelector<HTMLLinkElement>('link[rel~="icon"]')
  // 页面里没有图标标签就补一个
  if (!link) {
    link = document.createElement('link')
    link.rel = 'icon'
    document.head.appendChild(link)
  }
  if (link.getAttribute('href') !== href)
    link.href = href
}

/**
 * 站点设置与租户品牌：系统名、Logo、浏览器图标、登录页与页脚
 * 后端是真源：启动时与登录态、所在租户变化时取 site.resolve（没登录按访问的域名找租户，只用于展示与预填租户框）
 */
export const useSiteStore = defineStore(SetupStoreId.Site, () => {
  const profile = shallowRef<null | SiteProfile>(null)
  /** 没登录时按域名找到的租户 */
  const tenantId = ref<null | string>(null)
  /** 只读演示环境：写入一律被拒，壳层显示只读标识、用户设置只存本机 */
  const demoReadOnly = ref(false)
  /** 登录相关页面填进租户框的初值：域名绑定的租户优先，没有才用缺省的；只是方便，登录仍由后端按账号判定 */
  const loginTenant = computed(() => tenantId.value ?? DEFAULT_SITE_TENANT)

  const name = computed(() => profile.value?.name || DEFAULT_SITE_NAME)
  const subtitle = computed(() => profile.value?.subtitle || DEFAULT_SITE_SUBTITLE)
  const description = computed(() => profile.value?.description || DEFAULT_SITE_DESCRIPTION)
  const logo = computed(() => assetUrl(profile.value?.logo) ?? DEFAULT_SITE_LOGO)
  const favicon = computed(() => assetUrl(profile.value?.favicon) ?? logo.value)
  const copyright = computed(() => ({
    owner: profile.value?.copyrightOwner ?? null,
    url: profile.value?.copyrightUrl ?? null,
    years: copyrightYears(profile.value?.copyrightSince),
    icp: profile.value?.icp ?? null,
    icpUrl: profile.value?.icpUrl ?? null,
  }))

  /** 用取到的设置替换当前的，并换上浏览器图标 */
  function apply(resolved: ResponseOf<'site.resolve'>): void {
    profile.value = resolved.profile
    tenantId.value = resolved.tenantId ?? null
    demoReadOnly.value = resolved.demoReadOnly
    setDemoReadOnly(resolved.demoReadOnly)
    applyFavicon(favicon.value)
  }

  /** 取生效的站点设置；登录了按令牌里的租户，没登录按当前访问的主机名 */
  async function load(): Promise<void> {
    apply(await siteApi.resolve({ host: window.location.host }))
  }

  return {
    profile,
    tenantId,
    demoReadOnly,
    loginTenant,
    name,
    subtitle,
    description,
    logo,
    favicon,
    copyright,
    apply,
    load,
  }
})
