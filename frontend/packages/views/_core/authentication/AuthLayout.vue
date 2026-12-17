<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { LoginFormAlign } from './LoginToolbar.vue'
import { computed, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute } from 'vue-router'
import { CODE_LOGIN_PATH, EMAIL_LOGIN_PATH, FOUNDATION_PROJECTS, LOGIN_PATH, QRCODE_LOGIN_PATH } from '~/constants'
import { useAppContext, useAppStore, useSiteStore } from '~/stores'
import AuthEntrySwitcher from './AuthEntrySwitcher.vue'
import LoginToolbar from './LoginToolbar.vue'
import { useAuthNotice } from './use-auth-notice'

/**
 * 认证页外框：登录、注册、找回密码与第三方登录回调共用的背景、玻璃卡片与页脚，子页在表单面板里切换
 *
 * 表单面板的位置由右上角工具条切换，只在本页生效；登录的几种入口外面再套入口切换器，只列登录配置开放的方式
 * 只读演示环境下常驻一条提示，不占表单
 */
defineOptions({ name: 'AuthLayout' })

const formAlign = ref<LoginFormAlign>('right')
const { t } = useI18n()
const route = useRoute()
const appStore = useAppStore()

const site = useSiteStore()
const appTitle = computed(() => site.name)
const appLogo = computed(() => site.logo)
const appSubtitle = computed(() => site.subtitle)
const appDescription = computed(() => site.description)
const copyright = computed(() => site.copyright)

/** 只读演示环境：登录相关页面都挂着这条提示，进了系统由顶栏的标识接着提醒 */
const demoNotice = useAuthNotice('warning')
watch(() => site.demoReadOnly, (readOnly) => {
  if (readOnly) {
    demoNotice.show(() => ({
      title: t('page.auth.demo_title'),
      description: t('page.auth.demo_description'),
    }))
  }
  else {
    demoNotice.hide()
  }
}, { immediate: true })

const showFooter = computed(
  () => appStore.footerEnable && (appStore.footerShowCopyright || appStore.footerShowDevInfo),
)
const showEntryTabs = computed(() =>
  [
    LOGIN_PATH,
    CODE_LOGIN_PATH,
    EMAIL_LOGIN_PATH,
    QRCODE_LOGIN_PATH,
  ].includes(route.path),
)

/** 登录设置开放的方式：切换器只列这些入口；取到之前为 null */
const loginMethods = ref<string[] | null>(null)
const { apis } = useAppContext()

onMounted(async () => {
  loginMethods.value = (await apis.getLoginConfigApi()).loginMethods
})

const appVersion = __APP_VERSION__
const appBuildTime = __APP_BUILD_TIME__
const appRepository = __APP_REPOSITORY__
const appName = __APP_NAME__
</script>

<template>
  <div
    class="auth-page relative min-h-screen overflow-hidden bg-[hsl(var(--background-deep))] text-[hsl(var(--foreground))]"
  >
    <div class="overflow-hidden absolute inset-0 pointer-events-none">
      <div
        class="auth-blob auth-blob--1 absolute size-177 rounded-full bg-[hsl(var(--primary)/0.24)] blur-[100px]"
      />
      <div
        class="auth-blob auth-blob--2 absolute size-149 rounded-full bg-[hsl(var(--info)/0.20)] blur-[120px]"
      />
      <div
        class="auth-blob auth-blob--3 absolute size-166 rounded-full bg-[hsl(var(--success)/0.16)] blur-[100px]"
      />
    </div>

    <LoginToolbar @layout-change="(align) => (formAlign = align)" />

    <!-- 小屏上下各留 80px：上面给绝对定位的工具条（16 + 42）让路，下面给页脚折成两行（约 65）让路；
         宽屏两者都够不着卡片，退回 56 -->
    <div
      class="relative z-[1] mx-auto flex min-h-screen w-full max-w-406 items-center px-4 py-20 sm:px-8 sm:py-14"
    >
      <div
        class="app-glass relative w-full overflow-hidden rounded-[30px]"
      >
        <div
          class="grid relative grid-cols-1 w-full"
          :class="{
            'lg:grid-cols-[520px_1fr]': formAlign === 'left',
            'lg:grid-cols-1': formAlign === 'center',
            'lg:grid-cols-[1fr_520px]': formAlign === 'right',
          }"
        >
          <!-- 插图面板 -->
          <div
            class="relative hidden overflow-hidden bg-[hsl(var(--muted)/0.5)] px-10 py-14 lg:flex lg:flex-col xl:px-14 xl:py-16"
            :class="{
              'lg:order-1': formAlign === 'left',
              'lg:hidden': formAlign === 'center',
            }"
          >
            <div
              class="pointer-events-none absolute inset-0 bg-[radial-gradient(circle_at_20%_20%,hsl(var(--primary)/0.16),transparent_56%),radial-gradient(circle_at_80%_70%,hsl(var(--info)/0.12),transparent_44%)]"
            />

            <div class="relative z-[1] lg:absolute lg:left-10 lg:top-14 xl:left-14 xl:top-16">
              <img :src="appLogo" :alt="appTitle" class="mb-3 size-22 rounded-2xl object-contain">
              <p
                class="auth-caption font-semibold uppercase tracking-[0.32em] text-[hsl(var(--primary))]"
              >
                {{ appTitle }}
              </p>
            </div>

            <div class="relative z-[1] flex w-full flex-1 items-center justify-center">
              <div class="inline-flex max-w-[92%] flex-col items-start">
                <h2 class="text-left text-(length:--xh-font-size-5xl) font-semibold leading-[1.15] xl:text-[44px]">
                  {{ appSubtitle || t('page.auth.slogan_title') }}
                </h2>
                <span
                  class="slogan-tag -mt-px inline-block rounded-full border-2 border-[hsl(var(--primary)/0.25)] bg-[hsl(var(--primary)/0.1)] px-3.5 py-1 auth-body font-semibold text-[hsl(var(--primary))]"
                >
                  {{ appDescription || t('page.auth.slogan_desc') }}
                </span>
              </div>
            </div>
          </div>

          <!-- 表单面板 -->
          <div
            class="flex min-h-194 justify-center px-6 py-12 sm:px-10 lg:h-217 lg:min-h-217 lg:px-14 lg:py-16"
            :class="{
              'lg:border-r lg:border-[hsl(var(--border))]': formAlign === 'left',
              'lg:border-l lg:border-[hsl(var(--border))]': formAlign === 'right',
              'items-start': showEntryTabs,
              'items-center': !showEntryTabs,
            }"
          >
            <div
              class="overflow-hidden w-full h-full"
              :class="formAlign === 'center' ? 'max-w-160' : 'max-w-131'"
            >
              <!-- 登录四种入口下表单即当前标签的面板，故由切换器接住；其余页面它只透传内容 -->
              <AuthEntrySwitcher :enabled="showEntryTabs" :methods="loginMethods">
                <!-- 这层裁掉切换过渡的 ±24px 平移。不必为聚焦环留内衬：组件库的环画在控件盒内，裁切容器裁不到它 -->
                <div class="overflow-hidden" :class="showEntryTabs ? 'min-h-149' : ''">
                  <router-view v-slot="{ Component }">
                    <transition name="auth-slide" mode="out-in">
                      <component :is="Component" />
                    </transition>
                  </router-view>
                </div>
              </AuthEntrySwitcher>
            </div>
          </div>
        </div>
      </div>
    </div>

    <!-- Footer -->
    <footer
      v-if="showFooter"
      class="auth-footer absolute bottom-0 left-0 flex w-full flex-col items-center justify-center gap-1 px-4 py-3 auth-caption text-[hsl(var(--muted-foreground))]"
    >
      <div v-if="appStore.footerShowDevInfo" class="leading-tight">
        <a :href="appRepository" target="_blank" class="hover:underline">{{ appName }}</a>
        v{{ appVersion }}({{ appBuildTime }}) · Powered by
        <template v-for="(item, i) in FOUNDATION_PROJECTS" :key="item.name">
          <span v-if="i > 0"> &amp; </span>
          <a :href="item.url" target="_blank" class="hover:underline">{{ item.name }}</a>
        </template>
      </div>
      <div
        v-if="appStore.footerShowCopyright && (copyright.owner || copyright.icp)"
        class="flex flex-wrap gap-x-3 justify-center items-center"
      >
        <span v-if="copyright.owner">
          Copyright &copy; {{ copyright.since || new Date().getFullYear() }}-{{
            new Date().getFullYear()
          }}
          <a
            v-if="copyright.url"
            :href="copyright.url"
            target="_blank"
            rel="noopener"
            class="hover:underline"
          >{{ copyright.owner }}</a>
          <span v-else>{{ copyright.owner }}</span>.
          All Rights Reserved.
        </span>
        <a
          v-if="copyright.icp && copyright.icpUrl"
          :href="copyright.icpUrl"
          target="_blank"
          rel="noopener"
          class="hover:underline"
        >
          {{ copyright.icp }}
        </a>
        <span v-else-if="copyright.icp">{{ copyright.icp }}</span>
      </div>
    </footer>
  </div>
</template>

<style scoped>
.slogan-tag {
  transition:
    background var(--xh-motion-duration-slide) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-slide) var(--xh-motion-ease-enter),
    color var(--xh-motion-duration-slide) var(--xh-motion-ease-enter);
}

.auth-blob {
  transition: background-color var(--xh-motion-duration-slide) var(--xh-motion-ease-enter);
  will-change: transform;
}

.auth-blob--1 {
  inset-inline-start: -8%;
  top: -12%;
  animation: blob-flow-1 16s var(--xh-motion-ease-sweep) infinite;
}

.auth-blob--2 {
  inset-inline-end: 10%;
  top: -6%;
  animation: blob-flow-2 20s var(--xh-motion-ease-sweep) infinite;
}

.auth-blob--3 {
  inset-inline-start: 20%;
  bottom: -16%;
  animation: blob-flow-3 18s var(--xh-motion-ease-sweep) infinite;
}

@keyframes blob-flow-1 {
  0%,
  100% {
    transform: translate(0, 0) scale(1);
  }

  25% {
    transform: translate(30%, 15%) scale(1.12);
  }

  50% {
    transform: translate(15%, 35%) scale(0.92);
  }

  75% {
    transform: translate(-10%, 20%) scale(1.06);
  }
}

@keyframes blob-flow-2 {
  0%,
  100% {
    transform: translate(0, 0) scale(1);
  }

  25% {
    transform: translate(-25%, 20%) scale(0.9);
  }

  50% {
    transform: translate(-35%, 40%) scale(1.1);
  }

  75% {
    transform: translate(-15%, 55%) scale(0.95);
  }
}

@keyframes blob-flow-3 {
  0%,
  100% {
    transform: translate(0, 0) scale(1);
  }

  25% {
    transform: translate(20%, -30%) scale(1.08);
  }

  50% {
    transform: translate(40%, -15%) scale(0.94);
  }

  75% {
    transform: translate(25%, -40%) scale(1.05);
  }
}

/* 尊重系统的「减少动态效果」：光斑停在起始位置，仍作为背景色块存在 */
@media (prefers-reduced-motion: reduce) {
  .auth-blob {
    animation: none;
    will-change: auto;
  }
}

.auth-slide-enter-active,
.auth-slide-leave-active {
  transition: opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.auth-slide-enter-from,
.auth-slide-leave-to {
  opacity: 0;
}

.auth-footer :deep(a) {
  color: inherit;
  text-decoration: none;
}
</style>
