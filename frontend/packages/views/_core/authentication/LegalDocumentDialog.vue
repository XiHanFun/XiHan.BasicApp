<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { LegalDocumentKind } from './legal'
import {
  XhButton,
  XhDialogBody,
  XhDialogCloseTrigger,
  XhDialogContent,
  XhDialogFooter,
  XhDialogHeader,
  XhDialogRoot,
  XhDialogTitle,
  XhSpinner,
} from '@xihan-ui/vue'
import { computed, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XMdEditor } from '~/components'
import { loadLegalDocument } from './legal'

/**
 * 法律文书弹窗：注册页点开的隐私政策或服务条款，正文是 Markdown 只读预览
 *
 * 正文按当前界面语言取，开着时切语言跟着换；这种语言缺了这份就报加载失败，不拿别的语言顶替
 */
defineOptions({ name: 'LegalDocumentDialog' })

const props = defineProps<{
  /** 要显示的文书 */
  kind: LegalDocumentKind
}>()

const open = defineModel<boolean>('open', { required: true })

const { t, locale } = useI18n()

/** md-editor-v3 的预览实例要求 id 唯一 */
const editorId = `legal-doc-${useId()}`

const title = computed(() => (props.kind === 'privacy-policy'
  ? t('page.auth.privacy_policy')
  : t('page.auth.terms_of_service')))

const content = ref('')
const status = ref<'loading' | 'ready' | 'failed'>('loading')

/** 连点两份文书或打开时切语言，只认最后一次请求的结果，免得旧正文盖掉新正文 */
let latestRequest = 0

watch(
  () => (open.value
    ? [props.kind, locale.value] as const
    : null),
  async (target) => {
    if (!target) {
      return
    }
    const request = ++latestRequest
    status.value = 'loading'
    try {
      const text = await loadLegalDocument(...target)
      if (request === latestRequest) {
        content.value = text
        status.value = 'ready'
      }
    }
    catch {
      if (request === latestRequest) {
        status.value = 'failed'
      }
    }
  },
  { immediate: true },
)
</script>

<template>
  <XhDialogRoot v-model:open="open">
    <!-- 长文阅读铺到视口的大部分；内容传送到 body 下、带不上 scoped 标记，宽度只能写在行内 -->
    <XhDialogContent style="--xh-dialog-max-w: 85vw">
      <XhDialogHeader>
        <XhDialogTitle>{{ title }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger />
      <!-- 正文在弹窗里滚动，标题与按钮行留在原位 -->
      <XhDialogBody class="legal-dialog__body">
        <div v-if="status === 'loading'" class="legal-dialog__state">
          <XhSpinner size="md" />
        </div>
        <p v-else-if="status === 'failed'" class="legal-dialog__state" role="alert">
          {{ t('page.auth.legal_load_failed') }}
        </p>
        <XMdEditor v-else preview-only :editor-id="editorId" :model-value="content" />
      </XhDialogBody>
      <XhDialogFooter>
        <XhButton size="sm" variant="solid" @click="open = false">
          {{ t('common.actions.close') }}
        </XhButton>
      </XhDialogFooter>
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style scoped>
.legal-dialog__state {
  display: flex;
  align-items: center;
  justify-content: center;
  min-block-size: 30vh;
  margin: 0;
  color: var(--xh-fg-muted);
}

/* 预览融入弹窗：去掉编辑器自带的底色与内边距，跟随弹窗背景 */
.legal-dialog__body :deep(.md-editor),
.legal-dialog__body :deep(.md-editor-preview-wrapper),
.legal-dialog__body :deep(.md-editor-preview) {
  background-color: transparent;
}

.legal-dialog__body :deep(.md-editor-preview-wrapper) {
  padding: 0;
}
</style>
