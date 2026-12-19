<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { TableDetail, TableEditForm } from './use-tables'
import type { SelectOption } from '~/types'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSpinner } from '@xihan-ui/vue'
import { computed, reactive, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { codegenTables } from '~/contracts'
import { DATABASE_TYPE_OPTIONS } from './use-datasources'
import { ALL_ACTIONS, DELIVERY_TYPES, enumKey, GENERATION_SCOPES, GENERATION_TARGETS, parseEnabledActions, serializeEnabledActions, tableEditProblems, TEMPLATE_TYPES } from './use-tables'

/**
 * 代码生成的编辑表配置弹窗：类名、命名空间、生成模式与生成目标等整体修改，状态一起提交
 *
 * 没有父菜单（生成的页面登记在所属包的 Pages.cs、目录按包）；生成目标是新建包或加入已有包
 */
defineOptions({ name: 'CodegenTableEditModal' })

const props = defineProps<{
  show: boolean
  tableId: null | string
}>()

const emit = defineEmits<{
  'update:show': [value: boolean]
  'saved': []
}>()

const { t } = useI18n()

/** 编辑弹窗的保存钮靠这个 id 关联到表单 */
const editFormId = useId()

type Table = TableDetail['table']

const loading = ref(false)
const submitLoading = ref(false)
const current = ref<Table | null>(null)
const form = reactive<TableEditForm>(emptyForm())
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => tableEditProblems(t, form),
  root: editFormId,
})
/** 本表的列（主键列、树列、外键列的下拉，来源是详情带的列） */
const columnOptions = ref<SelectOption[]>([])
/** 别的表（主从模式选主表），每次打开重新取 */
const tableOptions = ref<SelectOption[]>([])

const isTree = computed(() => form.templateType === 'Tree')
const isMasterDetail = computed(() => form.templateType === 'MasterDetail')

/** 空白表单，详情取回来之前先用它 */
function emptyForm(): TableEditForm {
  return {
    tableName: '',
    tableComment: '',
    className: '',
    namespace: '',
    moduleName: '',
    businessName: '',
    functionName: '',
    author: '',
    templateType: 'Single',
    deliveryType: 'Zip',
    scope: 'All',
    target: 'NewPackage',
    enabledActions: [...ALL_ACTIONS],
    databaseType: 'PostgreSql',
    primaryKeyColumn: null,
    treeParentColumn: null,
    treeNameColumn: null,
    masterTableId: null,
    masterForeignKey: null,
    status: 'Active',
  }
}

/** 枚举值换成下拉选项 */
function options<T extends string>(group: string, values: readonly T[]): SelectOption[] {
  return values.map(value => ({
    label: t(enumKey(group, value)),
    value,
  }))
}

const templateTypeOptions = computed(() => options('template_type', TEMPLATE_TYPES))
const deliveryTypeOptions = computed(() => options('delivery_type', DELIVERY_TYPES))
const scopeOptions = computed(() => options('scope', GENERATION_SCOPES))
const targetOptions = computed(() => options('target', GENERATION_TARGETS))
const actionOptions = computed(() => options('action', ALL_ACTIONS))
const databaseTypeOptions = computed<SelectOption[]>(() => DATABASE_TYPE_OPTIONS.map(option => ({ label: option.label, value: option.value })))
const statusOptions = computed<SelectOption[]>(() => [
  {
    label: t('common.statuses.enabled'),
    value: 'Active',
  },
  {
    label: t('common.statuses.disabled'),
    value: 'Disabled',
  },
])

// 每次打开都重新取这张表的配置
watch(
  () => props.show,
  (visible) => {
    if (!visible)
      return
    // 同步进入加载态并清掉上一行残留，免得弹窗先渲染旧数据再整体跳一次
    loading.value = true
    Object.assign(form, emptyForm())
    fieldErrors.clear()
    columnOptions.value = []
    // 上次的候选排除的是上一张表，也没有期间新导入的
    tableOptions.value = []
    current.value = null
    void loadDetail()
  },
)

/** 第几次打开：只认最后一次 */
let detailSeq = 0

/**
 * 取表配置填进表单，列也取来作主键、树与主从字段的候选；取不到就收起弹窗
 * 期间又打开了别的表的，这次作废：填进来就会把眼前的改动存到那张表上
 */
async function loadDetail() {
  const seq = ++detailSeq
  if (!props.tableId) {
    loading.value = false
    return
  }
  try {
    const detail = await codegenTables.get({ id: props.tableId })
    if (seq !== detailSeq)
      return
    const table = detail.table
    current.value = table
    columnOptions.value = detail.columns.map(column => ({
      label: column.columnComment
        ? `${column.columnName}（${column.columnComment}）`
        : column.columnName,
      value: column.columnName,
    }))
    Object.assign(form, {
      tableName: table.tableName,
      tableComment: table.tableComment ?? '',
      className: table.className,
      namespace: table.namespace ?? '',
      moduleName: table.moduleName ?? '',
      businessName: table.businessName ?? '',
      functionName: table.functionName ?? '',
      author: table.author ?? '',
      templateType: table.templateType,
      deliveryType: table.deliveryType,
      scope: table.scope,
      target: table.target,
      enabledActions: parseEnabledActions(table.enabledActions),
      databaseType: table.databaseType,
      primaryKeyColumn: table.primaryKeyColumn ?? null,
      treeParentColumn: table.treeParentColumn ?? null,
      treeNameColumn: table.treeNameColumn ?? null,
      masterTableId: table.masterTableId ?? null,
      masterForeignKey: table.masterForeignKey ?? null,
      status: table.status,
    } satisfies TableEditForm)
    // 主从表要选主表，先把候选取来
    if (form.templateType === 'MasterDetail')
      void ensureTableOptions()
  }
  catch (error) {
    // 作废的那次失败与眼前的弹窗无关，不提示也不收起
    if (seq !== detailSeq)
      return
    toast.danger((error as Error).message || t('codegeneration.code_gen.table_edit.load_failed'))
    emit('update:show', false)
  }
  finally {
    if (seq === detailSeq)
      loading.value = false
  }
}

/** 惰性加载别的表（主从模式选主表），排除本表；取不到就提示，再切到主从模式时重取 */
async function ensureTableOptions() {
  if (tableOptions.value.length > 0)
    return
  try {
    const { items } = await codegenTables.options({})
    tableOptions.value = items.filter(item => item.id !== props.tableId).map(item => ({ label: `${item.tableName}（${item.className}）`, value: item.id }))
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.load_failed'))
  }
}

// 换生成模式：清掉与新模式无关的结构字段，主从时惰性拉取表
watch(() => form.templateType, (type) => {
  if (type !== 'Tree') {
    form.treeParentColumn = null
    form.treeNameColumn = null
  }
  if (type !== 'MasterDetail') {
    form.masterTableId = null
    form.masterForeignKey = null
  }
  else {
    void ensureTableOptions()
  }
})

/** 只有空白的交 null，其余去掉首尾空白 */
function blankToNull(value: string): null | string {
  return value.trim() === ''
    ? null
    : value.trim()
}

/** 校验后整体保存，成了收起弹窗 */
async function handleSubmit() {
  const table = current.value
  if (!table || !fieldErrors.check())
    return
  submitLoading.value = true
  try {
    await codegenTables.update({
      id: table.id,
      concurrencyStamp: table.concurrencyStamp,
      tableName: form.tableName.trim(),
      tableComment: blankToNull(form.tableComment),
      className: form.className.trim(),
      namespace: blankToNull(form.namespace),
      moduleName: blankToNull(form.moduleName),
      businessName: blankToNull(form.businessName),
      functionName: blankToNull(form.functionName),
      author: blankToNull(form.author),
      templateType: form.templateType,
      deliveryType: form.deliveryType,
      scope: form.scope,
      target: form.target,
      enabledActions: serializeEnabledActions(form.enabledActions),
      databaseType: form.databaseType,
      primaryKeyColumn: form.primaryKeyColumn,
      // 树与主从的字段只在对应模式下交，别的模式交空
      treeParentColumn: isTree.value ? form.treeParentColumn : null,
      treeNameColumn: isTree.value ? form.treeNameColumn : null,
      masterTableId: isMasterDetail.value ? form.masterTableId : null,
      masterForeignKey: isMasterDetail.value ? form.masterForeignKey : null,
      // 数据源、选项与备注在这里没有入口，原样交回，免得保存时被写成空
      dataSourceId: table.dataSourceId ?? null,
      options: table.options ?? null,
      status: form.status,
      remark: table.remark ?? null,
    })
    toast.success(t('common.messages.save_success'))
    emit('saved')
    emit('update:show', false)
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
  finally {
    submitLoading.value = false
  }
}
</script>

<template>
  <XEditModal
    :show="show"
    :title="t('codegeneration.code_gen.table_edit.title')"
    :loading="submitLoading"
    :form-id="editFormId"
    @update:show="emit('update:show', $event)"
  >
    <!-- 表单常驻、加载期叠一层遮罩：v-if 摘挂会让弹窗高度在打开瞬间连跳两次 -->
    <div class="xh-loading-stage" :class="{ 'is-loading': loading }">
      <div class="xh-loading-stage__veil">
        <XhSpinner />
      </div>
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" novalidate @submit="handleSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('tableName')" required>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_table_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.tableName" name="tableName" disabled />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('tableName') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('className')" required>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_class_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.className" name="className" clearable />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('className') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_namespace') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.namespace" name="namespace" clearable :placeholder="t('codegeneration.code_gen.table_edit.form_namespace_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_module_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.moduleName" name="moduleName" clearable />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_business_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.businessName" name="businessName" clearable />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_function_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.functionName" name="functionName" clearable />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_author') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.author" name="author" clearable />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_template_type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.templateType" name="templateType" :options="templateTypeOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_target') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.target" name="target" :options="targetOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_gen_type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.deliveryType" name="deliveryType" :options="deliveryTypeOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_generation_scope') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.scope" name="scope" :options="scopeOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('enabledActions')">
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_enabled_actions') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect
              v-model:value="form.enabledActions"
              name="enabledActions"
              multiple
              :max-tag-count="3"
              :options="actionOptions"
              :placeholder="t('codegeneration.code_gen.table_edit.form_enabled_actions_placeholder')"
            />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('enabledActions') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_database_type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.databaseType" name="databaseType" :options="databaseTypeOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_primary_key_column') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.primaryKeyColumn" name="primaryKeyColumn" clearable :options="columnOptions" :placeholder="t('codegeneration.code_gen.table_edit.form_column_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <template v-if="isTree">
          <XhFieldRoot :invalid="fieldErrors.invalid('treeParentColumn')" required>
            <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_tree_parent_column') }}</XhFieldLabel>
            <XhFieldControl>
              <XSelect v-model:value="form.treeParentColumn" name="treeParentColumn" clearable :options="columnOptions" :placeholder="t('codegeneration.code_gen.table_edit.form_column_placeholder')" />
            </XhFieldControl>
            <XhFieldErrorText>{{ fieldErrors.error('treeParentColumn') }}</XhFieldErrorText>
          </XhFieldRoot>
          <XhFieldRoot :invalid="fieldErrors.invalid('treeNameColumn')" required>
            <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_tree_name_column') }}</XhFieldLabel>
            <XhFieldControl>
              <XSelect v-model:value="form.treeNameColumn" name="treeNameColumn" clearable :options="columnOptions" :placeholder="t('codegeneration.code_gen.table_edit.form_column_placeholder')" />
            </XhFieldControl>
            <XhFieldErrorText>{{ fieldErrors.error('treeNameColumn') }}</XhFieldErrorText>
          </XhFieldRoot>
        </template>
        <template v-if="isMasterDetail">
          <XhFieldRoot :invalid="fieldErrors.invalid('masterTableId')" required>
            <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_master_table') }}</XhFieldLabel>
            <XhFieldControl>
              <XSelect v-model:value="form.masterTableId" name="masterTableId" clearable :options="tableOptions" :placeholder="t('codegeneration.code_gen.table_edit.form_master_table_placeholder')" />
            </XhFieldControl>
            <XhFieldErrorText>{{ fieldErrors.error('masterTableId') }}</XhFieldErrorText>
          </XhFieldRoot>
          <XhFieldRoot :invalid="fieldErrors.invalid('masterForeignKey')" required>
            <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_master_foreign_key') }}</XhFieldLabel>
            <XhFieldControl>
              <XSelect v-model:value="form.masterForeignKey" name="masterForeignKey" clearable :options="columnOptions" :placeholder="t('codegeneration.code_gen.table_edit.form_column_placeholder')" />
            </XhFieldControl>
            <XhFieldErrorText>{{ fieldErrors.error('masterForeignKey') }}</XhFieldErrorText>
          </XhFieldRoot>
        </template>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('codegeneration.code_gen.common.status') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.status" name="status" :options="statusOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('codegeneration.code_gen.table_edit.form_table_comment') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.tableComment" name="tableComment" clearable :rows="2" type="textarea" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </div>
  </XEditModal>
</template>
