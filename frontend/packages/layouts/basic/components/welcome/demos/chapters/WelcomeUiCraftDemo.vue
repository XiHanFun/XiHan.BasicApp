<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { CodeLine } from '../kit'
import { XhKbd } from '@xihan-ui/vue'
import { computed, onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { Icon } from '~/iconify'
import { useDemoSteps, WelcomeDemoCard, WelcomeDemoChip, WelcomeDemoCode, WelcomeDemoScene, WelcomeDemoSwap } from '../kit'

/**
 * 欢迎页演示：分层的纯 CSS 皮肤、键盘与读屏、十种语言
 *
 * 语言那一幕的日期、金额与相对时间由浏览器的 Intl 按各区域现场格式化
 */
defineOptions({ name: 'WelcomeUiCraftDemo' })

const SKIN: CodeLine[] = [
  [
    ['kw', '@layer '],
    ['', 'xh.base, xh.components, app;'],
  ],
  [
    ['kw', '@layer '],
    ['', 'app {'],
  ],
  [
    ['type', '  .xh-button'],
    ['str', '[data-variant=\'solid\']'],
    ['', ' {'],
  ],
  [
    ['fn', '    --xh-button-bg'],
    ['', ': var(--xh-fg-success);'],
  ],
  [
    ['', '  }'],
  ],
  [
    ['', '}'],
  ],
]
const TABS = [
  'lucide:house',
  'lucide:inbox',
  'lucide:chart-line',
  'lucide:settings',
]
const KEYS = [
  'ArrowRight',
  'ArrowRight',
  'ArrowRight',
  'Home',
  'Enter',
] as const
const REGIONS = [
  { locale: 'zh-CN', currency: 'CNY' },
  { locale: 'zh-TW', currency: 'TWD' },
  { locale: 'en-US', currency: 'USD' },
  { locale: 'ja-JP', currency: 'JPY' },
  { locale: 'ko-KR', currency: 'KRW' },
  { locale: 'de-DE', currency: 'EUR' },
  { locale: 'fr-FR', currency: 'EUR' },
  { locale: 'es-ES', currency: 'EUR' },
  { locale: 'pt-BR', currency: 'BRL' },
  { locale: 'ru-RU', currency: 'RUB' },
]
const SAMPLE_DATE = new Date(2026, 11, 10, 9, 30)

const steps = useDemoSteps('ui', ['skins', 'a11y', 'locales'])
const phase = ref(0)
const lines = ref(0)
const focus = ref(0)
const selected = ref(0)
const key = ref<(typeof KEYS)[number] | null>(null)
const region = ref(0)

const formatted = computed(() => {
  const { locale, currency } = REGIONS[region.value]!
  return {
    locale,
    language: new Intl.DisplayNames([locale], { type: 'language' }).of(locale) ?? locale,
    date: new Intl.DateTimeFormat(locale, { dateStyle: 'full' }).format(SAMPLE_DATE),
    money: new Intl.NumberFormat(locale, { style: 'currency', currency }).format(1234567.89),
    relative: new Intl.RelativeTimeFormat(locale, { numeric: 'auto' }).format(3, 'day'),
  }
})

const loop = useSequence(async (wait) => {
  phase.value = 0
  lines.value = 0
  await wait(400)
  for (let n = 1; n <= SKIN.length; n++) {
    lines.value = n
    await wait(420)
  }
  await wait(1500)
  phase.value = 1
  focus.value = 0
  selected.value = 0
  key.value = null
  await wait(700)
  for (const pressed of KEYS) {
    key.value = pressed
    if (pressed === 'ArrowRight')
      focus.value = (focus.value + 1) % TABS.length
    else if (pressed === 'Home')
      focus.value = 0
    else selected.value = focus.value
    await wait(700)
  }
  await wait(600)
  phase.value = 2
  for (let n = 0; n < REGIONS.length; n++) {
    region.value = n
    await wait(620)
  }
  await wait(400)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <WelcomeDemoSwap :phase="phase">
      <template #p0>
        <div class="skin">
          <WelcomeDemoCode :lines="SKIN" :shown="lines" :mark="lines >= 4 ? 3 : -1" />
          <div class="skin__preview">
            <span class="skin__button" :class="{ 'is-app': lines >= 4 }"><Icon icon="lucide:check" /><b /></span>
            <WelcomeDemoChip label="[data-part='root']" mono state="done" />
            <WelcomeDemoChip label="[data-state='checked']" mono state="done" />
            <WelcomeDemoChip label="specificity: (0,2,0)" mono tone="success" :state="lines >= 4 ? 'on' : 'idle'" />
          </div>
        </div>
      </template>
      <template #p1>
        <div class="keys">
          <div class="keys__tabs" role="presentation">
            <span
              v-for="(icon, n) in TABS"
              :key="icon"
              class="keys__tab"
              :class="{ 'is-focus': n === focus, 'is-selected': n === selected }"
            >
              <Icon :icon="icon" />
            </span>
          </div>
          <div class="keys__press">
            <Transition name="keys-cap" mode="out-in">
              <XhKbd v-if="key" :key="`${key}-${focus}-${selected}`" :keys="[key]" />
            </Transition>
          </div>
          <div class="keys__aria">
            <WelcomeDemoChip label="role=&quot;tablist&quot;" mono state="done" />
            <WelcomeDemoChip :label="`aria-selected · tab ${selected + 1}`" mono tone="success" state="on" />
            <WelcomeDemoChip label="W3C APG" icon="lucide:accessibility" mono tone="info" state="done" />
          </div>
        </div>
      </template>
      <template #p2>
        <div class="locale">
          <WelcomeDemoCard icon="lucide:globe" :title="`${formatted.locale} · ${formatted.language}`" active>
            <Transition name="keys-cap" mode="out-in">
              <div :key="formatted.locale" class="locale__lines">
                <p>{{ formatted.date }}</p>
                <p class="locale__money">
                  {{ formatted.money }}
                </p>
                <p>{{ formatted.relative }}</p>
              </div>
            </Transition>
          </WelcomeDemoCard>
          <div class="locale__dots">
            <i v-for="(item, n) in REGIONS" :key="item.locale" :class="{ 'is-on': n === region }" />
          </div>
        </div>
      </template>
    </WelcomeDemoSwap>
  </WelcomeDemoScene>
</template>

<style scoped>
.skin {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.skin__preview {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: center;
  gap: var(--xh-space-2);
}

.skin__button {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-1_5);
  padding: var(--xh-space-1_5) var(--xh-space-3);
  border-radius: var(--xh-shape-control);
  background-color: var(--xh-bg-brand);
  color: var(--xh-fg-on-brand);
  transition: background-color var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.skin__button b {
  inline-size: var(--xh-space-8);
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: color-mix(in oklab, var(--xh-fg-on-brand) 80%, transparent);
}

.skin__button.is-app {
  background-color: var(--xh-fg-success);
}

.keys {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-4);
}

.keys__tabs {
  display: flex;
  gap: var(--xh-space-1);
  padding: var(--xh-space-1);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
}

.keys__tab {
  display: grid;
  place-items: center;
  inline-size: calc(var(--xh-space-8) * 1.4);
  block-size: var(--xh-space-8);
  border-radius: var(--xh-shape-inset);
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-lg);
  transition:
    color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    outline-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
  outline: var(--xh-ring-width) solid transparent;
  outline-offset: var(--xh-ring-offset);
}

.keys__tab.is-selected {
  background-color: var(--xh-bg-brand-subtle);
  color: var(--xh-fg-brand);
}

.keys__tab.is-focus {
  outline-color: var(--xh-ring-focus);
}

.keys__press {
  display: grid;
  place-items: center;
  block-size: var(--xh-space-8);
  font-size: var(--xh-font-size-lg);
}

.keys__aria {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--xh-space-1_5);
}

.keys-cap-enter-active,
.keys-cap-leave-active {
  transition:
    opacity var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.keys-cap-enter-from,
.keys-cap-leave-to {
  opacity: 0;
  transform: translateY(var(--xh-space-1));
}

.locale {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-3);
}

.locale > :first-child {
  inline-size: 86%;
}

.locale__lines p {
  margin: var(--xh-space-1) 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-sm);
}

.locale__lines .locale__money {
  color: var(--xh-fg-default);
  font-size: var(--xh-font-size-xl);
  font-weight: var(--xh-font-weight-semibold);
  font-variant-numeric: tabular-nums;
}

.locale__dots {
  display: flex;
  gap: var(--xh-space-1);
}

.locale__dots i {
  inline-size: var(--xh-space-1_5);
  block-size: var(--xh-space-1_5);
  border-radius: var(--xh-shape-circle);
  background-color: var(--xh-bg-subtle-active);
  transition: background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.locale__dots i.is-on {
  background-color: var(--xh-fg-success);
}
</style>
