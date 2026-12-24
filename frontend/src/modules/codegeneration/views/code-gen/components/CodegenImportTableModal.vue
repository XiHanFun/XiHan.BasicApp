<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ResponseOf } from '~/contracts'
import { isComposingEvent } from '@xihan-ui/core'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhButtonPrefix, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhInputGroupRoot, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, XEditModal, XInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { codegenDatasources, codegenTables } from '~/contracts'
import { databaseTypeLabel } from './use-datasources'

/**
 * 代码生成的导入库表弹窗：从主库或某个数据源挑表，批量导入成表配置
 *
 * 数据源为空即主库；数据库类型按来源取（主库的连接或数据源记录），不让人选（选错了类型映射就错）
 * 导入按表隔离：失败的表留在弹窗里列出原因，成功的已刷新到列表
 */
defineOptions({ name: 'CodegenImportTableModal' })

const props = defineProps<{
  show: boolean
}>()

const emit = defineEmits<{
  'update:show': [value: boolean]
  'imported': []
}>()

const { t } = useI18n()

/** 弹窗的导入钮靠这个 id 关联到表单 */
const editFormId = useId()

/** 主库在下拉里的哨兵值：选项值不收 null */
const PRIMARY = ''

const tableLoading = ref(false)
const submitLoading = ref(false)
const queryKeyword = ref('')
const dataSourceId = ref<string>(PRIMARY)
const dataSourceOptions = ref<{ label: string, value: string }[]>([])
const tableOptions = ref<{ label: string, value: string }[]>([])
const selectedTables = ref<string[]>([])
const importResult = ref<ResponseOf<'codegen-tables.import'> | null>(null)
/** 第几次列表：只认最后一次 */
let listSeq = 0

const selectedCount = computed(() => selectedTables.value.length)
/** 没选表报在选表框下；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => ({
    tableNames: selectedTables.value.length === 0 && t('codegeneration.code_gen.import.validate_select_table'),
  }),
  root: editFormId,
})

// 打开时清掉上次的选择与结果，重取数据源与库里的表；数据源沿用上次选的
watch(
  () => props.show,
  (visible) => {
    if (visible) {
      reset()
      void loadDataSources()
      void loadTables()
    }
  },
)

/** 清掉上次的关键字、选择、候选、导入结果与报错 */
function reset() {
  queryKeyword.value = ''
  selectedTables.value = []
  tableOptions.value = []
  importResult.value = null
  fieldErrors.clear()
}

/** 可选数据源：文案带库类型与库名，免得只看名称时要回想它指向哪 */
async function loadDataSources() {
  const primary = {
    label: t('codegeneration.code_gen.import.data_source_primary'),
    value: PRIMARY,
  }
  try {
    const { items } = await codegenDatasources.options({})
    dataSourceOptions.value = [
      primary,
      ...items.map(item => ({
        label: `${item.sourceName}（${databaseTypeLabel(item.databaseType)} · ${item.databaseName}）`,
        value: item.id,
      })),
    ]
  }
  catch {
    // 取不到就只留主库，照样能导入
    dataSourceOptions.value = [primary]
  }
}

/** 按数据源与关键字列出库里的表；期间又列了一次（换了数据源或关键字）的，这次作废 */
async function loadTables() {
  const seq = ++listSeq
  tableLoading.value = true
  try {
    // 一次列全：取一页最大的 500 张，关键字再收窄
    const page = await codegenTables.dbTables({
      dataSourceId: dataSourceId.value || null,
      keyword: queryKeyword.value.trim() || null,
      page: { index: 1, size: 500 },
    })
    // 期间换了数据源：这份是别的库的表，不填进来
    if (seq !== listSeq)
      return
    tableOptions.value = page.items.map(item => ({
      label: item.comment
        ? `${item.name}（${item.comment}）`
        : item.name,
      value: item.name,
    }))
  }
  catch (error) {
    // 作废的那次失败与眼前的候选无关，不提示
    if (seq !== listSeq)
      return
    toast.danger((error as Error).message || t('codegeneration.code_gen.import.load_tables_failed'))
    tableOptions.value = []
  }
  finally {
    if (seq === listSeq)
      tableLoading.value = false
  }
}

/**
 * 关键字框回车只查表，不隐式提交外层的导入表单
 * 输入法组合中的回车原样放行
 */
function blockImplicitSubmit(event: KeyboardEvent) {
  if (!isComposingEvent(event))
    event.preventDefault()
}

/** 换了数据源：原来选的表不再成立，重新列表 */
function onDataSourceChange() {
  selectedTables.value = []
  void loadTables()
}

/** 批量导入选中的表：全成了收起弹窗，有失败的留着看原因 */
async function handleImport() {
  if (!fieldErrors.check())
    return
  submitLoading.value = true
  importResult.value = null
  try {
    const result = await codegenTables.import({ dataSourceId: dataSourceId.value || null, tableNames: selectedTables.value })
    importResult.value = result
    emit('imported')
    if (result.failed.length === 0) {
      toast.success(t('codegeneration.code_gen.import.import_batch_success', { count: result.succeeded.length }))
      emit('update:show', false)
    }
    else {
      // 有失败：留着弹窗列出原因，成功的已刷新到列表
      toast.warning(t('codegeneration.code_gen.import.import_batch_partial', { ok: result.succeeded.length, fail: result.failed.length }))
    }
  }
  catch (error) {
    toast.danger((error as Error).message || t('codegeneration.code_gen.import.import_failed'))
  }
  finally {
    submitLoading.value = false
  }
}
</script>

<template>
  <XEditModal
    :show="show"
    :title="t('codegeneration.code_gen.import.title')"
    :loading="submitLoading"
    :save-text="t('codegeneration.code_gen.import.action_import')"
    :form-id="editFormId"
    @update:show="emit('update:show', $event)"
  >
    <XhFormRoot :id="editFormId" class="xh-edit-form-grid" novalidate @submit="handleImport">
      <!-- 数据源与关键字是筛选条件不是提交字段，但排进同一张网格、各带标签 -->
      <XhFieldRoot>
        <XhFieldLabel>{{ t('codegeneration.code_gen.import.form_data_source') }}</XhFieldLabel>
        <XhFieldControl>
          <XSelect
            v-model:value="dataSourceId"
            name="dataSourceId"
            :options="dataSourceOptions"
            :placeholder="t('codegeneration.code_gen.import.data_source_placeholder')"
            @update:value="onDataSourceChange"
          />
        </XhFieldControl>
      </XhFieldRoot>
      <XhFieldRoot>
        <XhFieldLabel>{{ t('codegeneration.code_gen.import.form_keyword') }}</XhFieldLabel>
        <!-- 查询钮贴在关键字输入框末端；字段的接线交给输入框（关掉 asChild，label 的 for 才落在输入框上） -->
        <XhFieldControl v-slot="wiring" :as-child="false">
          <XhInputGroupRoot class="import-keyword-group">
            <XInput
              v-bind="wiring"
              v-model:value="queryKeyword"
              name="keyword"
              clearable
              :placeholder="t('codegeneration.code_gen.import.keyword_placeholder')"
              @enter="loadTables"
              @keydown.enter="blockImplicitSubmit"
            />
            <XhButton variant="subtle" size="sm" :loading="tableLoading" tone="brand" @click="loadTables">
              <XhButtonIndicator />
              <XhButtonPrefix><Icon icon="lucide:search" /></XhButtonPrefix>
              <XhButtonLabel>{{ t('common.actions.search') }}</XhButtonLabel>
            </XhButton>
          </XhInputGroupRoot>
        </XhFieldControl>
      </XhFieldRoot>
      <XhFieldRoot :invalid="fieldErrors.invalid('tableNames')" class="xh-span-2" required>
        <XhFieldLabel>{{ t('codegeneration.code_gen.import.form_select_tables', { count: selectedCount }) }}</XhFieldLabel>
        <XhFieldControl>
          <XSelect
            v-model:value="selectedTables"
            name="tableNames"
            clearable
            multiple
            :max-tag-count="6"
            :options="tableOptions"
            :placeholder="t('codegeneration.code_gen.import.select_tables_placeholder')"
          />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('tableNames') }}</XhFieldErrorText>
      </XhFieldRoot>
    </XhFormRoot>

    <div v-if="importResult && importResult.failed.length > 0" class="import-result">
      <div class="import-result__title">
        {{ t('codegeneration.code_gen.import.result_failed_title') }}
      </div>
      <div v-for="item in importResult.failed" :key="item.tableName" class="import-result__row">
        <XhTagRoot variant="subtle" size="sm" tone="danger">
          <XhTagLabel>{{ item.tableName }}</XhTagLabel>
        </XhTagRoot>
        <span class="import-result__reason">{{ item.message }}</span>
      </div>
    </div>
  </XEditModal>
</template>

<style scoped>
/* 输入组铺满字段格；输入框占满余下的宽、钮不缩 */
.import-keyword-group {
  inline-size: 100%;
}

.import-keyword-group > :first-child {
  flex: 1 1 auto;
  min-inline-size: 0;
}

.import-keyword-group > :last-child {
  flex: none;
}

.import-result {
  margin-top: var(--xh-space-3);
  padding-top: var(--xh-space-2);
  border-top: var(--xh-stroke-thin) solid var(--xh-border-subtle);
}

.import-result__title {
  margin-bottom: var(--xh-space-1);
  font-size: var(--xh-font-size-xs);
  font-weight: var(--xh-font-weight-semibold);
  color: var(--xh-fg-muted);
}

.import-result__row {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  padding: var(--xh-space-1) 0;
}

.import-result__reason {
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-muted);
}
</style>
