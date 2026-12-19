<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!--
  表单 / 表单模板页面
  职责：管理本侧（平台或当前租户）的表单模板：新增与编辑元数据、在设计器里改草稿、发布版本、启停与删除
  接口取自后端契约（form-templates.*）；发布出的版本不再改动，流程定义按编码与版本绑定它
-->
<script setup lang="ts">
import type { FormTemplateDetail, FormTemplateRow } from './components/form-template-model'
import type FormTemplateEditor from './components/FormTemplateEditor.vue'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance, SchemaResource } from '~/components'
import type { FormTemplateStatus } from '~/contracts'
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { onBeforeRouteLeave } from 'vue-router'
import { renderTag, SchemaPage, statusConfirmText } from '~/components'
import { dialog, toast } from '~/composables'
import { formTemplates, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { formatDate } from '~/utils'
import TemplateEditor from './components/FormTemplateEditor.vue'
import MetadataModal from './components/FormTemplateMetadataModal.vue'

defineOptions({ name: 'FormsTemplatesView' })

const { t } = useI18n()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
const editorRef = ref<InstanceType<typeof FormTemplateEditor> | null>(null)
const editorVisible = ref(false)
const editorDetail = ref<FormTemplateDetail | null>(null)
const metadataVisible = ref(false)
/** 编辑弹窗里的模板详情；null 是新增 */
const metadataDetail = ref<FormTemplateDetail | null>(null)
const actionLoading = ref(false)

// 设计器开着时离开本页，先确认丢弃未保存的修改
onBeforeRouteLeave(async () => !editorVisible.value || (await editorRef.value?.confirmDiscard()) !== false)

/** 按当前查询条件重新取列表 */
function reload(): void {
  void schemaPageRef.value?.reload()
}

/** 列配置与动作给的行不带类型，转成本页的行类型 */
function asRow(row: unknown): FormTemplateRow {
  return row as FormTemplateRow
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对
const statusOptions = computed<{ label: string, value: FormTemplateStatus }[]>(() => [
  {
    label: t('common.statuses.enabled'),
    value: 'Active',
  },
  {
    label: t('common.statuses.disabled'),
    value: 'Disabled',
  },
])

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('forms.templates.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('forms.templates.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'templateCode',
    title: t('forms.templates.template_code'),
    dataType: 'string',
    sortable: true,
    minWidth: 160,
    order: 1,
  },
  {
    key: 'templateName',
    title: t('forms.templates.template_name'),
    dataType: 'string',
    sortable: true,
    minWidth: 160,
    order: 2,
  },
  {
    key: 'category',
    title: t('forms.templates.category'),
    dataType: 'string',
    sortable: true,
    searchable: true,
    minWidth: 120,
    order: 3,
  },
  {
    key: 'publishedVersion',
    title: t('forms.templates.published_version'),
    dataType: 'number',
    sortable: true,
    width: 110,
    order: 4,
    render: (row) => {
      const version = asRow(row).publishedVersion
      return version > 0
        ? renderTag(t('forms.templates.version_label', { version }), 'info')
        : renderTag(t('forms.templates.unpublished'), 'neutral')
    },
  },
  {
    key: 'status',
    title: t('forms.templates.status'),
    dataType: 'enum',
    searchable: true,
    sortable: true,
    options: statusOptions.value,
    width: 100,
    order: 5,
    render: row => asRow(row).status === 'Active'
      ? renderTag(t('common.statuses.enabled'), 'success')
      : renderTag(t('common.statuses.disabled'), 'danger'),
  },
  {
    key: 'order',
    title: t('forms.templates.order'),
    dataType: 'number',
    sortable: true,
    width: 80,
    order: 6,
  },
  {
    key: 'description',
    title: t('forms.templates.description'),
    dataType: 'string',
    minWidth: 180,
    order: 7,
  },
  {
    key: 'createdAt',
    title: t('forms.templates.created_at'),
    dataType: 'datetime',
    sortable: true,
    width: 170,
    order: 8,
    render: row => formatDate(asRow(row).createdAt),
  },
])

const resource: SchemaResource<FormTemplateRow> = {
  page: async params => toSchemaPageResult(await formTemplates.list(toPageRequest(params, {
    filters: { category: 'eq', status: 'eq' },
  })), params),
}

const schema = computed<PageSchema>(() => ({
  pageCode: 'forms.templates',
  pageName: t('forms.templates.page_name'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('forms.templates.action_create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'forms.form-templates.create',
    },
    {
      key: 'design',
      title: t('forms.templates.action_design'),
      scope: 'row',
      icon: 'lucide:pen-tool',
      permission: 'forms.form-templates.read',
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'forms.form-templates.update',
    },
    {
      key: 'toggle',
      title: t('forms.templates.action_toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).status === 'Active', asRow(row).templateName),
      permission: 'forms.form-templates.update',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:trash-2',
      permission: 'forms.form-templates.delete',
      disabled: row => asRow(row).status !== 'Disabled',
    },
  ],
}))

/** 工具栏与行操作的分发 */
function onAction(payload: SchemaActionPayload): void {
  const row = payload.row as FormTemplateRow | undefined
  // 新增没有行，直接开空的元数据弹窗；其余动作都要带着行
  if (payload.key === 'create') {
    metadataDetail.value = null
    metadataVisible.value = true
    return
  }
  if (!row)
    return
  if (payload.key === 'design')
    void openEditor(row)
  else if (payload.key === 'edit')
    void openMetadata(row)
  else if (payload.key === 'toggle')
    void toggleStatus(row)
  else if (payload.key === 'delete')
    remove(row)
}

/** 取最新详情（草稿与并发戳）再打开 */
async function fetchDetail(row: FormTemplateRow): Promise<FormTemplateDetail | null> {
  try {
    return await formTemplates.get({ id: row.id })
  }
  catch (error) {
    toast.danger((error as Error).message || t('forms.templates.not_found'))
    return null
  }
}

/** 打开元数据弹窗；取不到最新详情就不开 */
async function openMetadata(row: FormTemplateRow): Promise<void> {
  const detail = await fetchDetail(row)
  if (!detail)
    return
  metadataDetail.value = detail
  metadataVisible.value = true
}

/** 打开设计器；取不到最新详情就不开 */
async function openEditor(row: FormTemplateRow): Promise<void> {
  const detail = await fetchDetail(row)
  if (!detail)
    return
  editorDetail.value = detail
  editorVisible.value = true
}

/** 元数据存好后刷新列表；新建的模板是空白的，接着打开设计器 */
function onMetadataSaved(detail: FormTemplateDetail, created: boolean): void {
  reload()
  if (!created)
    return
  editorDetail.value = detail
  editorVisible.value = true
}

/** 用列表返回的并发戳启停，防止覆盖并行编辑 */
async function toggleStatus(row: FormTemplateRow): Promise<void> {
  // 上一次启停还没返回，不重复提交
  if (actionLoading.value)
    return
  actionLoading.value = true
  try {
    await formTemplates.setStatus({
      id: row.id,
      concurrencyStamp: row.concurrencyStamp,
      status: row.status === 'Active'
        ? 'Disabled'
        : 'Active',
    })
    toast.success(t('forms.templates.status_success'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('forms.templates.status_failed'))
  }
  finally {
    actionLoading.value = false
  }
}

/** 只删停用的模板：删除是批量形态，逐项失败时报出后端给的原因 */
function remove(row: FormTemplateRow): void {
  void dialog.confirm({
    badge: 'warning',
    tone: 'danger',
    title: t('forms.templates.delete_title'),
    content: t('forms.templates.delete_confirm', { name: row.templateName }),
    okText: t('common.actions.delete'),
    cancelText: t('common.actions.cancel'),
    /** 确认后删除；失败返回 false，确认框留着不关 */
    onOk: async () => {
      try {
        throwOnFailed(await formTemplates.delete({
          ids: [row.id],
        }))
        toast.success(t('forms.templates.delete_success'))
        reload()
        return true
      }
      catch (error) {
        toast.danger((error as Error).message || t('forms.templates.delete_failed'))
        return false
      }
    },
  })
}
</script>

<template>
  <div class="flex h-full min-h-0 flex-col">
    <SchemaPage ref="schemaPageRef" class="min-h-0 flex-1" :schema="schema" @action="onAction" />

    <TemplateEditor
      ref="editorRef"
      v-model:show="editorVisible"
      :detail="editorDetail"
      @saved="reload"
    />

    <MetadataModal
      v-model:show="metadataVisible"
      :detail="metadataDetail"
      @saved="onMetadataSaved"
    />
  </div>
</template>
