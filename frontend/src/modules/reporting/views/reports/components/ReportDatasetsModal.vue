<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ReportDatasetInfo } from '~/reporting'
import { XhFieldControl, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { computed, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XFieldLabel, XSelect } from '~/components'
import { toast } from '~/composables'
import { loadReportDatasets } from '~/reporting'

/**
 * 报表数据集弹窗：从后端登记的目录里勾选报表用到的数据集，确定后在设计器里记为一步撤销
 *
 * 由报表编辑器的菜单栏打开；加入的数据集带上它的参数（补成同名报表参数），移出的数据集还有卡片或视图在用时不移出
 */
defineOptions({ name: 'ReportDatasetsModal' })

const props = defineProps<{
  /** 报表此刻用到的数据集编码 */
  codes: readonly string[]
  show: boolean
}>()

const emit = defineEmits<{
  'apply': [codes: string[]]
  'update:show': [value: boolean]
}>()

const { t } = useI18n()
const selected = ref<string[]>([])
const catalog = shallowRef<readonly ReportDatasetInfo[]>([])
const loading = ref(false)
/** 报表里有、目录里没有（模块关了或调用方没权限）的数据集照样列出，免得一勾选就被移出 */
const options = computed(() => {
  const known = new Set(catalog.value.map(dataset => dataset.code))
  return [
    ...catalog.value.map(dataset => ({ label: `${dataset.name} · ${dataset.code}`, value: dataset.code })),
    ...props.codes.filter(code => !known.has(code)).map(code => ({ label: code, value: code })),
  ]
})

// 每次打开按报表此刻用到的勾上，并重取目录
watch(() => props.show, (show) => {
  if (!show)
    return
  selected.value = [...props.codes]
  void load()
})

/** 重取数据集目录，失败只提示 */
async function load(): Promise<void> {
  loading.value = true
  try {
    catalog.value = await loadReportDatasets(true)
  }
  catch (error) {
    toast.danger((error as Error).message || t('reporting.reports.datasets_load_failed'))
  }
  finally {
    loading.value = false
  }
}

/** 记下勾选；给的不是数组就当一个都没选 */
function onSelected(value: unknown): void {
  selected.value = Array.isArray(value)
    ? value.map(String)
    : []
}
</script>

<template>
  <XEditModal
    :show="show"
    :title="t('reporting.reports.datasets_title')"
    :save-text="t('common.actions.confirm')"
    @update:show="emit('update:show', $event)"
    @save="emit('apply', selected)"
  >
    <XhFormRoot novalidate>
      <XhFieldRoot>
        <XFieldLabel :help="t('reporting.reports.datasets_help')">
          {{ t('reporting.reports.dataset') }}
        </XFieldLabel>
        <XhFieldControl>
          <XSelect
            :value="selected"
            :options="options"
            :loading="loading"
            multiple
            clearable
            :placeholder="t('reporting.reports.dataset_placeholder')"
            @update:value="onSelected"
          />
        </XhFieldControl>
      </XhFieldRoot>
    </XhFormRoot>
  </XEditModal>
</template>
