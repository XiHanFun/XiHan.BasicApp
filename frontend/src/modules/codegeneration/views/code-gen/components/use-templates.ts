/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import { codegenTemplates, toPageRequest, toSchemaPageResult } from '~/contracts'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type TemplateRow = ResponseOf<'codegen-templates.list'>['items'][number]
export type TemplateDetail = ResponseOf<'codegen-templates.get'>
export type WriteMode = TemplateRow['writeMode']
export type TemplateEngine = TemplateRow['templateEngine']
export type Artifact = ResponseOf<'codegen-tables.preview'>['files'][number]
export type ArtifactSide = Artifact['side']

export const WRITE_MODES: readonly WriteMode[] = ['AlwaysOverwrite', 'WriteOnce']
/** 引擎只有 Scriban */
export const TEMPLATE_ENGINES: readonly TemplateEngine[] = ['Scriban']

/** 提交前要校验的字段 */
export type TemplateField = 'templateCode' | 'templateName'

/** 模板表单里提交前要看的部分：id 为空即新建 */
export interface TemplateCheckedForm {
  id: null | string
  templateCode: string
  templateName: string
}

/**
 * 模板表单的全部问题（提交前校验），字段名 → 文案
 * 编码建后不可改，只在新建时校验；正文可以留空，不在这里查
 * @param t 翻译
 * @param form 表单
 */
export function templateProblems(t: Translate, form: TemplateCheckedForm): FieldProblems<TemplateField> {
  const code = form.templateCode.trim()
  const codeProblem = code === ''
    ? t('codegeneration.code_gen.template.validate_code_required')
    : /\s/.test(code) && t('codegeneration.code_gen.template.validate_code_format')
  return {
    templateCode: form.id === null && codeProblem,
    templateName: !form.templateName.trim() && t('codegeneration.code_gen.template.validate_name_required'),
  }
}

/** SchemaPage 的资源：分页与删除，关键字匹配编码、名称与描述 */
export function templatesResource(): SchemaResource<TemplateRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await codegenTemplates.list(toPageRequest(params, {
        multiples: ['templateType', 'writeMode', 'status'],
      })),
      params,
    ),
  }
}

/** 预览里的一个目录树节点：目录以路径前缀为键，文件以产物下标为键 */
export interface ArtifactTreeNode {
  value: string
  label: string
  /** 文件节点的产物下标；目录节点为空 */
  index?: number
  writeOnce?: boolean
  children?: ArtifactTreeNode[]
}

/**
 * 产物按路径组成目录树，目录在前、各自按名称排
 * index 是产物在完整列表里的下标，分栏过滤后选中态仍按它定位
 */
export function buildArtifactTree(entries: readonly { artifact: Artifact, index: number }[]): ArtifactTreeNode[] {
  const roots: ArtifactTreeNode[] = []
  const directories = new Map<string, ArtifactTreeNode>()
  for (const { artifact, index } of entries) {
    const segments = artifact.path.replace(/\\/g, '/').split('/').filter(Boolean)
    const fileName = segments.pop() ?? artifact.path
    let siblings = roots
    let prefix = ''
    // 沿路径逐层往下走，还没有的目录当场建上
    for (const segment of segments) {
      prefix = prefix
        ? `${prefix}/${segment}`
        : segment
      let directory = directories.get(prefix)
      if (!directory) {
        directory = { value: `dir:${prefix}`, label: segment, children: [] }
        directories.set(prefix, directory)
        siblings.push(directory)
      }
      siblings = directory.children!
    }
    // 走到底：文件挂在最里面那层目录下
    siblings.push({
      value: `file:${index}`,
      label: fileName,
      index,
      writeOnce: artifact.writeMode === 'WriteOnce',
    })
  }

  /** 逐层排：目录在前，同类按名称 */
  function sort(nodes: ArtifactTreeNode[]): ArtifactTreeNode[] {
    nodes.sort((a, b) => {
      const aIsDirectory = a.children !== undefined
      if (aIsDirectory !== (b.children !== undefined)) {
        return aIsDirectory
          ? -1
          : 1
      }
      return a.label.localeCompare(b.label)
    })
    for (const node of nodes) {
      if (node.children)
        sort(node.children)
    }
    return nodes
  }

  return sort(roots)
}

/** 文件类型图标（只用离线图标集 lucide / mdi，mdi 首次显示时才下载） */
export function fileIconOf(fileName: string): string {
  switch (fileName.slice(fileName.lastIndexOf('.') + 1).toLowerCase()) {
    case 'cs':
      return 'mdi:language-csharp'
    case 'ts':
      return 'mdi:language-typescript'
    case 'vue':
      return 'mdi:vuejs'
    case 'json':
      return 'mdi:code-json'
    case 'md':
      return 'mdi:language-markdown'
    case 'csproj':
    case 'xml':
      return 'lucide:file-code'
    default:
      return 'lucide:file'
  }
}
