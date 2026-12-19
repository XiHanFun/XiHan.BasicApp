<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { Placement, Size } from '@xihan-ui/core'
import type { MenuNode } from '@xihan-ui/headless'
import {
  XhMenuRoot,
  XhSelectContent,
  XhSelectControl,
  XhSelectIndicator,
  XhSelectItem,
  XhSelectItemIndicator,
  XhSelectItemText,
  XhSelectLabel,
  XhSelectList,
  XhSelectPositioner,
  XhSelectRoot,
  XhSelectTrigger,
  XhSelectValueText,
} from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useLocale } from '~/hooks'
import { additionalLanguages } from '~/locales'
import { useAppStore } from '~/stores'

/**
 * 语言切换组件（统一封装：选项 + 国旗 + 切换逻辑）
 *
 * - variant=select：行内下拉框（偏好设置、个人中心）
 * - variant=dropdown：触发器 + 菜单（顶栏、登录页），触发器经默认插槽传入
 * - apply=true：直接切换并同步应用语言（appStore.locale）；否则受控，仅 emit（如个人中心的资料字段）
 *
 * 选项里要带国旗，所以这里不走 XSelect，直接摆部件：条目与选中态各自出一面旗
 */
defineOptions({ name: 'LocaleSwitcher' })

const props = withDefaults(defineProps<{
  /** 展示形态 */
  variant?: 'select' | 'dropdown'
  /** 受控值（v-model）；apply 为 true 时忽略，读写应用语言 */
  value?: string
  /** 为 true 时即时切换应用语言；否则受控仅 emit */
  apply?: boolean
  /** 下拉框尺寸 */
  size?: Size
  /** 下拉框宽度（数字按 px 处理） */
  selectWidth?: number | string
  /** 菜单弹出位置 */
  placement?: Placement
}>(), {
  variant: 'select',
  apply: false,
  size: 'md',
})

const emit = defineEmits<{
  'update:value': [string]
  'change': [string]
}>()

const appStore = useAppStore()
const { setLocale } = useLocale()
const { t } = useI18n()

// 内置语言；二开的附加语言（src/languages/<区域>/）登记后排在后面，组件库没有它的语言包时组件文案用英文
// 每种语言用它自己的名字，不随界面语言翻译：看不懂当前界面的人也认得出自己的语言
const LOCALES = [
  { value: 'zh-CN', label: '简体中文' },
  { value: 'zh-TW', label: '正體中文' },
  { value: 'en-US', label: 'English' },
  { value: 'ja-JP', label: '日本語' },
  { value: 'ko-KR', label: '한국어' },
  { value: 'de-DE', label: 'Deutsch' },
  { value: 'es-ES', label: 'Español' },
  { value: 'fr-FR', label: 'Français' },
  { value: 'pt-BR', label: 'Português (Brasil)' },
  { value: 'ru-RU', label: 'Русский' },
] as const

/** 当前选中：apply 取应用语言，否则取受控值（兜底应用语言） */
const current = computed(() => (props.apply
  ? appStore.locale
  : (props.value ?? appStore.locale)))

const options: MenuNode[] = [
  ...LOCALES.map(l => ({
    value: l.value,
    label: l.label,
  })),
  ...additionalLanguages().map(l => ({
    value: l.code,
    label: l.name,
  })),
]

/** 选中值：组件库的选中值恒为数组，单选也是长度 1 */
const selected = computed(() => [current.value])

const selectStyle = computed(() =>
  props.selectWidth == null
    ? undefined
    : {
        inlineSize: typeof props.selectWidth === 'number'
          ? `${props.selectWidth}px`
          : props.selectWidth,
      })

/** 选中一种语言：apply 时立即切换整个应用的语言，受控时只把值交给调用方 */
function choose(key: string) {
  if (props.apply)
    setLocale(key)
  else
    emit('update:value', key)
  emit('change', key)
}
</script>

<template>
  <XhSelectRoot
    v-if="variant === 'select'"
    :collection="options"
    :value="selected"
    :size="size"
    :style="selectStyle"
    lazy-mount
    @update:value="(v: string[]) => v[0] && choose(v[0])"
  >
    <!-- 触发器的名字取自 label 部件 + 值文本；页面上紧挨着的那行「语言」文字并没有关联到它，这里给一份视觉隐藏的 -->
    <XhSelectLabel class="sr-only">
      {{ t('preference.general.language') }}
    </XhSelectLabel>
    <XhSelectControl>
      <XhSelectTrigger>
        <!-- 选中的语言名填进值文本部件，触发器 aria-labelledby 才指得到它 -->
        <XhSelectValueText>
          {{ options.find(o => o.value === current)?.label }}
        </XhSelectValueText>
        <XhSelectIndicator />
      </XhSelectTrigger>
    </XhSelectControl>
    <XhSelectPositioner>
      <XhSelectContent>
        <XhSelectList>
          <XhSelectItem v-for="node in options" :key="node.value" :value="node.value">
            <XhSelectItemText>
              {{ node.label }}
            </XhSelectItemText>
            <XhSelectItemIndicator />
          </XhSelectItem>
        </XhSelectList>
      </XhSelectContent>
    </XhSelectPositioner>
  </XhSelectRoot>

  <XhMenuRoot
    v-else
    trigger-as-child
    :collection="options"
    :placement="placement"
    @item-select="(details: { value: string }) => choose(details.value)"
  >
    <template #trigger>
      <slot />
    </template>
    <template #item="node">
      <span :class="{ 'locale-item--active': node.value === current }">
        {{ node.label }}
      </span>
    </template>
  </XhMenuRoot>
</template>

<style scoped>
/* 当前项高亮：主色 + 加粗 */
.locale-item--active {
  color: var(--xh-fg-brand);
  font-weight: 600;
}
</style>
