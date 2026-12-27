<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { DialogWidth } from './dialog-width'
import { useMutationObserver } from '@vueuse/core'
import { useFieldControl, XhButton } from '@xihan-ui/vue'
import { computed, nextTick, ref, useTemplateRef, watch } from 'vue'
import { Icon } from '../../iconify'
import XEditModal from './XEditModal.vue'

/**
 * 长正文字段：表单里只放摘要与字数，点开在大弹窗里编辑
 *
 * 编辑器由调用方经 editor 插槽给（Markdown、纯文本、富文本、代码各页自选），弹窗里改的是草稿，确定才回写
 * 摘要与字数按 plainText 取出的文字算，HTML 正文不把标签显示出来
 */
defineOptions({ name: 'XContentEditorField' })

const props = withDefaults(defineProps<{
  /** 弹窗标题 */
  title?: string
  /** 空内容时的占位文案 */
  placeholder?: string
  /** 摘要区按钮文案 */
  editText?: string
  /** 弹窗底部确定/取消文案 */
  confirmText?: string
  cancelText?: string
  /** 字数标签，接收字符数 */
  countLabel?: (count: number) => string
  /** 弹窗宽度：数字按 px */
  width?: DialogWidth
  /** 摘要区最多展示的字符数 */
  summaryLimit?: number
  /** 摘要与字数按它取出的文字算：HTML 正文传 htmlPlainText，不把标签显示出来、也不计进字数 */
  plainText?: (value: string) => string
  disabled?: boolean
}>(), {
  // 至多 1400px（缺省字号下的 100rem），窄屏两侧各留 32px
  width: 'min(100rem, calc(100vw - var(--xh-space-8) * 2))',
  summaryLimit: 160,
})

const model = defineModel<string>({ default: '' })

/** 弹窗打开时焦点先落在编辑器的容器上：编辑器多半异步加载，这时还没挂上；落到关闭钮上的话，敲空格就把弹窗关了 */
const EDITOR_HOST = '.xh-content-field__editor'

/** 编辑器里能直接打字的地方：代码编辑器、富文本与 Markdown 的编辑区、文本框；代码编辑器另藏着一个不接焦点的文本框，越过它 */
const EDITING_SURFACE = '.native-edit-context, [contenteditable="true"], textarea:not([tabindex="-1"])'

// 字段接线落在真正可聚焦的摘要钮上，标签的 for 才指得到
const fieldControl = useFieldControl()

const editorHost = useTemplateRef<HTMLElement>('editorHost')

/** 焦点还停在容器上就送进编辑区；编辑器没挂上时先不动，用户自己移开了的不抢 */
function enterEditor() {
  const host = editorHost.value
  if (host && document.activeElement === host)
    host.querySelector<HTMLElement>(EDITING_SURFACE)?.focus({ preventScroll: true })
}

// 异步加载的编辑器挂上时再送一次
useMutationObserver(editorHost, enterEditor, { childList: true, subtree: true })

/** 容器接到焦点：等组件库放完初始焦点再往里送 */
function onHostFocus() {
  void nextTick(enterEditor)
}

const visible = ref(false)
/** 弹窗内编辑副本：确定才回写，取消丢弃 */
const draft = ref<string>('')

// 每次打开都从当前值重新取草稿，上次取消的改动不会带进来
watch(visible, (open) => {
  if (open) {
    draft.value = model.value
  }
})

const text = computed(() => (props.plainText
  ? props.plainText(model.value)
  : model.value))

const charCount = computed(() => text.value.length)

const summary = computed(() => {
  const trimmed = text.value.trim()
  if (!trimmed) {
    return ''
  }
  const flat = trimmed.replace(/\s+/g, ' ')
  return flat.length > props.summaryLimit
    ? `${flat.slice(0, props.summaryLimit)}…`
    : flat
})

/** 打开编辑弹窗；禁用时不开 */
function open() {
  if (!props.disabled) {
    visible.value = true
  }
}

/** 确定：草稿回写并关窗 */
function confirm() {
  model.value = draft.value
  visible.value = false
}

/** 编辑器的内容写进草稿，空值存成空串 */
function updateDraft(value: null | string) {
  draft.value = value ?? ''
}
</script>

<template>
  <div class="xh-content-field">
    <button v-bind="fieldControl" type="button" class="xh-content-field__summary" :disabled="disabled" @click="open">
      <span v-if="summary" class="xh-content-field__text">{{ summary }}</span>
      <span v-else class="xh-content-field__placeholder">{{ placeholder }}</span>
    </button>
    <div class="xh-content-field__bar">
      <span class="xh-content-field__count">{{ countLabel ? countLabel(charCount) : charCount }}</span>
      <XhButton size="sm" variant="outline" :disabled="disabled" @click="open">
        <Icon icon="lucide:pencil" />
        {{ editText }}
      </XhButton>
    </div>

    <XEditModal
      v-model:show="visible"
      :title="title"
      :width="width"
      :initial-focus="EDITOR_HOST"
      :save-text="confirmText"
      :cancel-text="cancelText"
      @save="confirm"
    >
      <!-- 编辑器由调用方提供：Markdown / 纯文本 / 富文本各页自选 -->
      <div ref="editorHost" class="xh-content-field__editor" tabindex="-1" @focus="onHostFocus">
        <slot name="editor" :value="draft" :update="updateDraft" />
      </div>
      <!-- 底部附加操作位：如模板的「校验语法」，作用于当前草稿而非已回写的值 -->
      <template #footer-extra>
        <slot name="footer-extra" :value="draft" />
      </template>
    </XEditModal>
  </div>
</template>

<style scoped>
.xh-content-field {
  width: 100%;
  min-width: 0;
}

.xh-content-field__summary {
  display: block;
  width: 100%;
  min-height: 4.5rem;
  padding: var(--xh-space-2) var(--xh-space-3);
  text-align: left;
  font: inherit;
  color: inherit;
  background-color: var(--xh-bg-surface);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-control);
  cursor: pointer;
  transition: border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.xh-content-field__summary:hover:not(:disabled) {
  border-color: var(--xh-border-control-hover);
}

.xh-content-field__summary:disabled {
  cursor: not-allowed;
  opacity: 0.6;
}

.xh-content-field__text {
  display: -webkit-box;
  -webkit-box-orient: vertical;
  -webkit-line-clamp: 3;
  line-clamp: 3;
  overflow: hidden;
  font-size: var(--xh-font-size-sm);
  line-height: 1.6;
  word-break: break-word;
}

.xh-content-field__placeholder {
  font-size: var(--xh-font-size-sm);
  opacity: 0.45;
}

.xh-content-field__bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--xh-space-2);
  margin-top: var(--xh-space-1_5);
}

/* 编辑区按视口定高并让内部编辑器撑满：md-editor-v3 自带固定高（500 像素），
   不覆盖的话弹窗放多大编辑区都还是那么高 */
.xh-content-field__editor {
  display: flex;
  flex-direction: column;
  height: calc(100vh - 15rem);
  min-height: 26.25rem;
  /* 只在编辑器挂上之前暂时接一下焦点，不画聚焦环 */
  outline: none;
}

.xh-content-field__editor > :deep(*) {
  flex: 1;
  min-height: 0;
}

.xh-content-field__editor :deep(.md-editor) {
  height: 100%;
}

/* 纯文本编辑同样撑满，不再受 autosize 行数限制：根、视觉盒与 textarea 三层都拉满 */
.xh-content-field__editor :deep([data-scope='text-field'][data-part='root']),
.xh-content-field__editor :deep([data-scope='text-field'][data-part='control']),
.xh-content-field__editor :deep([data-scope='text-field'][data-part='input']) {
  height: 100%;
}

.xh-content-field__count {
  font-size: var(--xh-font-size-xs);
  opacity: 0.55;
}
</style>
