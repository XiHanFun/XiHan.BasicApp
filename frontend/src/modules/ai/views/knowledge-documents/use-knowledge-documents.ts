/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import { reactive, ref } from 'vue'
import { knowledgeDocuments, toPageRequest, toSchemaPageResult } from '~/contracts'
import { LONG_TIMEOUT_MS, throwOnFailed } from '~/request'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type KnowledgeRow = ResponseOf<'knowledge-documents.list'>['items'][number]
export type KnowledgeDetail = ResponseOf<'knowledge-documents.get'>
export type KnowledgeCitation = ResponseOf<'knowledge-documents.search'>['citations'][number]
export type KnowledgeSourceType = KnowledgeRow['sourceType']
export type KnowledgeIndexStatus = KnowledgeRow['status']

/** 索引状态的标签色 */
export const STATUS_TONE = { Pending: 'warning', Indexed: 'success', Failed: 'danger' } as const

/** 索引状态的文案键 */
export function statusLabelKey(status: KnowledgeIndexStatus): string {
  if (status === 'Indexed')
    return 'ai.knowledge_documents.status_indexed'
  return status === 'Failed'
    ? 'ai.knowledge_documents.status_failed'
    : 'ai.knowledge_documents.status_pending'
}

/** 来源类型的文案键 */
export function sourceTypeLabelKey(type: KnowledgeSourceType): string {
  return type === 'UploadFile'
    ? 'ai.knowledge_documents.source_upload'
    : 'ai.knowledge_documents.source_paste'
}

/** 摄取弹窗能读的文件（前端读成文本提交，不限大小） */
export const INGEST_FILE_ACCEPT = '.txt,.md,.markdown,.cs,.ts,.vue,.js,.json,.py,.java,.go,.sql,.yml,.yaml,.html,.css'

/** 摄取弹窗的表单 */
export interface IngestForm {
  title: string
  sourceType: KnowledgeSourceType
  source: string
  text: string
  embeddingProviderCode: string
  remark: string
}

/** 摄取弹窗的初始表单，来源缺省是粘贴文本 */
export function emptyIngestForm(): IngestForm {
  return {
    title: '',
    sourceType: 'PasteText',
    source: '',
    text: '',
    embeddingProviderCode: '',
    remark: '',
  }
}

/** 去掉首尾空白；只有空白的按没填提交（null） */
function blankToNull(value: string): null | string {
  return value.trim() === ''
    ? null
    : value.trim()
}

/** 摄取时要校验的字段 */
export type IngestField = 'text' | 'title'

/**
 * 摄取表单的全部问题（提交前校验），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 */
export function ingestProblems(t: Translate, form: IngestForm): FieldProblems<IngestField> {
  const required = (value: string, label: string) => !value.trim() && t('common.messages.field_required', {
    field: t(label),
  })
  return {
    title: required(form.title, 'ai.knowledge_documents.form_title'),
    text: required(form.text, 'ai.knowledge_documents.form_text'),
  }
}

/**
 * 检索试玩的问题：没填问题即报在问题框下
 * @param t 翻译
 * @param question 问题
 */
export function queryProblems(t: Translate, question: string): FieldProblems<'question'> {
  return {
    question: !question.trim() && t('ai.knowledge_documents.validate_query'),
  }
}

/**
 * SchemaPage 的资源：分页与删除，关键字匹配标题与来源
 * 只看调用方一侧
 */
export function knowledgeDocumentsResource(): SchemaResource<KnowledgeRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await knowledgeDocuments.list(toPageRequest(params, {
        multiples: ['sourceType', 'status'],
      })),
      params,
    ),
    remove: async id => throwOnFailed(await knowledgeDocuments.delete({
      ids: [
        String(id),
      ],
    })),
  }
}

/**
 * 摄取弹窗：粘贴文本或从文件读取
 * 读到文件后来源记文件名，标题为空即取文件名
 * 索引失败时文档照样保存并成功返回，页面按状态提示
 */
export function useKnowledgeIngest() {
  const open = ref(false)
  const form = reactive<IngestForm>(emptyIngestForm())
  const submitting = ref(false)

  /** 打开摄取弹窗，表单从空白开始 */
  function startCreate() {
    Object.assign(form, emptyIngestForm())
    open.value = true
  }

  /** 把读到的文件内容填进表单，来源改成上传文件 */
  function applyFile(name: string, text: string) {
    form.text = text
    form.source = name
    form.sourceType = 'UploadFile'
    // 已经写了标题的不覆盖
    if (form.title.trim() === '')
      form.title = name
  }

  /** 摄取成功关弹窗并返回文档；失败原样抛出，由页面提示 */
  async function submit(): Promise<KnowledgeDetail> {
    submitting.value = true
    try {
      const document = await knowledgeDocuments.ingest({
        title: form.title.trim(),
        text: form.text,
        sourceType: form.sourceType,
        source: blankToNull(form.source),
        embeddingProviderCode: blankToNull(form.embeddingProviderCode),
        order: 0,
        remark: blankToNull(form.remark),
      }, { timeoutMs: LONG_TIMEOUT_MS })
      open.value = false
      return document
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    form,
    submitting,
    startCreate,
    applyFile,
    submit,
  }
}

/**
 * 检索试玩，只在调用方一侧检索
 * 答案里的 [n] 对应列表里第 n 个片段
 */
export function useKnowledgePlayground() {
  const question = ref('')
  const top = ref(5)
  const provider = ref('')
  const wantAnswer = ref(true)
  const loading = ref(false)
  const answer = ref<null | string>(null)
  const citations = ref<KnowledgeCitation[]>([])
  const searched = ref(false)

  /**
   * 要答案走 `knowledge-documents.query`，只要片段走 `knowledge-documents.search`
   * 没填问题不发请求，返回 false；请求失败抛出，由页面提示
   */
  async function run(): Promise<boolean> {
    const text = question.value.trim()
    // 页面已经校验过，这里再兜一次
    if (text === '')
      return false
    loading.value = true
    try {
      const request = {
        question: text,
        top: top.value,
        provider: blankToNull(provider.value),
      }
      if (wantAnswer.value) {
        const result = await knowledgeDocuments.query({ ...request, answer: true }, { timeoutMs: LONG_TIMEOUT_MS })
        answer.value = result.answer ?? null
        citations.value = result.citations
      }
      // 只要片段时没有答案，把上一次的答案清掉
      else {
        const result = await knowledgeDocuments.search(request, { timeoutMs: LONG_TIMEOUT_MS })
        answer.value = null
        citations.value = result.citations
      }
      searched.value = true
      return true
    }
    finally {
      loading.value = false
    }
  }

  return {
    question,
    top,
    provider,
    wantAnswer,
    loading,
    answer,
    citations,
    searched,
    run,
  }
}

/** 片段的显示名：标题，没有即来源，再没有即文档 ID */
export function citationTitle(citation: KnowledgeCitation): string {
  return citation.title || citation.source || citation.documentId
}

/**
 * 文档详情：按 ID 取原文与索引状态
 * 从命中片段打开时带上片段正文，原文里找得到就标出来；连着打开两次时只认后一次
 */
export function useKnowledgeDetail() {
  const open = ref(false)
  const loading = ref(false)
  const document = ref<KnowledgeDetail | null>(null)
  const hit = ref<null | string>(null)
  let latest = 0

  /** 加载失败关掉抽屉并抛出，由页面提示 */
  async function show(id: string, hitText: null | string = null) {
    // 记下这是第几次打开；响应回来时已经又开了别的，就整份丢掉
    const current = ++latest
    document.value = null
    hit.value = hitText
    open.value = true
    loading.value = true
    try {
      // 以下三处都只认最后一次打开，先开的晚到也不动界面
      const loaded = await knowledgeDocuments.get({ id })
      if (current === latest)
        document.value = loaded
    }
    catch (error) {
      if (current === latest)
        open.value = false
      throw error
    }
    finally {
      if (current === latest)
        loading.value = false
    }
  }

  return {
    open,
    loading,
    document,
    hit,
    show,
  }
}

/** 原文按命中片段切成三段；没有片段或原文里找不到时整段都在 `before` */
export function splitByHit(text: string, hit: null | string): { before: string, hit: string, after: string } {
  const needle = hit?.trim() ?? ''
  // 片段先去掉首尾空白再到原文里找
  const at = needle === ''
    ? -1
    : text.indexOf(needle)
  return at < 0
    ? { before: text, hit: '', after: '' }
    : {
        before: text.slice(0, at),
        hit: needle,
        after: text.slice(at + needle.length),
      }
}
