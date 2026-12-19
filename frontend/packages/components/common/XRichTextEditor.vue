<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ColorSwatchPickerNode } from '@xihan-ui/headless'
import { Highlight } from '@tiptap/extension-highlight'
import { Image } from '@tiptap/extension-image'
import { TextAlign } from '@tiptap/extension-text-align'
import { Color, TextStyle } from '@tiptap/extension-text-style'
import { Placeholder } from '@tiptap/extensions'
import { StarterKit } from '@tiptap/starter-kit'
import { EditorContent, useEditor } from '@tiptap/vue-3'
import {
  XhButton,
  XhColorSwatchPickerRoot,
  XhPopoverContent,
  XhPopoverPositioner,
  XhPopoverRoot,
  XhPopoverTitle,
  XhPopoverTrigger,
  XhToolbarGroup,
  XhToolbarItem,
  XhToolbarRoot,
  XhToolbarSeparator,
} from '@xihan-ui/vue'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '../../iconify'
import XInput from './XInput.vue'
import './rich-text.css'

/**
 * 富文本编辑器：Tiptap 管文档与编辑命令，工具栏全用组件库的部件拼，v-model 收发 HTML
 *
 * Tiptap 体积大，由 index.ts 异步导出；清空后发空串，表单的必填才拦得住
 */
defineOptions({ name: 'XRichTextEditor' })

const props = withDefaults(defineProps<{
  /** 空内容时的占位文本，不传用通用文案 */
  placeholder?: string
  /** 编辑区的可及名：放进字段或弹窗时给字段名 */
  ariaLabel?: string
  /** 建好即把光标放到正文末尾：编辑器异步加载，挂上时弹窗早已落过焦点，要它自己接过来 */
  autofocus?: boolean
  disabled?: boolean
}>(), {
  placeholder: undefined,
  ariaLabel: undefined,
  autofocus: false,
  disabled: false,
})

/** 正文 HTML；清空后是空串，不留编辑器的空段落 */
const model = defineModel<string>({ default: '' })

const { t } = useI18n()

type Align = 'left' | 'center' | 'right'
type Level = 1 | 2 | 3

const HEADING_LEVELS: readonly Level[] = [1, 2, 3]
const ALIGNS: readonly { value: Align, icon: string, label: string }[] = [
  { value: 'left', icon: 'lucide:align-left', label: 'align_left' },
  { value: 'center', icon: 'lucide:align-center', label: 'align_center' },
  { value: 'right', icon: 'lucide:align-right', label: 'align_right' },
]
// 正文随亮暗主题显示、也会发进邮件，文字色取两种底色上都读得清的中间色；想跟随主题就选「默认颜色」
const TEXT_COLORS = [
  { value: '#DC2626', label: 'color_red' },
  { value: '#C2410C', label: 'color_orange' },
  { value: '#15803D', label: 'color_green' },
  { value: '#2563EB', label: 'color_blue' },
  { value: '#7C3AED', label: 'color_purple' },
  { value: '#6B7280', label: 'color_gray' },
] as const

/** 编辑器里的 HTML；没有内容时给空串，不留下空段落的标签 */
function htmlOf(editor: { isEmpty: boolean, getHTML: () => string }): string {
  return editor.isEmpty
    ? ''
    : editor.getHTML()
}

const editor = useEditor({
  content: model.value,
  editable: !props.disabled,
  autofocus: props.autofocus && !props.disabled
    ? 'end'
    : false,
  extensions: [
    StarterKit.configure({
      heading: {
        levels: [...HEADING_LEVELS],
      },
      link: { openOnClick: false, defaultProtocol: 'https' },
    }),
    Placeholder.configure({
      placeholder: () => props.placeholder ?? t('component.rich_text_editor.placeholder'),
    }),
    TextAlign.configure({
      types: ['heading', 'paragraph'],
    }),
    TextStyle,
    Color,
    Highlight,
    Image,
  ],
  editorProps: {
    attributes: {
      'role': 'textbox',
      'aria-multiline': 'true',
      'aria-label': props.ariaLabel ?? props.placeholder ?? t('component.rich_text_editor.placeholder'),
    },
  },
  onUpdate: ({ editor: current }) => {
    model.value = htmlOf(current)
  },
})

// 外部改了内容才灌进编辑器；编辑器自己发出的值转一圈回来时相同，不重灌，光标不会跳
watch(model, (value) => {
  const current = editor.value
  if (current && value !== htmlOf(current))
    current.commands.setContent(value, { emitUpdate: false })
})

watch(() => props.disabled, (disabled) => {
  editor.value?.setEditable(!disabled)
})

/** 光标处是否带着某个标记、处在某种节点里，决定工具栏钮按不按下 */
function isActive(name: string | Record<string, unknown>, attrs?: Record<string, unknown>): boolean {
  if (!editor.value)
    return false
  return typeof name === 'string'
    ? editor.value.isActive(name, attrs)
    : editor.value.isActive(name)
}

/** 工具栏命令都从这里进：先把焦点还给编辑区，选区才落得上 */
function chain() {
  return editor.value!.chain().focus()
}

// ── 文字颜色 ─────────────────────────────────────────────────────
const colorSwatches = computed<ColorSwatchPickerNode[]>(() => TEXT_COLORS.map(color => ({
  value: color.value,
  label: t(`component.rich_text_editor.${color.label}`),
})))
const currentColor = computed<string | null>(() => (editor.value?.getAttributes('textStyle').color as string | undefined) ?? null)

// 色板在浮层里用方向键逐格选，命令不抢焦点，选区留在编辑器的状态里照样生效
function applyColor(color: string | null) {
  if (!editor.value)
    return
  // 选「默认颜色」时为空，撤掉文字色，跟随主题
  if (color)
    editor.value.chain().setColor(color).run()
  else
    editor.value.chain().unsetColor().run()
}

// ── 链接 ─────────────────────────────────────────────────────────
const linkOpen = ref(false)
const linkUrl = ref('')

// 打开链接浮层时带出光标处已有的地址
watch(linkOpen, (open) => {
  if (open)
    linkUrl.value = (editor.value?.getAttributes('link').href as string | undefined) ?? ''
})

/** 确定链接：地址清空即去掉链接，没选文字时插入地址本身，否则套到选区上 */
function applyLink() {
  const href = linkUrl.value.trim()
  linkOpen.value = false
  if (!editor.value)
    return
  // 地址清空就是不要这个链接了
  if (!href) {
    chain().extendMarkRange('link').unsetLink().run()
    return
  }
  // 没选文字时把地址本身插进去当链接文字，不然点了确定什么也看不见；插完撤掉光标处的链接标记，接着打的字不连进链接
  if (editor.value.state.selection.empty && !isActive('link')) {
    chain().insertContent({
      type: 'text',
      text: href,
      marks: [
        {
          type: 'link',
          attrs: { href },
        },
      ],
    }).unsetMark('link').run()
    return
  }
  // 选了文字，或光标已在链接里：整段换成新地址
  chain().extendMarkRange('link').setLink({ href }).run()
}

/** 去掉光标所在的整段链接 */
function removeLink() {
  linkOpen.value = false
  chain().extendMarkRange('link').unsetLink().run()
}

// ── 图片 ─────────────────────────────────────────────────────────
const imageOpen = ref(false)
const imageUrl = ref('')

// 图片浮层每次打开都从空地址开始
watch(imageOpen, (open) => {
  if (open)
    imageUrl.value = ''
})

/** 按地址插入一张图片；没填地址只关浮层 */
function applyImage() {
  const src = imageUrl.value.trim()
  imageOpen.value = false
  if (src)
    chain().setImage({ src }).run()
}
</script>

<template>
  <div class="x-rte" :data-disabled="disabled || undefined">
    <XhToolbarRoot
      v-if="editor"
      class="x-rte__toolbar"
      size="sm"
      :disabled="disabled"
      :aria-label="t('component.rich_text_editor.toolbar')"
    >
      <XhToolbarGroup>
        <XhToolbarItem
          v-for="level in HEADING_LEVELS"
          :key="level"
          :value="`heading-${level}`"
          type="button"
          icon-only
          :aria-pressed="isActive('heading', { level })"
          :aria-label="t('component.rich_text_editor.heading', { level })"
          :title="t('component.rich_text_editor.heading', { level })"
          @click="chain().toggleHeading({ level }).run()"
        >
          <Icon :icon="`lucide:heading-${level}`" />
        </XhToolbarItem>
      </XhToolbarGroup>
      <XhToolbarSeparator />
      <XhToolbarGroup>
        <XhToolbarItem
          value="bold"
          type="button"
          icon-only
          :aria-pressed="isActive('bold')"
          :aria-label="t('component.rich_text_editor.bold')"
          :title="t('component.rich_text_editor.bold')"
          @click="chain().toggleBold().run()"
        >
          <Icon icon="lucide:bold" />
        </XhToolbarItem>
        <XhToolbarItem
          value="italic"
          type="button"
          icon-only
          :aria-pressed="isActive('italic')"
          :aria-label="t('component.rich_text_editor.italic')"
          :title="t('component.rich_text_editor.italic')"
          @click="chain().toggleItalic().run()"
        >
          <Icon icon="lucide:italic" />
        </XhToolbarItem>
        <XhToolbarItem
          value="underline"
          type="button"
          icon-only
          :aria-pressed="isActive('underline')"
          :aria-label="t('component.rich_text_editor.underline')"
          :title="t('component.rich_text_editor.underline')"
          @click="chain().toggleUnderline().run()"
        >
          <Icon icon="lucide:underline" />
        </XhToolbarItem>
        <XhToolbarItem
          value="strike"
          type="button"
          icon-only
          :aria-pressed="isActive('strike')"
          :aria-label="t('component.rich_text_editor.strikethrough')"
          :title="t('component.rich_text_editor.strikethrough')"
          @click="chain().toggleStrike().run()"
        >
          <Icon icon="lucide:strikethrough" />
        </XhToolbarItem>
      </XhToolbarGroup>
      <XhToolbarSeparator />
      <XhPopoverRoot placement="bottom-start" initial-focus="[role='radiogroup']">
        <XhPopoverTrigger as-child>
          <XhToolbarItem
            value="color"
            type="button"
            icon-only
            :aria-label="t('component.rich_text_editor.text_color')"
            :title="t('component.rich_text_editor.text_color')"
          >
            <!-- 图标染成当前文字色，一眼看出光标处用的是哪种 -->
            <Icon icon="lucide:baseline" :style="currentColor ? { color: currentColor } : undefined" />
          </XhToolbarItem>
        </XhPopoverTrigger>
        <XhPopoverPositioner>
          <XhPopoverContent>
            <div class="flex flex-col gap-2">
              <XhPopoverTitle class="text-sm font-semibold text-foreground">
                {{ t('component.rich_text_editor.text_color') }}
              </XhPopoverTitle>
              <XhColorSwatchPickerRoot
                size="sm"
                :value="currentColor"
                :swatches="colorSwatches"
                :aria-label="t('component.rich_text_editor.text_color')"
                @update:value="applyColor"
              />
              <XhButton size="sm" variant="outline" @click="applyColor(null)">
                {{ t('component.rich_text_editor.default_color') }}
              </XhButton>
            </div>
          </XhPopoverContent>
        </XhPopoverPositioner>
      </XhPopoverRoot>
      <XhToolbarItem
        value="highlight"
        type="button"
        icon-only
        :aria-pressed="isActive('highlight')"
        :aria-label="t('component.rich_text_editor.highlight')"
        :title="t('component.rich_text_editor.highlight')"
        @click="chain().toggleHighlight().run()"
      >
        <Icon icon="lucide:highlighter" />
      </XhToolbarItem>
      <XhToolbarSeparator />
      <XhToolbarGroup>
        <XhToolbarItem
          v-for="align in ALIGNS"
          :key="align.value"
          :value="`align-${align.value}`"
          type="button"
          icon-only
          :aria-pressed="isActive({ textAlign: align.value })"
          :aria-label="t(`component.rich_text_editor.${align.label}`)"
          :title="t(`component.rich_text_editor.${align.label}`)"
          @click="chain().setTextAlign(align.value).run()"
        >
          <Icon :icon="align.icon" />
        </XhToolbarItem>
      </XhToolbarGroup>
      <XhToolbarSeparator />
      <XhToolbarGroup>
        <XhToolbarItem
          value="bullet-list"
          type="button"
          icon-only
          :aria-pressed="isActive('bulletList')"
          :aria-label="t('component.rich_text_editor.bullet_list')"
          :title="t('component.rich_text_editor.bullet_list')"
          @click="chain().toggleBulletList().run()"
        >
          <Icon icon="lucide:list" />
        </XhToolbarItem>
        <XhToolbarItem
          value="ordered-list"
          type="button"
          icon-only
          :aria-pressed="isActive('orderedList')"
          :aria-label="t('component.rich_text_editor.ordered_list')"
          :title="t('component.rich_text_editor.ordered_list')"
          @click="chain().toggleOrderedList().run()"
        >
          <Icon icon="lucide:list-ordered" />
        </XhToolbarItem>
        <XhToolbarItem
          value="blockquote"
          type="button"
          icon-only
          :aria-pressed="isActive('blockquote')"
          :aria-label="t('component.rich_text_editor.blockquote')"
          :title="t('component.rich_text_editor.blockquote')"
          @click="chain().toggleBlockquote().run()"
        >
          <Icon icon="lucide:text-quote" />
        </XhToolbarItem>
        <XhToolbarItem
          value="code-block"
          type="button"
          icon-only
          :aria-pressed="isActive('codeBlock')"
          :aria-label="t('component.rich_text_editor.code_block')"
          :title="t('component.rich_text_editor.code_block')"
          @click="chain().toggleCodeBlock().run()"
        >
          <Icon icon="lucide:square-code" />
        </XhToolbarItem>
      </XhToolbarGroup>
      <!-- 插入分隔线是一次性操作，不是开关 -->
      <XhToolbarItem
        value="horizontal-rule"
        type="button"
        icon-only
        :aria-label="t('component.rich_text_editor.horizontal_rule')"
        :title="t('component.rich_text_editor.horizontal_rule')"
        @click="chain().setHorizontalRule().run()"
      >
        <Icon icon="lucide:minus" />
      </XhToolbarItem>
      <XhToolbarSeparator />
      <XhPopoverRoot v-model:open="linkOpen" placement="bottom-start" initial-focus="input">
        <XhPopoverTrigger as-child>
          <XhToolbarItem
            value="link"
            type="button"
            icon-only
            :aria-pressed="isActive('link')"
            :aria-label="t('component.rich_text_editor.link')"
            :title="t('component.rich_text_editor.link')"
          >
            <Icon icon="lucide:link" />
          </XhToolbarItem>
        </XhPopoverTrigger>
        <XhPopoverPositioner>
          <XhPopoverContent>
            <form class="flex flex-col gap-2" novalidate @submit.prevent="applyLink">
              <XhPopoverTitle class="text-sm font-semibold text-foreground">
                {{ t('component.rich_text_editor.link') }}
              </XhPopoverTitle>
              <XInput
                v-model:value="linkUrl"
                class="x-rte__url"
                placeholder="https://"
                :aria-label="t('component.rich_text_editor.link_url')"
              />
              <div class="flex gap-2 justify-end">
                <XhButton v-if="isActive('link')" size="sm" variant="outline" type="button" @click="removeLink">
                  {{ t('component.rich_text_editor.remove_link') }}
                </XhButton>
                <XhButton size="sm" variant="solid" type="submit">
                  {{ t('common.actions.confirm') }}
                </XhButton>
              </div>
            </form>
          </XhPopoverContent>
        </XhPopoverPositioner>
      </XhPopoverRoot>
      <XhPopoverRoot v-model:open="imageOpen" placement="bottom-start" initial-focus="input">
        <XhPopoverTrigger as-child>
          <XhToolbarItem
            value="image"
            type="button"
            icon-only
            :aria-label="t('component.rich_text_editor.image')"
            :title="t('component.rich_text_editor.image')"
          >
            <Icon icon="lucide:image" />
          </XhToolbarItem>
        </XhPopoverTrigger>
        <XhPopoverPositioner>
          <XhPopoverContent>
            <form class="flex flex-col gap-2" novalidate @submit.prevent="applyImage">
              <XhPopoverTitle class="text-sm font-semibold text-foreground">
                {{ t('component.rich_text_editor.image') }}
              </XhPopoverTitle>
              <XInput
                v-model:value="imageUrl"
                class="x-rte__url"
                placeholder="https://"
                :aria-label="t('component.rich_text_editor.image_url')"
              />
              <div class="flex justify-end">
                <XhButton size="sm" variant="solid" type="submit" :disabled="!imageUrl.trim()">
                  {{ t('common.actions.confirm') }}
                </XhButton>
              </div>
            </form>
          </XhPopoverContent>
        </XhPopoverPositioner>
      </XhPopoverRoot>
      <XhToolbarSeparator />
      <XhToolbarItem
        value="undo"
        type="button"
        icon-only
        :disabled="!editor.can().undo()"
        :aria-label="t('component.rich_text_editor.undo')"
        :title="t('component.rich_text_editor.undo')"
        @click="chain().undo().run()"
      >
        <Icon icon="lucide:undo-2" />
      </XhToolbarItem>
      <XhToolbarItem
        value="redo"
        type="button"
        icon-only
        :disabled="!editor.can().redo()"
        :aria-label="t('component.rich_text_editor.redo')"
        :title="t('component.rich_text_editor.redo')"
        @click="chain().redo().run()"
      >
        <Icon icon="lucide:redo-2" />
      </XhToolbarItem>
    </XhToolbarRoot>
    <EditorContent :editor="editor" class="x-rte__content x-rich-text" />
  </div>
</template>

<style scoped>
.x-rte {
  display: flex;
  flex-direction: column;
  min-block-size: 0;
  border: var(--xh-stroke-thin) solid var(--xh-border-control);
  border-radius: var(--xh-shape-control);
  background-color: var(--xh-bg-field);
  transition:
    border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    box-shadow var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.x-rte:hover:not([data-disabled]) {
  border-color: var(--xh-border-control-hover);
}

/* 光标进了编辑区才算这一格获得焦点：与组件库文本框的聚焦同一写法，描边转聚焦色、内侧再衬一道同色线，合起来一个聚焦环宽 */
.x-rte:has(.ProseMirror-focused) {
  border-color: var(--xh-border-control-focus);
  box-shadow: inset 0 0 0 calc(var(--xh-ring-width) - var(--xh-stroke-thin)) var(--xh-border-control-focus);
}

.x-rte[data-disabled] {
  background-color: var(--xh-bg-subtle);
}

.x-rte__toolbar {
  --xh-toolbar-px: var(--xh-space-2);
  --xh-toolbar-py: var(--xh-space-1_5);
  --xh-toolbar-radius: 0;

  border-block-end: var(--xh-stroke-thin) solid var(--xh-border-default);
}

.x-rte__url {
  inline-size: min(20rem, 70vw);
}

/* 编辑区占满余下的高，长文在这里滚；点空白处也落到编辑器上 */
.x-rte__content {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-block-size: 12rem;
  overflow-y: auto;
  cursor: text;
}

.x-rte__content :deep(.tiptap) {
  flex: 1 0 auto;
  padding: var(--xh-space-3) var(--xh-space-4);
  outline: none;
}

.x-rte__content :deep(.tiptap p.is-editor-empty:first-child::before) {
  content: attr(data-placeholder);
  float: inline-start;
  block-size: 0;
  color: var(--xh-fg-subtle);
  pointer-events: none;
}

.x-rte__content :deep(.tiptap img.ProseMirror-selectednode) {
  outline: var(--xh-ring-width) solid var(--xh-ring-focus);
}
</style>
