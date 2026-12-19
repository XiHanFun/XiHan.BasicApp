<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { WorkflowDefinitionRow } from './definition-metadata'
import { XhFieldControl, XhFieldErrorText, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { reactive, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XFieldLabel, XInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { workflowDefinitions } from '~/contracts'
import { copyForm, copyProblems, toCopyRequest } from './definition-transfer'

/**
 * 复制流程定义：填新流程的编码与名称，复制成版本 1 的草稿
 */
defineOptions({ name: 'DefinitionCopyModal' })

const props = defineProps<{
  /** 被复制的定义；为空时不打开 */
  source: WorkflowDefinitionRow | null
}>()

const emit = defineEmits<{
  /** 复制成功之后 */
  copied: []
}>()

const show = defineModel<boolean>('show', { required: true })

const { t } = useI18n()
const saving = ref(false)
const form = reactive(copyForm(''))

/** 弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const formId = useId()
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => copyProblems(t, form),
  root: formId,
})

// 每次打开按来源流程重新预填，不带上次填的
watch(show, (value) => {
  if (value && props.source) {
    fieldErrors.clear()
    Object.assign(form, copyForm(props.source.name))
  }
})

/** 复制成新流程的草稿 */
async function save() {
  // 没有来源，或编码不合语法（错误已显示在字段下方）
  if (!props.source || !fieldErrors.check())
    return
  saving.value = true
  try {
    await workflowDefinitions.copy(toCopyRequest(props.source.id, form))
    toast.success(t('workflow.definitions.msg_copied'))
    show.value = false
    emit('copied')
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.definitions.err_operation'))
  }
  finally {
    saving.value = false
  }
}
</script>

<template>
  <XEditModal
    v-model:show="show"
    :title="t('workflow.definitions.copy_title')"
    :width="520"
    :loading="saving"
    :form-id="formId"
  >
    <XhFormRoot :id="formId" class="xh-edit-form-grid" data-testid="definition-copy-form" @submit="save">
      <XhFieldRoot class="xh-span-2" :invalid="fieldErrors.invalid('code')" required>
        <XFieldLabel :help="t('workflow.definitions.copy_code_help')">
          {{ t('workflow.definitions.code') }}
        </XFieldLabel>
        <XhFieldControl>
          <XInput
            v-model:value="form.code"
            name="code"
            :max-length="128"
            :invalid="fieldErrors.invalid('code')"
            :placeholder="t('workflow.designer.flow_code_placeholder')"
          />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('code') }}</XhFieldErrorText>
      </XhFieldRoot>
      <XhFieldRoot class="xh-span-2">
        <XFieldLabel :help="t('workflow.definitions.copy_name_help')">
          {{ t('workflow.definitions.name') }}
        </XFieldLabel>
        <XhFieldControl>
          <XInput
            v-model:value="form.name"
            name="name"
            :max-length="100"
            clearable
            :placeholder="source?.displayName || source?.name || ''"
          />
        </XhFieldControl>
      </XhFieldRoot>
    </XhFormRoot>
  </XEditModal>
</template>
