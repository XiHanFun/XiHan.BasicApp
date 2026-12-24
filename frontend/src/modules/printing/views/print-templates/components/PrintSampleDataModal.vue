<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { PrintSampleFormField, PrintSampleFormSchema } from '~/printing'
import type { PrintDocument } from '~/printing/designer'
import { createReusableTemplate } from '@vueuse/core'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot, XhButton, XhButtonIndicator, XhButtonLabel, XhButtonPrefix, XhDialogBody, XhDialogCloseTrigger, XhDialogContent, XhDialogFooter, XhDialogHeader, XhDialogRoot, XhDialogTitle, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhFieldControl, XhFieldLabel, XhFieldRoot, XhFieldsetLegend, XhFieldsetRoot, XhFlex, XhFormRoot, XhSpinner, XhTabsContent, XhTabsIndicator, XhTabsList, XhTabsRoot, XhTabsTrigger, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, onBeforeUnmount, ref, shallowRef, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'
import {
  clonePrintSampleRecord,
  createBlankPrintSampleRecord,
  createPrintSamplePayload,
  ensureRemotePrintDataSourcesLoaded,
  extractPrintSampleFormSchema,
  getPrintDataSource,
  getPrintSampleValue,
  normalizePrintSampleData,
  setPrintSampleValue,
} from '~/printing'
import TableEditor from './PrintSampleTableEditor.vue'
import ValueEditor from './PrintSampleValueEditor.vue'

/**
 * 模拟打印数据弹窗：按当前模板实际绑定的字段生成表单，填写单条或多条样例后预览
 *
 * 由打印模板列表与编辑器打开；样例只在内存里，交给预览的是去掉记录标识的纯打印数据，关闭即清空
 * 初值取所绑数据源的样例工厂，自由模板是一条按字段生成的空白记录
 */
defineOptions({ name: 'PrintSampleDataModal' })

const props = defineProps<{
  dataSourceCode: null | string
  show: boolean
  submitting: boolean
  /** 样例表单按它引用的字段生成；还没拿到模板时为 null */
  template: null | PrintDocument
  templateCode?: string
  templateName?: string
}>()

const emit = defineEmits<{
  'preview': [data: Record<string, unknown> | Record<string, unknown>[]]
  'update:show': [value: boolean]
}>()

interface EditableRecord {
  /** 仅用于页签稳定渲染，不写入打印数据 */
  id: string
  data: Record<string, unknown>
}

const { t } = useI18n()
const loading = ref(false)
const loadError = ref('')
const schema = ref<PrintSampleFormSchema>({ fields: [], warnings: [] })
const records = shallowRef<EditableRecord[]>([])
const isCollection = ref(false)
const activeRecordId = ref('')
const dataSourceName = ref('')
/** 装载的序号：关掉弹窗或重新装载后，之前那一次的结果不再生效 */
let initializationVersion = 0
const recordsHeadingId = useId()
/**
 * 字段表单只写一份：多条记录时摆进当前记录的标签面板（只有标签带没有面板，触发器的 aria-controls 会落空），
 * 单条记录时直接摆
 */
const [DefineRecordFields, ReuseRecordFields] = createReusableTemplate()

const currentRecord = computed(() => records.value.find(record => record.id === activeRecordId.value)
  ?? records.value[0]
  ?? null)
const canPreview = computed(() => !loading.value
  && !loadError.value
  && records.value.length > 0)

// 每次打开按当前模板重新生成表单，关闭即清空
watch(
  () => props.show,
  (show) => {
    if (show)
      void initialize()
    else
      clearSession()
  },
)

// 卸载时让还在路上的那次装载作废，并清空填过的内容
onBeforeUnmount(() => {
  initializationVersion += 1
  clearSession()
})

/**
 * 初始化样例字段结构，字段取模板引用的那些
 * 绑定数据源时样例用它的工厂，自由模板是一条按字段生成的空白记录
 * 异常都转成弹窗内错误，不向事件循环泄漏
 */
async function initialize(): Promise<void> {
  const requestVersion = ++initializationVersion
  loading.value = true
  loadError.value = ''
  try {
    // 字段结构与样例工厂读取数据源注册表，先确保后端目录已加载
    await ensureRemotePrintDataSourcesLoaded()
    if (!props.template)
      throw new Error(t('printing.print_templates.sample_template_missing'))
    const nextSchema = extractPrintSampleFormSchema(props.template, props.dataSourceCode)
    const source = getPrintDataSource(props.dataSourceCode)
    const sample = source
      ? await source.createSampleData()
      : createBlankPrintSampleRecord(nextSchema.fields)
    const dataSet = normalizePrintSampleData(sample)
    // 等样例时弹窗关了或又重新装载过：这份已经过期，丢掉
    if (requestVersion !== initializationVersion || !props.show)
      return

    dataSourceName.value = source?.name ?? t('printing.print_templates.free_template')
    schema.value = nextSchema
    isCollection.value = dataSet.isCollection
    setRecords(dataSet.records)
  }
  catch (error) {
    if (requestVersion === initializationVersion)
      loadError.value = (error as Error).message || t('printing.print_templates.sample_load_failed')
  }
  finally {
    if (requestVersion === initializationVersion)
      loading.value = false
  }
}

/**
 * 重新执行样例工厂，恢复当前数据源最新默认数据
 * @returns 重置完成信号
 */
async function resetDefaultSample(): Promise<void> {
  if (loading.value || props.submitting)
    return
  await initialize()
}

/**
 * 更新当前记录的普通字段或整个明细表
 * @param field 模板表单字段
 * @param value 新值
 * @returns 无返回值
 */
function updateField(field: PrintSampleFormField, value: unknown): void {
  const current = currentRecord.value
  if (!current)
    return
  // 在副本上改，再整条换掉：记录列表是浅响应，原地改页面不会更新
  const nextData = clonePrintSampleRecord(current.data)
  setPrintSampleValue(nextData, field.key, value)
  records.value = records.value.map(record => record.id === current.id
    ? { ...record, data: nextData }
    : record)
}

/** 新增一条按当前模板字段初始化的空白顶层记录 */
function addRecord(): void {
  const record = {
    id: crypto.randomUUID(),
    data: createBlankPrintSampleRecord(schema.value.fields),
  }
  records.value = [...records.value, record]
  activeRecordId.value = record.id
}

/** 复制当前记录及其嵌套明细，确保新记录不存在共享引用 */
function duplicateRecord(): void {
  const current = currentRecord.value
  if (!current)
    return
  const currentIndex = records.value.findIndex(record => record.id === current.id)
  const duplicate = {
    id: crypto.randomUUID(),
    data: clonePrintSampleRecord(current.data),
  }
  // 副本插在原记录后面，并切到它
  records.value = [
    ...records.value.slice(0, currentIndex + 1),
    duplicate,
    ...records.value.slice(currentIndex + 1),
  ]
  activeRecordId.value = duplicate.id
}

/** 删除当前记录；顶层数组至少保留一条，避免提交空载荷 */
function deleteRecord(): void {
  if (records.value.length <= 1)
    return
  const currentIndex = records.value.findIndex(record => record.id === activeRecordId.value)
  const nextRecords = records.value.filter(record => record.id !== activeRecordId.value)
  records.value = nextRecords
  // 切到顶上来的下一条；删的是最后一条就切到前一条
  activeRecordId.value = nextRecords[Math.min(Math.max(currentIndex, 0), nextRecords.length - 1)]!.id
}

/**
 * 提交不含组件 UUID 的模拟数据；真正预览由所属入口负责并使用 loading 锁
 * @returns 无返回值
 */
function submitPreview(): void {
  if (!canPreview.value || props.submitting)
    return
  // 样例本来是多条的交数组，单条的交对象
  const payload = createPrintSamplePayload(records.value.map(record => record.data), isCollection.value)
  emit('preview', payload)
}

/** 拒绝在提交期间关闭，避免预览结果与用户看到的表单状态错位 */
function requestVisible(value: boolean): void {
  if (!value && !props.submitting)
    emit('update:show', false)
}

/** 用独立数据和 UUID 替换全部记录 */
function setRecords(values: readonly Record<string, unknown>[]): void {
  records.value = values.map(data => ({
    id: crypto.randomUUID(),
    data: clonePrintSampleRecord(data),
  }))
  activeRecordId.value = records.value[0]?.id ?? ''
}

/** 清理所有模拟数据引用，确保关闭后不会在页面状态中保留打印内容 */
function clearSession(): void {
  // 还在路上的装载作废，回来时不会再填进已关的弹窗
  initializationVersion += 1
  loading.value = false
  loadError.value = ''
  schema.value = { fields: [], warnings: [] }
  records.value = []
  isCollection.value = false
  activeRecordId.value = ''
  dataSourceName.value = ''
}
</script>

<template>
  <XhDialogRoot
    :open="show"
    :close-on-interact-outside="false"
    @update:open="requestVisible"
  >
    <XhDialogContent class="print-sample-data-modal max-w-6xl">
      <XhDialogHeader>
        <XhDialogTitle>{{ t('printing.print_templates.sample_data_title') }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger />
      <XhDialogBody class="xh-overlay-body">
        <XhFlex align="center" gap="sm" class="sample-data-tags">
          <XhTagRoot variant="subtle" size="sm" tone="info">
            <XhTagLabel>
              {{ dataSourceName || dataSourceCode || t('printing.print_templates.free_template') }}
            </XhTagLabel>
          </XhTagRoot>
          <XhTagRoot v-if="templateCode" variant="subtle" size="sm">
            <XhTagLabel>
              {{ templateCode }}
            </XhTagLabel>
          </XhTagRoot>
        </XhFlex>

        <div class="xh-loading-stage" :class="{ 'is-loading': loading }">
          <div class="xh-loading-stage__veil">
            <XhSpinner />
          </div>
          <div class="sample-data-body">
            <XhAlertRoot v-if="loadError" tone="danger">
              <XhAlertIndicator>
                <Icon icon="lucide:circle-alert" width="16" height="16" />
              </XhAlertIndicator>
              <XhAlertContent>
                <XhAlertDescription>
                  {{ loadError }}
                </XhAlertDescription>
              </XhAlertContent>
            </XhAlertRoot>

            <template v-else>
              <div class="sample-data-intro">
                <div>
                  <strong>{{ templateName || templateCode || t('printing.print_templates.sample_current_template') }}</strong>
                  <p>{{ t('printing.print_templates.sample_memory_only') }}</p>
                </div>
                <XhButton
                  variant="subtle"
                  :disabled="submitting"
                  :loading="loading"
                  @click="resetDefaultSample"
                >
                  <XhButtonIndicator />
                  <XhButtonPrefix><Icon icon="tabler:restore" /></XhButtonPrefix>
                  <XhButtonLabel>{{ t('printing.print_templates.sample_reset_default') }}</XhButtonLabel>
                </XhButton>
              </div>

              <DefineRecordFields>
                <XhEmptyStateRoot
                  v-if="schema.fields.length === 0"
                  size="sm"
                  class="sample-fields-empty"
                >
                  <XhEmptyStateIndicator>
                    <Icon icon="lucide:inbox" width="28" height="28" />
                  </XhEmptyStateIndicator>
                  <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
                  <XhEmptyStateDescription>{{ t('printing.print_templates.sample_no_bound_fields') }}</XhEmptyStateDescription>
                </XhEmptyStateRoot>
                <XhFormRoot
                  v-else-if="currentRecord"
                  validate-on="blur"
                  class="sample-fields-grid"
                >
                  <template v-for="field in schema.fields" :key="field.key">
                    <!-- 明细表是一组单元格控件，不是一个控件：字段接线落在表格外壳上 label 的 for 接不住，
                         改用字段集，组名由 legend 给，单元格各自按列名起名 -->
                    <XhFieldsetRoot v-if="field.kind === 'table'" class="sample-field--table">
                      <XhFieldsetLegend>{{ field.label }}</XhFieldsetLegend>
                      <TableEditor
                        :field="field"
                        :value="getPrintSampleValue(currentRecord.data, field.key)"
                        class="w-full"
                        @update:value="updateField(field, $event)"
                      />
                    </XhFieldsetRoot>
                    <XhFieldRoot v-else>
                      <XhFieldLabel>{{ field.label }}</XhFieldLabel>
                      <XhFieldControl>
                        <ValueEditor
                          :field="field"
                          :value="getPrintSampleValue(currentRecord.data, field.key)"
                          class="w-full"
                          @update:value="updateField(field, $event)"
                        />
                      </XhFieldControl>
                    </XhFieldRoot>
                  </template>
                </XhFormRoot>
              </DefineRecordFields>

              <XhTabsRoot
                v-if="isCollection"
                v-model:value="activeRecordId"
                variant="card"
                size="sm"
                class="sample-record-tabs"
              >
                <section class="sample-records">
                  <div class="sample-records-heading">
                    <span :id="recordsHeadingId">{{ t('printing.print_templates.sample_records', { count: records.length }) }}</span>
                    <XhFlex gap="sm">
                      <XhButton size="sm" variant="subtle" @click="addRecord">
                        <span><Icon icon="tabler:plus" /></span>
                        {{ t('printing.print_templates.sample_add_record') }}
                      </XhButton>
                      <XhButton size="sm" variant="subtle" @click="duplicateRecord">
                        <span><Icon icon="tabler:copy" /></span>
                        {{ t('printing.print_templates.sample_duplicate_record') }}
                      </XhButton>
                      <XhButton size="sm" variant="subtle" tone="danger" :disabled="records.length <= 1" @click="deleteRecord">
                        <span><Icon icon="tabler:trash" /></span>
                        {{ t('printing.print_templates.sample_delete_record') }}
                      </XhButton>
                    </XhFlex>
                  </div>
                  <XhTabsList :aria-labelledby="recordsHeadingId">
                    <XhTabsTrigger
                      v-for="(record, index) in records"
                      :key="record.id"
                      :value="record.id"
                    >
                      {{ t('printing.print_templates.sample_record_index', { index: index + 1 }) }}
                    </XhTabsTrigger>
                    <XhTabsIndicator />
                  </XhTabsList>
                </section>
                <!-- 面板只摆当前这一份：各条记录共用同一张表单，值跟着选中走 -->
                <XhTabsContent :value="activeRecordId" class="sample-record-panel">
                  <ReuseRecordFields />
                </XhTabsContent>
              </XhTabsRoot>
              <ReuseRecordFields v-else />
            </template>
          </div>
        </div>
      </XhDialogBody>
      <XhDialogFooter>
        <XhFlex class="flex-1" justify="between" align="center">
          <span class="sample-data-footer-tip">
            {{ t('printing.print_templates.sample_fields_count', { count: schema.fields.length }) }}
          </span>
          <!-- 与新增、编辑弹窗同一组：小号，取消描边、主操作实心 -->
          <XhFlex gap="sm">
            <XhButton size="sm" variant="outline" :disabled="submitting" @click="requestVisible(false)">
              {{ t('common.actions.cancel') }}
            </XhButton>
            <XhButton
              size="sm"
              variant="solid"
              data-testid="print-sample-preview-submit"
              tone="brand"
              :loading="submitting"
              :disabled="!canPreview"
              @click="submitPreview"
            >
              <XhButtonIndicator />
              <XhButtonPrefix><Icon icon="tabler:eye" /></XhButtonPrefix>
              <XhButtonLabel>{{ t('printing.print_templates.sample_open_preview') }}</XhButtonLabel>
            </XhButton>
          </XhFlex>
        </XhFlex>
      </XhDialogFooter>
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style>
.sample-data-body {
  display: flex;
  min-height: 220px;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.sample-data-intro,
.sample-records-heading {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--xh-space-4);
}

.sample-data-intro p {
  margin: 4px 0 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-xs);
}

.sample-records {
  padding: var(--xh-space-3) var(--xh-space-3) 0;
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-control);
}

.sample-records-heading {
  margin-bottom: 10px;
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-xs);
}

/* 标签页根只为把标签带与面板接上线，不另起一层盒：记录区与面板仍按正文的列间距排 */
.sample-record-tabs {
  display: contents;
}

.sample-record-panel {
  --xh-tabs-content-py: 0;
}

.sample-fields-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0 var(--xh-space-4);
}

.sample-field--table {
  grid-column: 1 / -1;
}

.sample-fields-empty {
  min-height: 220px;
}

.sample-data-footer-tip {
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-xs);
}

@media (max-width: 720px) {
  .sample-fields-grid {
    grid-template-columns: 1fr;
  }

  .sample-field--table {
    grid-column: auto;
  }

  .sample-data-intro,
  .sample-records-heading {
    align-items: flex-start;
    flex-direction: column;
  }
}
</style>
