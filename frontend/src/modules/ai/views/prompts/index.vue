<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!--
  AI / 提示词
  接口取自后端契约（ai-prompts.*）：列表不带正文，编辑先取详情；启停走行内操作（方案 N4 D4）
-->
<script setup lang="ts">
import type { PromptRow, PromptStatus } from './use-prompts'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { computed, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, renderTag, SchemaPage, statusConfirmText, XEditModal, XInput, XNumberInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { aiPrompts } from '~/contracts'
import { throwOnFailed } from '~/request'
import { promptProblems, promptsResource, usePromptEditor } from './use-prompts'

defineOptions({ name: 'AiPromptsPage' })

const { t } = useI18n()
const editor = usePromptEditor()
const resource = promptsResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => promptProblems(t, editor.form, editor.isEdit.value),
  root: editFormId,
})
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 重新加载列表当前页 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** SchemaPage 的行类型放宽过，回调里按本页的行类型取用 */
const asRow = (row: object) => row as PromptRow

/** 启停状态的显示名 */
function statusLabel(status: PromptStatus): string {
  return status === 'Active'
    ? t('common.statuses.enabled')
    : t('common.statuses.disabled')
}

const statusOptions = computed<SelectOption[]>(() => (['Active', 'Disabled'] as const).map(status => ({
  label: statusLabel(status),
  value: status,
})))

const fields = computed<ListFieldSchema[]>(() => [
  // 仅搜索（不作为列）
  {
    key: 'keyword',
    title: t('ai.prompts.col_name'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('ai.prompts.search_placeholder'),
    order: 0,
  },
  {
    key: 'name',
    title: t('ai.prompts.col_name'),
    dataType: 'string',
    minWidth: 180,
    fixed: 'left',
    sortable: true,
    order: 1,
  },
  {
    key: 'code',
    title: t('ai.prompts.col_code'),
    dataType: 'string',
    minWidth: 150,
    sortable: true,
    order: 2,
  },
  {
    key: 'category',
    title: t('ai.prompts.col_category'),
    dataType: 'string',
    width: 120,
    sortable: true,
    order: 3,
  },
  {
    key: 'version',
    title: t('ai.prompts.col_version'),
    dataType: 'string',
    width: 100,
    order: 4,
  },
  {
    key: 'status',
    title: t('ai.common.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    sortable: true,
    options: statusOptions.value,
    searchPlaceholder: t('ai.common.status'),
    width: 90,
    order: 5,
    render: row => renderTag(statusLabel(asRow(row).status), asRow(row).status === 'Active'
      ? 'success'
      : 'danger'),
  },
  {
    key: 'order',
    title: t('ai.common.order'),
    dataType: 'number',
    width: 80,
    sortable: true,
    order: 6,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'ai.prompts',
  batchRemovable: true,
  removePermission: 'ai.ai-prompts.delete',
  pageName: t('ai.prompts.title'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('ai.prompts.add'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'ai.ai-prompts.create',
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'ai.ai-prompts.update',
    },
    {
      key: 'toggle',
      title: t('ai.common.toggle_status'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).status === 'Active', asRow(row).name),
      permission: 'ai.ai-prompts.update',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:trash-2',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).name),
      permission: 'ai.ai-prompts.delete',
    },
  ],
}))

/** 分发页面与行操作：新建、编辑、启停、删除 */
function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      fieldErrors.clear()
      editor.startCreate()
      break
    case 'edit':
      if (row)
        void handleEdit(row)
      break
    case 'toggle':
      if (row)
        void handleToggle(row)
      break
    case 'delete':
      if (row)
        void handleDelete(row)
      break
  }
}

/** 取详情（列表不带正文）打开编辑弹窗；取不到就不打开，只提示 */
async function handleEdit(row: PromptRow) {
  try {
    fieldErrors.clear()
    await editor.startEdit(row.id)
  }
  catch (error) {
    toast.danger((error as Error).message || t('ai.common.load_detail_failed'))
  }
}

/** 启用与停用互换，成功后刷新列表 */
async function handleToggle(row: PromptRow) {
  try {
    // 带上这一行的并发戳：列表加载之后别人改过的，后端拒绝并提示
    await aiPrompts.setStatus({
      id: row.id,
      concurrencyStamp: row.concurrencyStamp,
      status: row.status === 'Active'
        ? 'Disabled'
        : 'Active',
    })
    toast.success(t('ai.common.status_updated'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('ai.common.status_update_failed'))
  }
}

/** 删除一个提示词并刷新列表；批量接口里的逐项失败也抛出来提示 */
async function handleDelete(row: PromptRow) {
  try {
    const result = await aiPrompts.delete({
      ids: [row.id],
    })
    throwOnFailed(result)
    toast.success(t('common.messages.delete_success'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.delete_failed'))
  }
}

const modalTitle = computed(() => editor.isEdit.value
  ? t('ai.prompts.modal_edit_title')
  : t('ai.prompts.modal_add_title'))

/** 提交提示词表单：前端查出问题就报在字段下方、不发请求；成功后提示并刷新列表，失败提示、弹窗留着 */
async function onSubmit() {
  if (!fieldErrors.check())
    return
  try {
    await editor.submit()
    toast.success(t('common.messages.save_success'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <XEditModal
      v-model:show="editor.open.value"
      :title="modalTitle"
      :loading="editor.submitting.value"
      :form-id="editFormId"
    >
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" novalidate @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('code')" required>
          <XhFieldLabel>{{ t('ai.prompts.form_code') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.code" name="code" clearable :disabled="editor.isEdit.value" :placeholder="t('ai.prompts.form_code_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('ai.prompts.form_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.name" name="name" clearable />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('ai.prompts.form_category') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.category" name="category" clearable :placeholder="t('ai.prompts.form_category_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('ai.prompts.form_version') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.version" name="version" clearable :placeholder="t('ai.prompts.form_version_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('ai.common.order') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.order" name="order" :min="0" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!editor.isEdit.value">
          <XhFieldLabel>{{ t('ai.common.status') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="editor.form.status" name="status" :options="statusOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('content')" required class="xh-span-2">
          <XhFieldLabel>{{ t('ai.prompts.form_content') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.content" name="content" class="prompt-content" :rows="12" type="textarea" :placeholder="t('ai.prompts.form_content_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('content') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('ai.common.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.remark" name="remark" clearable :rows="2" type="textarea" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>

<style scoped>
/* 正文等宽，字号随令牌 */
.prompt-content :deep(textarea) {
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
}
</style>
