<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ReportDetail, ReportFormModel } from './models'
import type { ReportDatasetInfo } from '~/reporting'
import {
  XhFieldControl,
  XhFieldErrorText,
  XhFieldLabel,
  XhFieldRoot,
  XhFormFieldGroup,
  XhFormRoot,
  XhSwitch,
} from '@xihan-ui/vue'
import { computed, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XFieldLabel, XInput, XNumberInput, XSelect } from '~/components'
import { toast, useDictOptions } from '~/composables'
import { ReportBodyType, reports } from '~/contracts'
import { createReportDocument, loadReportDatasets } from '~/reporting'
import { REFRESH_SECONDS_MAX, REFRESH_SECONDS_MIN, REPORT_CATEGORY_DICT } from './models'
import {
  createDefaultReportForm,
  isReportFormComplete,
  toReportCreateInput,
  toReportForm,
  toReportUpdateInput,
} from './report-form'

/**
 * 报表的新增、编辑弹窗：只改元数据（名称、编码、分类、刷新间隔、状态、开放给租户、排序、备注），定义在设计器里改
 *
 * 新增时按选的主体种类与数据集建一份起点定义；编辑时沿用详情里的草稿与并发戳
 */
defineOptions({ name: 'ReportMetadataModal' })

const props = defineProps<{
  /** 编辑的报表详情；null 是新增 */
  detail: ReportDetail | null
  globalMode: boolean
  show: boolean
}>()

const emit = defineEmits<{
  'saved': [detail: ReportDetail, created: boolean]
  'update:show': [value: boolean]
}>()

const { t } = useI18n()
const form = ref<ReportFormModel>(createDefaultReportForm())
/** 每次打开加一，表单随之重建 */
const formKey = ref(0)
const saving = ref(false)
const datasets = shallowRef<readonly ReportDatasetInfo[]>([])
const datasetsLoading = ref(false)
const categories = useDictOptions(REPORT_CATEGORY_DICT)
const creating = computed(() => !props.detail)
const complete = computed(() => isReportFormComplete(form.value, creating.value))
const title = computed(() => props.detail
  ? t('reporting.reports.edit_title', { code: props.detail.reportCode })
  : t('reporting.reports.add_title'))

/** 停用的分类不能再选，已归此类的报表照旧显示 */
const categoryOptions = computed(() => categories.value
  .filter(option => !option.disabled || option.value === form.value.categoryCode)
  .map(option => ({ label: option.label, value: option.value, disabled: option.disabled })))
const bodyTypeOptions = computed(() => ReportBodyType.map(value => ({
  label: t(`reporting.body_types.${value.toLowerCase()}`),
  value,
})))
/** 全局报表只能用两侧都有的数据集才能开放给租户，这里列出调用方这一侧能用的全部，保存时后端再核对 */
const datasetOptions = computed(() => datasets.value.map(dataset => ({ label: `${dataset.name} · ${dataset.code}`, value: dataset.code })))

watch(() => props.show, (show) => {
  if (show)
    reset()
})

/** 每次打开按详情重填一份表单，取消不留痕；新增时取数据集目录 */
function reset(): void {
  form.value = props.detail
    ? toReportForm(props.detail)
    : createDefaultReportForm()
  formKey.value += 1
  if (!props.detail)
    void loadDatasets()
}

/** 取数据集目录，失败只提示 */
async function loadDatasets(): Promise<void> {
  datasetsLoading.value = true
  try {
    datasets.value = await loadReportDatasets()
  }
  catch (error) {
    toast.danger((error as Error).message || t('reporting.reports.datasets_load_failed'))
  }
  finally {
    datasetsLoading.value = false
  }
}

/** 保存进行中不许关；取消、关闭钮与 Esc 都走这里 */
function updateShow(value: boolean): void {
  if (!value && saving.value)
    return
  emit('update:show', value)
}

/** 新增按主体种类与数据集建起点定义，编辑沿用详情里的草稿与并发戳；接口成功才关弹窗 */
async function save(): Promise<void> {
  if (saving.value || !complete.value)
    return
  const context = { globalMode: props.globalMode }
  saving.value = true
  try {
    let saved: ReportDetail
    // 编辑只改元数据，草稿原样带回；新增按主体种类建起点，选了数据集的带上它的字段与参数
    if (props.detail) {
      saved = await reports.update(toReportUpdateInput(props.detail, form.value, props.detail.draftJson, context))
    }
    else {
      const document = createReportDocument({
        id: form.value.reportCode.trim(),
        title: form.value.reportName.trim(),
        bodyType: form.value.bodyType,
        dataset: datasets.value.find(dataset => dataset.code === form.value.datasetCode),
      })
      saved = await reports.create(toReportCreateInput(form.value, JSON.stringify(document), context))
    }
    toast.success(t('reporting.reports.save_success'))
    // 先关弹窗再通知：新建的接着打开设计器，两个弹窗不叠着
    emit('update:show', false)
    emit('saved', saved, creating.value)
  }
  catch (error) {
    // 失败时弹窗不关，填好的内容还在，改完可以再提交
    toast.danger((error as Error).message || t('reporting.reports.save_failed'))
  }
  finally {
    saving.value = false
  }
}
</script>

<template>
  <XEditModal
    :show="show"
    :title="title"
    :loading="saving"
    :save-disabled="!complete"
    @update:show="updateShow"
    @save="save"
  >
    <XhFormRoot :key="formKey" v-model:values="(form as unknown as Record<string, unknown>)" novalidate validate-on="blur">
      <XhFormFieldGroup name="reportName">
        <XhFieldRoot required>
          <XhFieldLabel>{{ t('reporting.reports.report_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="form.reportName"
              :max-length="100"
              :placeholder="t('reporting.reports.report_name_placeholder')"
            />
          </XhFieldControl>
          <XhFieldErrorText />
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormFieldGroup name="reportCode">
        <XhFieldRoot required>
          <XFieldLabel :help="creating ? t('reporting.reports.report_code_help') : t('reporting.reports.report_code_immutable')">
            {{ t('reporting.reports.report_code') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="form.reportCode"
              :disabled="!creating"
              :max-length="100"
              :placeholder="t('reporting.reports.report_code_placeholder')"
            />
          </XhFieldControl>
          <XhFieldErrorText />
        </XhFieldRoot>
      </XhFormFieldGroup>

      <!-- 主体种类与数据集只在新建时定：之后在设计器里换主体、加减数据集 -->
      <template v-if="creating">
        <XhFormFieldGroup name="bodyType">
          <XhFieldRoot required>
            <XFieldLabel :help="t('reporting.reports.body_type_help')">
              {{ t('reporting.reports.body_type') }}
            </XFieldLabel>
            <XhFieldControl>
              <XSelect v-model:value="form.bodyType" :options="bodyTypeOptions" />
            </XhFieldControl>
          </XhFieldRoot>
        </XhFormFieldGroup>

        <XhFormFieldGroup name="datasetCode">
          <XhFieldRoot :required="form.bodyType !== 'Dashboard'">
            <XFieldLabel :help="t('reporting.reports.dataset_help')">
              {{ t('reporting.reports.dataset') }}
            </XFieldLabel>
            <XhFieldControl>
              <XSelect
                v-model:value="form.datasetCode"
                :options="datasetOptions"
                :loading="datasetsLoading"
                clearable
                :placeholder="t('reporting.reports.dataset_placeholder')"
              />
            </XhFieldControl>
          </XhFieldRoot>
        </XhFormFieldGroup>
      </template>

      <XhFormFieldGroup name="categoryCode">
        <XhFieldRoot>
          <XFieldLabel :help="t('reporting.reports.category_help')">
            {{ t('reporting.reports.category') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect
              v-model:value="form.categoryCode"
              :options="categoryOptions"
              clearable
              :placeholder="t('reporting.reports.category_placeholder')"
            />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormFieldGroup name="refreshSeconds">
        <XhFieldRoot>
          <XFieldLabel :help="t('reporting.reports.refresh_seconds_help', { min: REFRESH_SECONDS_MIN, max: REFRESH_SECONDS_MAX })">
            {{ t('reporting.reports.refresh_seconds') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput
              v-model:value="form.refreshSeconds"
              :min="REFRESH_SECONDS_MIN"
              :max="REFRESH_SECONDS_MAX"
              :precision="0"
              :placeholder="t('reporting.reports.refresh_seconds_placeholder')"
              class="w-full"
            />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <!-- 状态只在新建时定；已有报表在列表页启停 -->
      <XhFormFieldGroup v-if="creating" name="status">
        <XhFieldRoot>
          <XFieldLabel :help="t('reporting.reports.initial_status_help')">
            {{ t('reporting.reports.initial_status') }}
          </XFieldLabel>
          <XhFieldControl>
            <XhSwitch
              :checked="form.status === 'Active'"
              @update:checked="form.status = $event ? 'Active' : 'Disabled'"
            />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormFieldGroup v-if="globalMode" name="allowTenantUse">
        <XhFieldRoot>
          <XFieldLabel :help="t('reporting.reports.allow_tenant_use_help')">
            {{ t('reporting.reports.allow_tenant_use') }}
          </XFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.allowTenantUse" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormFieldGroup name="order">
        <XhFieldRoot>
          <XhFieldLabel>{{ t('reporting.reports.order') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.order" :min="0" :precision="0" class="w-full" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormFieldGroup name="remark">
        <XhFieldRoot>
          <XhFieldLabel>{{ t('reporting.reports.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="form.remark"
              type="textarea"
              :max-length="500"
              :placeholder="t('reporting.reports.remark_placeholder')"
              :autosize="{ minRows: 3, maxRows: 6 }"
            />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>
    </XhFormRoot>
  </XEditModal>
</template>
