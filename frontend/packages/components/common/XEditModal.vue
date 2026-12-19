<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { Tone } from '@xihan-ui/core'
import type { DialogWidth } from './dialog-width'
import {
  XhButton,
  XhButtonIndicator,
  XhButtonLabel,
  XhDialogBody,
  XhDialogCloseTrigger,
  XhDialogContent,
  XhDialogDragTrigger,
  XhDialogFooter,
  XhDialogHeader,
  XhDialogRoot,
  XhDialogTitle,
} from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { dialogWidthStyle } from './dialog-width'
import { FIRST_CONTROL_SELECTOR } from './edit-modal-focus'

/**
 * 新增 / 编辑弹窗的统一外壳：头、正文、尾三段，尾部是取消与保存
 *
 * 表单配合全局 .xh-edit-form-grid 网格（两列、紧凑行距与标签），跨整行的字段加 .xh-span-2
 * 给了 formId，保存钮就是那张表单的提交钮，校验通过才提交；点遮罩与 Esc 都按取消收场
 */
defineOptions({ name: 'XEditModal' })

const props = withDefaults(defineProps<{
  /** 是否显示（v-model:show） */
  show: boolean
  /** 弹窗标题 */
  title?: string
  /** 弹窗宽度：数字按 px，字符串写完整的 CSS 长度（缺省 640px，小屏自动收窄） */
  width?: DialogWidth
  /**
   * 可拖动：按住标题栏挪动弹窗，键盘在标题栏的拖动把手上用方向键挪
   * 弹窗始终留在视口内，每次打开从居中起
   */
  draggable?: boolean
  /** 保存按钮 loading */
  loading?: boolean
  /** 保存按钮禁用 */
  saveDisabled?: boolean
  /** 保存按钮文案（默认 common.actions.save） */
  saveText?: string
  /** 取消按钮文案（默认 common.actions.cancel） */
  cancelText?: string
  /**
   * 保存按钮语气：不传时不写 tone，按钮走实心形态的品牌配色
   * 传 danger / warning 等，让终止、拒绝这类动作在按钮上保留视觉警示
   */
  saveTone?: Tone
  /**
   * 弹窗内表单的 id
   *
   * 保存钮在按钮行里、表单在正文里，两者是兄弟节点——不关联的话点保存会绕过整表校验
   * 给了这个 id，保存钮就成为该表单的提交钮（HTML 的 form 属性允许跨节点关联），
   * 校验通过才会走到表单的 @submit；此时本组件不再发 save 事件
   */
  formId?: string
  /**
   * 展开后先把焦点落到 content 内匹配此选择器的元素
   * 不给即落到第一个真正的控件上（越过关闭钮与字段名后面的问号，见 edit-modal-focus）
   * 组件库聚焦输入框时会连带全选其中的值
   */
  initialFocus?: string
}>(), {
  title: undefined,
  width: 640,
  draggable: false,
  loading: false,
  saveDisabled: false,
  saveText: undefined,
  cancelText: undefined,
  saveTone: undefined,
  formId: undefined,
  initialFocus: undefined,
})

const emit = defineEmits<{
  (e: 'update:show', value: boolean): void
  (e: 'save'): void
  (e: 'cancel'): void
}>()

const { t } = useI18n()

const modalStyle = computed(() => dialogWidthStyle(props.width))

/** 取消：关窗并告诉调用方 */
function handleCancel() {
  emit('update:show', false)
  emit('cancel')
}
</script>

<template>
  <XhDialogRoot
    :open="show"
    :initial-focus="initialFocus ?? FIRST_CONTROL_SELECTOR"
    :draggable="draggable"
    @update:open="(value: boolean) => emit('update:show', value)"
  >
    <XhDialogContent class="xh-edit-modal" :style="modalStyle">
      <!-- 头、正文、尾三段：头尾定在原处、正文自己滚，头下尾上的分隔线与三段内衬都由组件库给 -->
      <XhDialogHeader>
        <!-- 标题恒在：它是对话框的名字（content 的 aria-labelledby 指向它） -->
        <XhDialogTitle>
          {{ title }}
        </XhDialogTitle>
        <!-- 拖动把手铺满标题栏，是键盘挪动弹窗的入口；初始焦点越过它 -->
        <XhDialogDragTrigger v-if="draggable" />
      </XhDialogHeader>
      <XhDialogCloseTrigger />

      <XhDialogBody>
        <slot />
      </XhDialogBody>

      <XhDialogFooter>
        <slot name="footer-extra" />
        <XhButton size="sm" variant="outline" @click="handleCancel">
          {{ cancelText ?? t('common.actions.cancel') }}
        </XhButton>
        <XhButton
          size="sm"
          variant="solid"
          :tone="saveTone"
          :type="formId ? 'submit' : 'button'"
          :form="formId"
          :loading="loading"
          :disabled="saveDisabled"
          @click="formId ? undefined : emit('save')"
        >
          <XhButtonIndicator />
          <XhButtonLabel>{{ saveText ?? t('common.actions.save') }}</XhButtonLabel>
        </XhButton>
      </XhDialogFooter>
    </XhDialogContent>
  </XhDialogRoot>
</template>
