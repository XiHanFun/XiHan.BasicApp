<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { RuleRow } from '../use-numbering-rules'
import type { XDataTableColumn } from '~/components'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhCardContent, XhCardRoot, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDialogBody, XhDialogCloseTrigger, XhDialogContent, XhDialogHeader, XhDialogRoot, XhDialogTitle, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFlex, XhFormRoot } from '@xihan-ui/vue'
import { computed, onUnmounted, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, XDataTable, XInput, XNumberInput, XSegmented } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { PREVIEW_MAX_COUNT, previewProblems, useNumberingPreview } from '../use-numbering-rules'

/**
 * 编号预览弹窗：编号规则列表的行操作打开，按已保存的规则格式试出单个或连续一批编号
 *
 * 预览不消耗流水；批量一次 1～50 个，另列出周期、日期段与示例流水区间
 */
defineOptions({ name: 'NumberingPreviewModal' })

const props = defineProps<{
  /** 是否显示预览面板 */
  show: boolean
  /** 当前待预览规则；关闭面板时允许为空 */
  rule: null | RuleRow
}>()

const emit = defineEmits<{
  'update:show': [value: boolean]
}>()

const { t } = useI18n()
const preview = useNumberingPreview()
const formId = useId()
/** 起始流水与批量个数的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => previewProblems(t, {
    mode: preview.mode.value,
    startValue: preview.startValue.value,
    count: preview.count.value,
  }),
  root: formId,
})

interface PreviewTableRow {
  sequence: number
  number: string
}

const title = computed(() => t('settings.numbering_rules.preview_title', { code: props.rule?.code ?? '' }))
const modeOptions = computed(() => [
  {
    value: 'single' as const,
    label: t('settings.numbering_rules.preview_single'),
  },
  {
    value: 'batch' as const,
    label: t('settings.numbering_rules.preview_batch'),
  },
])
const columns = computed<XDataTableColumn<PreviewTableRow>[]>(() => [
  {
    key: 'sequence',
    title: t('settings.numbering_rules.preview_sequence'),
    width: 90,
    align: 'center',
  },
  {
    key: 'number',
    title: t('settings.numbering_rules.preview_number'),
    minWidth: 260,
    align: 'center',
    ellipsis: true,
  },
])

// 弹窗打开或换了规则：预览条件回到缺省，收起上次报出的字段错误
watch(
  () => [props.show, props.rule?.id] as const,
  ([show]) => {
    if (show) {
      preview.load(props.rule)
      fieldErrors.clear()
    }
  },
)

onUnmounted(() => {
  // 请求封装未暴露 AbortSignal；作废版本可阻止组件卸载后的旧响应回写状态
  preview.dispose()
})

/** 按当前条件试出编号 */
async function executePreview(): Promise<void> {
  // 起始流水或个数不合法，错误已显示在字段下方，不发请求
  if (!fieldErrors.check())
    return
  try {
    await preview.execute()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}
</script>

<template>
  <XhDialogRoot
    :open="show"
    @update:open="(open: boolean) => emit('update:show', open)"
  >
    <XhDialogContent class="max-w-6xl">
      <XhDialogHeader>
        <XhDialogTitle>{{ title }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger />
      <XhDialogBody class="xh-overlay-body">
        <div class="grid min-h-137 grid-cols-1 gap-4 lg:grid-cols-[340px_minmax(0,1fr)]">
          <XhCardRoot variant="ghost">
            <XhCardContent>
              <XhFlex orientation="vertical" gap="lg">
                <XhDescriptionsRoot v-if="rule" :columns="1" variant="outline" size="sm">
                  <XhDescriptionsItem>
                    <XhDescriptionsLabel>{{ t('settings.numbering_rules.fields.code') }}</XhDescriptionsLabel>
                    <XhDescriptionsValue>{{ rule.code }}</XhDescriptionsValue>
                  </XhDescriptionsItem>
                  <XhDescriptionsItem>
                    <XhDescriptionsLabel>{{ t('settings.numbering_rules.fields.template') }}</XhDescriptionsLabel>
                    <XhDescriptionsValue>{{ rule.template }}</XhDescriptionsValue>
                  </XhDescriptionsItem>
                  <XhDescriptionsItem>
                    <XhDescriptionsLabel>{{ t('settings.numbering_rules.fields.time_zone') }}</XhDescriptionsLabel>
                    <XhDescriptionsValue>{{ rule.timeZoneId }}</XhDescriptionsValue>
                  </XhDescriptionsItem>
                </XhDescriptionsRoot>

                <XhFormRoot :id="formId" @submit="executePreview">
                  <XhFieldRoot>
                    <XhFieldLabel>{{ t('settings.numbering_rules.preview_mode') }}</XhFieldLabel>
                    <XhFieldControl>
                      <XSegmented v-model:value="preview.mode.value" :options="modeOptions" />
                    </XhFieldControl>
                  </XhFieldRoot>
                  <XhFieldRoot :invalid="fieldErrors.invalid('startValue')" @focusout="fieldErrors.reveal('startValue')">
                    <XhFieldLabel>{{ t('settings.numbering_rules.preview_start_value') }}</XhFieldLabel>
                    <XhFieldControl>
                      <XInput v-model:value="preview.startValue.value" name="startValue" :max-length="18" inputmode="numeric" autocomplete="off" />
                    </XhFieldControl>
                    <XhFieldErrorText>{{ fieldErrors.error('startValue') }}</XhFieldErrorText>
                  </XhFieldRoot>
                  <XhFieldRoot v-if="preview.mode.value === 'batch'" :invalid="fieldErrors.invalid('count')">
                    <XhFieldLabel>{{ t('settings.numbering_rules.preview_count') }}</XhFieldLabel>
                    <XhFieldControl>
                      <XNumberInput v-model:value="preview.count.value" name="count" class="w-full" :min="1" :max="PREVIEW_MAX_COUNT" :precision="0" />
                    </XhFieldControl>
                    <XhFieldErrorText>{{ fieldErrors.error('count') }}</XhFieldErrorText>
                  </XhFieldRoot>
                </XhFormRoot>

                <XhButton full-width variant="solid" tone="brand" :loading="preview.loading.value" :disabled="!rule" @click="executePreview">
                  <XhButtonIndicator />
                  <XhButtonLabel>{{ t('settings.numbering_rules.preview_execute') }}</XhButtonLabel>
                </XhButton>
              </XhFlex>
            </XhCardContent>
          </XhCardRoot>

          <XhCardRoot variant="ghost">
            <XhCardContent>
              <XhFlex v-if="preview.metadata.value" orientation="vertical" gap="lg">
                <XhDescriptionsRoot :columns="3" variant="outline" size="sm">
                  <XhDescriptionsItem>
                    <XhDescriptionsLabel>{{ t('settings.numbering_rules.preview_period') }}</XhDescriptionsLabel>
                    <XhDescriptionsValue>{{ preview.metadata.value.periodKey }}</XhDescriptionsValue>
                  </XhDescriptionsItem>
                  <XhDescriptionsItem>
                    <XhDescriptionsLabel>{{ t('settings.numbering_rules.preview_date_text') }}</XhDescriptionsLabel>
                    <XhDescriptionsValue>{{ preview.metadata.value.dateText || '-' }}</XhDescriptionsValue>
                  </XhDescriptionsItem>
                  <XhDescriptionsItem>
                    <XhDescriptionsLabel>{{ t('settings.numbering_rules.preview_serial_range') }}</XhDescriptionsLabel>
                    <XhDescriptionsValue>{{ preview.metadata.value.startValue }} - {{ preview.metadata.value.endValue }}</XhDescriptionsValue>
                  </XhDescriptionsItem>
                </XhDescriptionsRoot>

                <XDataTable
                  :columns="columns"
                  :data="preview.rows.value"
                  :row-key="(row: PreviewTableRow) => String(row.sequence)"
                />
              </XhFlex>
              <div v-else class="flex min-h-114 items-center justify-center">
                <XhEmptyStateRoot>
                  <XhEmptyStateIndicator>
                    <Icon icon="lucide:inbox" width="28" />
                  </XhEmptyStateIndicator>
                  <XhEmptyStateTitle>{{ t('common.statuses.no_data') }}</XhEmptyStateTitle>
                  <XhEmptyStateDescription>{{ t('settings.numbering_rules.preview_empty') }}</XhEmptyStateDescription>
                </XhEmptyStateRoot>
              </div>
            </XhCardContent>
          </XhCardRoot>
        </div>
      </XhDialogBody>
    </XhDialogContent>
  </XhDialogRoot>
</template>
