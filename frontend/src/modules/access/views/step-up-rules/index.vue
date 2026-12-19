<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!--
  授权 / 二次验证规则（平台侧）
  给操作额外要求最近验证过身份，或把代码声明的有效期缩短；只能比代码更严，生效的是两者较短的那个
-->
<script setup lang="ts">
import type { StepUpRuleRow } from './use-step-up-rules'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { computed, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, SchemaPage, XCombobox, XEditModal, XFieldLabel, XInput, XNumberInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { stepUpRules } from '~/contracts'
import { throwOnFailed } from '~/request'
import { MAX_MAX_AGE, MIN_MAX_AGE, stepUpRuleProblems, stepUpRulesResource, useStepUpRuleEditor } from './use-step-up-rules'

defineOptions({ name: 'AccessStepUpRulesPage' })

const { t } = useI18n()
const editor = useStepUpRuleEditor()
const resource = stepUpRulesResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => stepUpRuleProblems(t, editor.form, editor.isEdit.value),
  root: editFormId,
})

/** 重新加载列表当前页 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** SchemaPage 的行类型放宽过，回调里按本页的行类型取用 */
const asRow = (row: object) => row as StepUpRuleRow

/** 有效期按整分钟或秒显示 */
function durationText(seconds: null | number | undefined): string {
  // 代码里没有声明有效期
  if (seconds == null)
    return t('access.step_up_rules.not_declared')
  return seconds % 60 === 0
    ? t('access.step_up_rules.minutes', { n: seconds / 60 })
    : t('access.step_up_rules.seconds', { n: seconds })
}

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('access.step_up_rules.fields.operation'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('access.step_up_rules.search_placeholder'),
    order: 0,
  },
  {
    key: 'operationTitle',
    title: t('access.step_up_rules.fields.operation'),
    dataType: 'string',
    minWidth: 180,
    fixed: 'left',
    order: 1,
    render: row => asRow(row).operationTitle ?? asRow(row).operationId,
  },
  {
    key: 'operationId',
    title: t('access.step_up_rules.fields.operation_id'),
    dataType: 'string',
    minWidth: 200,
    sortable: true,
    order: 2,
  },
  {
    key: 'maxAge',
    title: t('access.step_up_rules.fields.max_age'),
    dataType: 'number',
    width: 120,
    sortable: true,
    order: 3,
    render: row => durationText(asRow(row).maxAge),
  },
  {
    key: 'declaredMaxAge',
    title: t('access.step_up_rules.fields.declared_max_age'),
    dataType: 'number',
    width: 140,
    order: 4,
    render: row => durationText(asRow(row).declaredMaxAge),
  },
  {
    key: 'remark',
    title: t('access.step_up_rules.fields.remark'),
    dataType: 'string',
    minWidth: 160,
    order: 5,
  },
  {
    key: 'createdAt',
    title: t('access.step_up_rules.fields.created_at'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 6,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'access.step-up-rules',
  batchRemovable: true,
  removePermission: 'access.step-up-rules.delete',
  pageName: t('access.step_up_rules.title'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('access.step_up_rules.add'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'access.step-up-rules.create',
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'access.step-up-rules.update',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:trash-2',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).operationTitle ?? asRow(row).operationId),
      permission: 'access.step-up-rules.delete',
    },
  ],
}))

/** 分发页面与行操作：新建、编辑、删除（删除在 SchemaPage 里已二次确认） */
function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      // 弹窗先打开，候选操作随后取；取不到只提示，弹窗留着
      fieldErrors.clear()
      editor.startCreate().catch((error: unknown) => toast.danger((error as Error).message || t('common.messages.load_failed')))
      break
    case 'edit':
      if (row) {
        fieldErrors.clear()
        editor.startEdit(row)
      }
      break
    case 'delete':
      if (row)
        void handleDelete(row)
      break
  }
}

/** 删除一条规则并刷新列表；批量接口里的逐项失败也抛出来提示 */
async function handleDelete(row: StepUpRuleRow) {
  try {
    throwOnFailed(await stepUpRules.delete({
      ids: [row.id],
    }))
    toast.success(t('common.messages.delete_success'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.delete_failed'))
  }
}

/** 新建时的候选操作：显示名在前，操作 ID 与代码声明的有效期作副文本（一起参与筛选） */
const operationOptions = computed(() => editor.operations.value.map(operation => ({
  label: operation.title ?? operation.id,
  value: operation.id,
  description: operation.declaredMaxAge == null
    ? operation.id
    : `${operation.id} · ${t('access.step_up_rules.declared', {
      duration: durationText(operation.declaredMaxAge),
    })}`,
})))

/** 编辑时只显示那一个操作 */
const editingOptions = computed(() => {
  const rule = editor.editing.value
  return rule
    ? [
        {
          label: rule.operationTitle ?? rule.operationId,
          value: rule.operationId,
          description: rule.operationId,
        },
      ]
    : []
})

/** 有效期的填写说明：代码里声明过有效期的，上限就是声明的那个值 */
const maxAgeHelp = computed(() => editor.declaredMaxAge.value == null
  ? t('access.step_up_rules.max_age_help', { min: MIN_MAX_AGE, max: MAX_MAX_AGE })
  : t('access.step_up_rules.max_age_help_declared', {
      min: MIN_MAX_AGE,
      declared: durationText(editor.declaredMaxAge.value),
    }))

/** 选中或清空操作；清空时存成空串，交给必填校验 */
function onOperationChange(value: unknown) {
  editor.form.operationId = typeof value === 'string'
    ? value
    : ''
}

const modalTitle = computed(() => editor.isEdit.value
  ? t('access.step_up_rules.modal_edit_title')
  : t('access.step_up_rules.modal_add_title'))

/** 提交规则表单：前端查出问题就报在字段下方、不发请求；成功后提示并刷新列表，失败提示、弹窗留着 */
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
        <XhFieldRoot :invalid="fieldErrors.invalid('operationId')" required class="xh-span-2">
          <XFieldLabel :help="t('access.step_up_rules.operation_help')">
            {{ t('access.step_up_rules.fields.operation') }}
          </XFieldLabel>
          <XhFieldControl>
            <XCombobox
              name="operationId"
              :options="editor.isEdit.value ? editingOptions : operationOptions"
              :value="editor.form.operationId || null"
              :loading="editor.operationsLoading.value"
              :disabled="editor.isEdit.value"
              :placeholder="t('access.step_up_rules.operation_placeholder')"
              @update:value="onOperationChange"
            />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('operationId') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('maxAge')" required>
          <XFieldLabel :help="maxAgeHelp">
            {{ t('access.step_up_rules.fields.max_age_seconds') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.maxAge" name="maxAge" :min="MIN_MAX_AGE" :max="MAX_MAX_AGE" :step="30" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('maxAge') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('access.step_up_rules.fields.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.remark" name="remark" clearable :rows="2" type="textarea" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>
