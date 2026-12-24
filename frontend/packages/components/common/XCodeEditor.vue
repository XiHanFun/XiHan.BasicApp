<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type * as Monaco from 'monaco-editor'
import type { StyleValue } from 'vue'
import type { CodeEditorAutosize } from './code-editor-size'
import { XhButton } from '@xihan-ui/vue'
import * as monaco from 'monaco-editor'
import EditorWorker from 'monaco-editor/editor/editor.worker?worker'
import CssWorker from 'monaco-editor/language/css/css.worker?worker'
import HtmlWorker from 'monaco-editor/language/html/html.worker?worker'
import JsonWorker from 'monaco-editor/language/json/json.worker?worker'
import TsWorker from 'monaco-editor/language/typescript/ts.worker?worker'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useAppStore } from '~/stores'
import { copyToClipboard } from '~/utils'
import { CODE_LINE_HEIGHT, INLINE_PADDING, inlineEditorHeight } from './code-editor-size'
import { useControlAttrs } from './control-attrs'

declare global {
  interface Window {
    MonacoEnvironment?: Monaco.Environment
  }
}

/**
 * 代码编辑器：monaco 的封装，只读预览与模板编辑都用它
 *
 * 语言取 language，没给按 fileName 的扩展名推断；主题跟随应用的亮暗色
 * 写 inline 即可嵌在表单里当一个字段用，字段挂来的 aria-* 落到编辑器真正接焦点的输入元素上，其余属性落在根上；填 JSON 的字段直接用 XJsonInput
 * monaco 体积大，由 index.ts 异步导出，不进首屏依赖图
 */
defineOptions({ name: 'XCodeEditor', inheritAttrs: false })

const props = withDefaults(defineProps<{
  /** 代码内容（v-model:value） */
  value?: string | null
  /** 显式指定 monaco 语言（优先于扩展名推断） */
  language?: string | null
  /** 文件名（据扩展名推断语言） */
  fileName?: string | null
  /** 只读（预览用） */
  readonly?: boolean
  /** 编辑器高度 */
  height?: string
  /** 是否显示复制按钮 */
  copyable?: boolean
  /** 没有内容时的占位文案 */
  placeholder?: string
  /** 当表单字段用：外观同输入框，不显示行号，自动折行，不弹补全，Tab 去下一个控件而不是缩进 */
  inline?: boolean
  /** 当表单字段用时高度随内容走的行数区间；不写时按 height 定高 */
  autosize?: CodeEditorAutosize
}>(), {
  value: '',
  language: null,
  fileName: null,
  readonly: false,
  height: '320px',
  copyable: false,
  placeholder: undefined,
  inline: false,
  autosize: undefined,
})

const emit = defineEmits<{
  'update:value': [value: string]
}>()

// 离线安全：把 monaco 的 web worker 随应用打包（?worker），不走 CDN
// 首次挂载编辑器前执行；本组件异步懒加载，故仅在真正用到编辑器时才付出代价
window.MonacoEnvironment = {
  /** 按语言起对应的后台线程，没有专用的就用通用编辑线程 */
  getWorker(_workerId, label) {
    if (label === 'json') {
      return new JsonWorker()
    }
    if (label === 'css' || label === 'scss' || label === 'less') {
      return new CssWorker()
    }
    if (label === 'html' || label === 'handlebars' || label === 'razor') {
      return new HtmlWorker()
    }
    if (label === 'typescript' || label === 'javascript') {
      return new TsWorker()
    }
    return new EditorWorker()
  },
}

/** 文件扩展名 → monaco 语言 id（未列出的走 plaintext，如 .sbn/.scriban 模板） */
const EXTENSION_LANGUAGE_MAP: Record<string, string> = {
  cs: 'csharp',
  ts: 'typescript',
  tsx: 'typescript',
  js: 'javascript',
  mjs: 'javascript',
  cjs: 'javascript',
  vue: 'html',
  html: 'html',
  xml: 'xml',
  json: 'json',
  sql: 'sql',
  css: 'css',
  scss: 'scss',
  less: 'less',
  md: 'markdown',
}

/** 编辑器里接焦点的输入元素：浏览器支持 EditContext 时是前一种，否则是后一种 */
const INPUT_SELECTOR = '.native-edit-context, textarea.inputarea'

/** 当表单字段用时换掉的选项 */
const INLINE_OPTIONS: Monaco.editor.IStandaloneEditorConstructionOptions = {
  lineNumbers: 'off',
  lineNumbersMinChars: 0,
  glyphMargin: false,
  folding: false,
  lineDecorationsWidth: 10,
  padding: { top: INLINE_PADDING, bottom: INLINE_PADDING },
  wordWrap: 'on',
  renderLineHighlight: 'none',
  overviewRulerLanes: 0,
  quickSuggestions: false,
  suggestOnTriggerCharacters: false,
  wordBasedSuggestions: 'off',
  tabFocusMode: true,
}

const { t } = useI18n()
const appStore = useAppStore()
const { attrs, controlAttrs } = useControlAttrs()
const containerRef = useTemplateRef<HTMLElement>('container')
const copied = ref(false)
/** 内容的高度，含上下留空；折行与增删行时由编辑器报来 */
const contentHeight = ref(0)
const editorHeight = computed(() => (props.autosize
  ? inlineEditorHeight(props.autosize, contentHeight.value)
  : props.height))

const resolvedLanguage = computed(() => {
  if (props.language) {
    return props.language
  }
  const name = props.fileName ?? ''
  const dot = name.lastIndexOf('.')
  if (dot < 0) {
    return 'plaintext'
  }
  return EXTENSION_LANGUAGE_MAP[name.slice(dot + 1).toLowerCase()] ?? 'plaintext'
})

/** 属性分成两份：aria-* 归接焦点的输入元素，id 等留在根上（点字段名时组件库从根里找能聚焦的那个） */
const splitAttrs = computed(() => {
  const root: Record<string, unknown> = {}
  const input: Record<string, unknown> = {}
  for (const [key, value] of Object.entries(controlAttrs.value)) {
    if (key.startsWith('aria-'))
      input[key] = value
    else
      root[key] = value
  }
  return { root, input }
})

/** 把 aria-* 写到输入元素上；没有值的去掉 */
function applyInputAttrs() {
  const input = containerRef.value?.querySelector(INPUT_SELECTOR)
  if (!input)
    return
  for (const [key, value] of Object.entries(splitAttrs.value.input)) {
    if (value === undefined || value === null)
      input.removeAttribute(key)
    else
      input.setAttribute(key, String(value))
  }
}

let instance: Monaco.editor.IStandaloneCodeEditor | null = null
// 外部 setValue 会触发 onDidChangeModelContent，需抑制以免回环把光标顶回开头
let suppressChange = false
let copyTimer: ReturnType<typeof setTimeout> | null = null

/** 取编辑器里的内容；当表单字段用时换行一律为 \n，与多行输入框存出来的一样，不随操作系统变 */
function readValue(editor: Monaco.editor.IStandaloneCodeEditor): string {
  return props.inline
    ? editor.getValue({ preserveBOM: false, lineEnding: '\n' })
    : editor.getValue()
}

/** 编辑器主题跟随应用的亮暗色 */
function currentTheme() {
  return appStore.isDark ? 'vs-dark' : 'vs'
}

onMounted(() => {
  if (!containerRef.value) {
    return
  }

  instance = monaco.editor.create(containerRef.value, {
    value: props.value ?? '',
    language: resolvedLanguage.value,
    theme: currentTheme(),
    readOnly: props.readonly,
    automaticLayout: true,
    minimap: { enabled: false },
    fontSize: 12,
    lineHeight: CODE_LINE_HEIGHT,
    tabSize: 2,
    insertSpaces: true,
    scrollBeyondLastLine: false,
    lineNumbersMinChars: 3,
    fontFamily: 'ui-monospace, \'SFMono-Regular\', Consolas, \'Liberation Mono\', Menlo, monospace',
    wordWrap: 'off',
    fixedOverflowWidgets: true,
    scrollbar: { alwaysConsumeMouseWheel: false },
    placeholder: props.placeholder,
    ...(props.inline
      ? INLINE_OPTIONS
      : {}),
  })
  applyInputAttrs()

  contentHeight.value = instance.getContentHeight()
  instance.onDidContentSizeChange((event) => {
    contentHeight.value = event.contentHeight
  })

  instance.onDidChangeModelContent(() => {
    if (suppressChange || !instance) {
      return
    }
    emit('update:value', readValue(instance))
  })

  // 若初次挂载时容器不可见（弹窗动画中）尺寸为 0，下一帧强制重新布局
  void nextTick(() => instance?.layout())
})

watch(() => props.value, (next) => {
  if (!instance) {
    return
  }
  const value = next ?? ''
  if (value !== readValue(instance)) {
    suppressChange = true
    try {
      instance.setValue(value)
    }
    finally {
      // 无论 setValue 是否抛错都复位，避免抑制标志卡死导致后续编辑不再 emit（静默丢数据）
      suppressChange = false
    }
  }
})

// 换语言只改当前文档的高亮，不重建编辑器
watch(resolvedLanguage, (language) => {
  const model = instance?.getModel()
  if (model) {
    monaco.editor.setModelLanguage(model, language)
  }
})

watch(() => props.readonly, (readonly) => {
  instance?.updateOptions({ readOnly: readonly })
})

watch(() => props.placeholder, (placeholder) => {
  instance?.updateOptions({ placeholder })
})

// 字段的出错、必填等状态变了，跟着更新输入元素
watch(() => splitAttrs.value.input, applyInputAttrs)

watch(() => appStore.isDark, () => {
  monaco.editor.setTheme(currentTheme())
})

// monaco 的文档与实例不会自己回收，卸载时一并释放
onBeforeUnmount(() => {
  if (copyTimer) {
    clearTimeout(copyTimer)
    copyTimer = null
  }
  instance?.getModel()?.dispose()
  instance?.dispose()
  instance = null
})

/** 复制钮切到「已复制」，片刻后复原；连着复制时重新计时 */
function markCopied() {
  copied.value = true
  if (copyTimer) {
    clearTimeout(copyTimer)
  }
  copyTimer = setTimeout(() => {
    copied.value = false
  }, 1500)
}

/** 复制编辑器里的全部内容；没有内容时不动 */
async function handleCopy() {
  const code = instance?.getValue() ?? props.value ?? ''
  if (!code) {
    return
  }
  // 没复制成时按钮不变，不冒充已复制
  if (await copyToClipboard(code)) {
    markCopied()
  }
}
</script>

<template>
  <div
    v-bind="splitAttrs.root"
    class="xh-editor"
    :class="[attrs.class, { 'xh-editor--inline': inline }]"
    :style="[{ height: editorHeight }, attrs.style as StyleValue]"
  >
    <!-- 悬停才露出：显隐与定位落在外层，不在组件库按钮的根上写过渡 -->
    <span v-if="copyable" class="xh-editor__copy">
      <XhButton variant="outline" size="sm" @click="handleCopy">
        {{ copied ? t('component.code_editor.copy_success') : t('component.code_editor.copy') }}
      </XhButton>
    </span>
    <div ref="container" class="xh-editor__body" />
  </div>
</template>

<style scoped>
.xh-editor {
  position: relative;
  width: 100%;
  overflow: hidden;
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-control);
}

/* 当表单字段用：底色、描边、悬停、聚焦与出错的样子与旁边的输入框一致 */
.xh-editor--inline {
  border-color: var(--xh-border-control);
  background-color: var(--xh-bg-field);
  transition:
    background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

/* 编辑器自己的底色让开，露出字段的底色 */
.xh-editor--inline :deep(.monaco-editor) {
  --vscode-editor-background: transparent;
  --vscode-editorGutter-background: transparent;
}

.xh-editor--inline:hover {
  border-color: var(--xh-border-strong);
}

.xh-editor--inline[data-invalid] {
  border-color: var(--xh-border-invalid);
  background-color: var(--xh-bg-field-invalid);
}

.xh-editor--inline:focus-within {
  border-color: var(--xh-border-control-focus);
  background-color: var(--xh-bg-surface);
  outline: var(--xh-ring-width) solid var(--xh-border-control-focus);
  outline-offset: var(--xh-ring-offset);
}

/* 铺满外层：外层的高由弹性布局给出时，百分比高度算不出来 */
.xh-editor__body {
  position: absolute;
  inset: 0;
}

.xh-editor__copy {
  position: absolute;
  top: var(--xh-space-2);
  /* 让开纵向滚动条 */
  inset-inline-end: var(--xh-space-5);
  z-index: 2;
  display: inline-flex;
  opacity: 0;
  transition: opacity var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

/* 默认隐藏、hover 编辑器时才浮现：避免常驻遮挡首行内容与右侧滚动条 */
.xh-editor:hover .xh-editor__copy,
.xh-editor__copy:focus-within {
  opacity: 1;
}
</style>
