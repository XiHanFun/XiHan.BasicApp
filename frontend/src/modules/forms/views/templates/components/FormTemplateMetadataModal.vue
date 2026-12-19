<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { FormTemplateDetail, FormTemplateFormModel } from './form-template-model'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormFieldGroup, XhFormRoot } from '@xihan-ui/vue'
import { computed, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XFieldLabel, XInput, XNumberInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { formTemplates } from '~/contracts'
import {
  checkFormTemplateForm,
  createDefaultFormTemplateForm,
  toFormTemplateCreateInput,
  toFormTemplateForm,
  toFormTemplateUpdateInput,
} from './form-template-model'

/**
 * 表单模板的新增与编辑弹窗：编码、名称、分类、说明与排序
 *
 * 新增建一份空白草稿，存好后由列表页接着打开设计器；编辑沿用详情里的草稿与并发戳
 */
defineOptions({ name: 'FormTemplateMetadataModal' })

const props = defineProps<{
  /** 编辑的模板详情；null 是新增 */
  detail: FormTemplateDetail | null
  show: boolean
}>()

const emit = defineEmits<{
  'saved': [detail: FormTemplateDetail, created: boolean]
  'update:show': [value: boolean]
}>()

const { t } = useI18n()
const formId = useId()
const form = ref<FormTemplateFormModel>(createDefaultFormTemplateForm())
const saving = ref(false)
const editing = computed(() => props.detail !== null)
const title = computed(() => props.detail
  ? t('forms.templates.edit_title', { code: props.detail.templateCode })
  : t('forms.templates.add_title'))

const fieldErrors = useFieldErrors({
  validate: () => {
    const problems = checkFormTemplateForm(form.value, editing.value)
    return {
      templateCode: problems.templateCode && t(problems.templateCode),
      templateName: problems.templateName && t(problems.templateName),
    }
  },
  root: () => formId,
})

// 每次打开都重新填表单：编辑按详情、新增用空表单，并收起上次报出的错误
watch(() => props.show, (show) => {
  if (!show)
    return
  form.value = props.detail
    ? toFormTemplateForm(props.detail)
    : createDefaultFormTemplateForm()
  fieldErrors.clear()
})

/** 保存进行中不许关；取消、关闭钮与 Esc 都走这里 */
function updateShow(value: boolean): void {
  if (!value && saving.value)
    return
  emit('update:show', value)
}

/** 前端查过再提交；接口成功才关弹窗，后端的错误用 toast 提示 */
async function save(): Promise<void> {
  if (saving.value || !fieldErrors.check())
    return
  // 先记下是不是新增，存好后列表页据此决定要不要接着打开设计器
  const created = !props.detail
  saving.value = true
  try {
    const saved = props.detail
      ? await formTemplates.update(toFormTemplateUpdateInput(props.detail, form.value, props.detail.draftSchema))
      : await formTemplates.create(toFormTemplateCreateInput(form.value))
    toast.success(t('forms.templates.save_success'))
    emit('update:show', false)
    emit('saved', saved, created)
  }
  catch (error) {
    toast.danger((error as Error).message || t('forms.templates.save_failed'))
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
    :form-id="formId"
    @update:show="updateShow"
    @save="save"
  >
    <XhFormRoot :id="formId" class="xh-edit-form-grid" @submit="save">
      <XhFormFieldGroup name="templateCode">
        <XhFieldRoot :invalid="fieldErrors.invalid('templateCode')" required>
          <XFieldLabel :help="editing ? t('forms.templates.template_code_immutable') : t('forms.templates.template_code_help')">
            {{ t('forms.templates.template_code') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="form.templateCode"
              :disabled="editing"
              :max-length="100"
              :placeholder="t('forms.templates.template_code_placeholder')"
            />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('templateCode') }}</XhFieldErrorText>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormFieldGroup name="templateName">
        <XhFieldRoot :invalid="fieldErrors.invalid('templateName')" required>
          <XhFieldLabel>{{ t('forms.templates.template_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="form.templateName"
              :max-length="100"
              :placeholder="t('forms.templates.template_name_placeholder')"
            />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('templateName') }}</XhFieldErrorText>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormFieldGroup name="category">
        <XhFieldRoot>
          <XhFieldLabel>{{ t('forms.templates.category') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.category" :max-length="100" :placeholder="t('forms.templates.category_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormFieldGroup name="order">
        <XhFieldRoot>
          <XhFieldLabel>{{ t('forms.templates.order') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.order" :min="0" class="w-full" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormFieldGroup name="description" class="xh-span-2">
        <XhFieldRoot>
          <XhFieldLabel>{{ t('forms.templates.description') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="form.description"
              type="textarea"
              :max-length="500"
              :autosize="{ minRows: 3, maxRows: 6 }"
              :placeholder="t('forms.templates.description_placeholder')"
            />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>
    </XhFormRoot>
  </XEditModal>
</template>
