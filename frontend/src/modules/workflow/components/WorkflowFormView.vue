<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { FormAccess, FormDocument, FormRendererEventMap, XhFormRenderer } from '~/designers/form'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { applyFormAccess, ensureFormRenderer, parseFormDocument, pickWritable } from '~/designers/form'

/**
 * 流程表单视图：按字段权限渲染流程绑定的表单，发起中心填表与办理时看表、改可写字段共用
 *
 * 渲染器（<xh-form-renderer>）按模板排布、校验与联动；字段权限经控制器强制只读与隐藏，后端按同一份权限复核
 * 宿主提交前调 collect()，整表校验通过才交出可写字段的值
 */
defineOptions({ name: 'WorkflowFormView' })

const props = defineProps<{
  /** 模板文档 JSON */
  schema: string
  access: FormAccess
  /** 已有的数据；不给即取模板的初始值 */
  values?: Record<string, unknown> | null
  /** 整表只读：没有待办时只看不改 */
  readonly?: boolean
}>()

const { t } = useI18n()

ensureFormRenderer()

const rendererRef = ref<XhFormRenderer | null>(null)
const failed = ref(false)

const document = computed<FormDocument | null>(() => {
  try {
    return parseFormDocument(props.schema)
  }
  catch {
    return null
  }
})

watch([
  rendererRef,
  document,
  () => props.values,
], ([renderer, value, values]) => {
  if (!renderer || !value)
    return
  renderer.values = (values ?? {}) as Record<string, never>
  renderer.schema = value
}, { flush: 'post' })

/** 每次建好表单（换了模板也会重建）都重新强制一遍字段权限 */
function onReady(event: Event): void {
  failed.value = false
  if (document.value)
    applyFormAccess((event as FormRendererEventMap['ready']).detail.controller, document.value, props.access)
}

watch(() => props.access, (access) => {
  const controller = rendererRef.value?.controller
  if (controller && document.value)
    applyFormAccess(controller, document.value, access)
})

/**
 * 整表校验，通过时交出可写的字段
 * @returns 可写字段的值；没通过校验时为 null，焦点停在第一个出问题的字段
 */
function collect(): Record<string, unknown> | null {
  const renderer = rendererRef.value
  if (!renderer || !document.value || !renderer.validate().valid)
    return null
  return pickWritable(renderer.getFormData(), document.value, props.access)
}

defineExpose({ collect })
</script>

<template>
  <div>
    <p v-if="!document || failed" class="py-6 text-center text-sm text-muted-foreground">
      {{ t('workflow.form_view.invalid') }}
    </p>
    <xh-form-renderer
      v-if="document"
      v-show="!failed"
      ref="rendererRef"
      :readonly="readonly"
      @ready="onReady"
      @schema-error="failed = true"
    />
  </div>
</template>
