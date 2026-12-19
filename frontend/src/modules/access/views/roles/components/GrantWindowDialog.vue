<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { PermissionWindowDraft } from '../grant-window'
import { XhFormRoot } from '@xihan-ui/vue'
import { computed, ref, useId, watch } from 'vue'
import { XEditModal } from '~/components'
import { emptyGrantWindow, isGrantWindowValid } from '../grant-window'
import GrantWindowFields from './GrantWindowFields.vue'

/**
 * 有效期弹窗：改角色里一条已有的权限授予、拒绝或成员指派的生效与到期时间
 *
 * 每次打开从现值复制一份草稿，到期不晚于生效时保存不可点；弹窗只交出草稿，提交由调用方做
 */
defineOptions({ name: 'GrantWindowDialog' })

const props = defineProps<{
  title: string
  /** 打开时的现值 */
  initial: PermissionWindowDraft
  /** 带原因：授予与拒绝有，成员指派没有 */
  withReason?: boolean
  loading?: boolean
}>()

const emit = defineEmits<{ submit: [window: PermissionWindowDraft] }>()

const show = defineModel<boolean>('show', { required: true })
const formId = useId()
const draft = ref<PermissionWindowDraft>(emptyGrantWindow())
const valid = computed(() => isGrantWindowValid(draft.value))

// 打开时从现值复制草稿，取消不影响现值
watch(show, (opened) => {
  if (opened)
    draft.value = { ...props.initial }
}, { immediate: true })

/** 交出草稿；到期不晚于生效的不交 */
function onSubmit() {
  if (valid.value)
    emit('submit', { ...draft.value })
}
</script>

<template>
  <XEditModal v-model:show="show" :title="title" :loading="loading" :save-disabled="!valid" :form-id="formId">
    <XhFormRoot :id="formId" data-testid="grant-window-form" @submit="onSubmit">
      <GrantWindowFields v-model="draft" :with-reason="withReason" :disabled="loading" />
    </XhFormRoot>
  </XEditModal>
</template>
