<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { XDataTableColumn } from '../common/XDataTable.vue'
import type { BatchActionController, BatchFailureRow } from './batch-action'
import {
  XhAlertContent,
  XhAlertDescription,
  XhAlertIndicator,
  XhAlertRoot,
  XhButton,
  XhButtonIndicator,
  XhButtonLabel,
  XhDialogBody,
  XhDialogCloseTrigger,
  XhDialogContent,
  XhDialogDescription,
  XhDialogFooter,
  XhDialogHeader,
  XhDialogRoot,
  XhDialogTitle,
  XhFieldControl,
  XhFieldErrorText,
  XhFieldRoot,
  XhFormRoot,
} from '@xihan-ui/vue'
import { computed, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'
import { dialogWidthStyle } from '../common/dialog-width'
import { FIRST_CONTROL_SELECTOR } from '../common/edit-modal-focus'
import XDataTable from '../common/XDataTable.vue'
import XFieldLabel from '../common/XFieldLabel.vue'
import XInput from '../common/XInput.vue'

/**
 * 批量操作的确认框与结果框
 *
 * 页面放一个，交给它 useBatchAction 的返回值；行按钮与批量条的操作都经 controller.run 打开它。
 * 某个操作另有内容要填（如选负责人）时，页面在 fields 插槽里按 spec.key 画字段，独占一行的加 .xh-span-2
 */
defineOptions({ name: 'XBatchActionDialog' })

const props = defineProps<{
  /** useBatchAction 的返回值 */
  controller: BatchActionController
}>()

const { t } = useI18n()
const formId = useId()

const state = computed(() => props.controller.state)
const spec = computed(() => props.controller.spec.value)
const running = computed(() => state.value.phase === 'running')
const showingResult = computed(() => state.value.phase === 'result')
const title = computed(() => showingResult.value
  ? t('component.batch_action.result_title', { label: spec.value?.title ?? '' })
  : spec.value?.title ?? '')

const columns = computed<XDataTableColumn<BatchFailureRow>[]>(() => [
  {
    key: 'label',
    title: t('component.batch_action.col_item'),
    width: 200,
    ellipsis: true,
  },
  {
    key: 'message',
    title: t('component.batch_action.col_reason'),
    minWidth: 280,
  },
])

/** 按 Esc、点外面或关闭钮：收尾交给 controller，它负责刷新与留下失败的勾选 */
function onOpenChange(open: boolean) {
  if (!open)
    void props.controller.close()
}
</script>

<template>
  <!-- 打开时焦点给第一个输入：落在字段名后面的问号上，提示会跟着弹出来 -->
  <XhDialogRoot
    :open="state.open"
    :initial-focus="FIRST_CONTROL_SELECTOR"
    :close-on-escape="!running"
    :close-on-interact-outside="!running"
    @update:open="onOpenChange"
  >
    <XhDialogContent :style="dialogWidthStyle(showingResult ? 720 : 480)" data-testid="batch-action-dialog">
      <XhDialogHeader>
        <XhDialogTitle>{{ title }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger v-if="!running" />
      <XhDialogBody>
        <!-- 说明、提醒与要填的内容排在一张表单网格里，行距与新增 / 编辑弹窗一致 -->
        <XhFormRoot v-if="!showingResult" :id="formId" class="xh-edit-form-grid" novalidate @submit="controller.confirm()">
          <XhDialogDescription class="xh-span-2 x-batch-action__note">
            {{ controller.confirmText.value }}
          </XhDialogDescription>
          <p v-if="controller.skipped.value > 0" class="xh-span-2 x-batch-action__note text-caption text-fg-muted">
            {{ t('component.batch_action.skipped', { count: controller.skipped.value }) }}
          </p>
          <XhAlertRoot v-if="spec?.notice" class="xh-span-2 x-batch-action__note" tone="warning" variant="subtle">
            <XhAlertIndicator>
              <Icon icon="lucide:triangle-alert" />
            </XhAlertIndicator>
            <XhAlertContent>
              <XhAlertDescription class="whitespace-pre-line">
                {{ spec.notice }}
              </XhAlertDescription>
            </XhAlertContent>
          </XhAlertRoot>
          <slot name="fields" :spec="spec" :targets="controller.targets.value" :disabled="running" />
          <XhFieldRoot v-if="spec?.reason" class="xh-span-2" :invalid="!!controller.reasonError.value" :required="spec.reason.required" @focusout="state.reasonTouched = true">
            <XFieldLabel :help="spec.reason.help">
              {{ spec.reason.label }}
            </XFieldLabel>
            <XhFieldControl>
              <XInput
                v-model:value="state.reasonText"
                name="reason"
                type="textarea"
                :rows="3"
                :max-length="spec.reason.maxLength ?? 500"
                :disabled="running"
              />
            </XhFieldControl>
            <XhFieldErrorText>{{ controller.reasonError.value }}</XhFieldErrorText>
          </XhFieldRoot>
        </XhFormRoot>
        <div v-else class="x-batch-action__result">
          <XhAlertRoot tone="warning" variant="subtle">
            <XhAlertIndicator>
              <Icon icon="lucide:circle-alert" />
            </XhAlertIndicator>
            <XhAlertContent>
              <XhAlertDescription>
                {{ t('component.batch_action.result_summary', { succeeded: state.succeeded, failed: state.failures.length }) }}
              </XhAlertDescription>
            </XhAlertContent>
          </XhAlertRoot>
          <XDataTable
            :columns="columns"
            :data="state.failures"
            row-key="id"
            sticky-header
            max-height="var(--xh-viewport-h-md)"
          />
          <p class="m-0 text-caption text-fg-muted">
            {{ t('component.batch_action.result_hint') }}
          </p>
        </div>
      </XhDialogBody>
      <XhDialogFooter>
        <template v-if="!showingResult">
          <XhButton size="sm" variant="outline" :disabled="running" @click="controller.close()">
            {{ t('common.actions.cancel') }}
          </XhButton>
          <XhButton
            size="sm"
            variant="solid"
            :tone="spec?.tone"
            type="submit"
            :form="formId"
            :loading="running"
            data-testid="batch-action-confirm"
          >
            <XhButtonIndicator />
            <XhButtonLabel>{{ t('component.batch_action.confirm_button', { label: spec?.title ?? '', count: controller.count.value }) }}</XhButtonLabel>
          </XhButton>
        </template>
        <XhButton v-else size="sm" variant="solid" @click="controller.close()">
          {{ t('common.actions.close') }}
        </XhButton>
      </XhDialogFooter>
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style scoped>
/* 说明与提醒到下一行只隔一小段；后面没有要填的内容时不留尾巴 */
.x-batch-action__note {
  margin: 0 0 var(--xh-space-2);
}

.x-batch-action__note:last-child {
  margin-block-end: 0;
}

.x-batch-action__result {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}
</style>
