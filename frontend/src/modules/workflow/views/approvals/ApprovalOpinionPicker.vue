<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { OpinionRow } from './approval-opinions'
import type { AppDropdownOption } from '~/types'
import { XhButton, XhButtonIndicator, XhButtonLabel } from '@xihan-ui/vue'
import { computed, h, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, XDropdown } from '~/components'
import { toast } from '~/composables'
import { myWorkflowOpinions } from '~/contracts'
import { applyOpinion, canSaveOpinion } from './approval-opinions'
import ApprovalOpinionsDrawer from './ApprovalOpinionsDrawer.vue'

/**
 * 意见框旁的常用意见：点一条填进意见框，也能把当前意见存成常用、打开管理抽屉
 */
defineOptions({ name: 'ApprovalOpinionPicker' })

/** 意见框的内容 */
const comment = defineModel<string>('comment', { required: true })

const { t } = useI18n()
const opinions = ref<OpinionRow[]>([])
const manageOpen = ref(false)
const OPINION_PREFIX = 'opinion:'

async function load() {
  try {
    opinions.value = [
      ...(await myWorkflowOpinions.list({})).items,
    ]
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.opinions.err_load'))
  }
}

const options = computed<AppDropdownOption[]>(() => [
  ...(opinions.value.length > 0
    ? opinions.value.map(opinion => ({
        key: `${OPINION_PREFIX}${opinion.id}`,
        label: opinion.content,
      }))
    : [
        {
          key: 'empty',
          label: t('workflow.opinions.empty'),
          disabled: true,
        },
      ]),
  {
    key: 'save',
    label: t('workflow.opinions.save_current'),
    icon: () => h(Icon, { icon: 'lucide:bookmark-plus', width: 14 }),
    disabled: !canSaveOpinion(comment.value, opinions.value),
    divider: true,
  },
  {
    key: 'manage',
    label: t('workflow.opinions.manage'),
    icon: () => h(Icon, { icon: 'lucide:settings-2', width: 14 }),
  },
])

async function saveCurrent() {
  try {
    await myWorkflowOpinions.create({
      content: comment.value.trim(),
      sort: 0,
    })
    toast.success(t('workflow.opinions.msg_saved'))
    await load()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('common.messages.save_failed'))
  }
}

function onSelect(key: string) {
  if (key === 'save') {
    void saveCurrent()
  }
  else if (key === 'manage') {
    manageOpen.value = true
  }
  else if (key.startsWith(OPINION_PREFIX)) {
    const picked = opinions.value.find(opinion => opinion.id === key.slice(OPINION_PREFIX.length))
    if (picked)
      comment.value = applyOpinion(comment.value, picked.content)
  }
}

// 每次展开都重新读，管理抽屉或别的页面改过也对得上
function onOpenChange(details: { open: boolean }) {
  if (details.open)
    void load()
}
</script>

<template>
  <XDropdown :options="options" @select="onSelect" @open-change="onOpenChange">
    <XhButton variant="ghost" size="sm" data-testid="approval-opinion-picker">
      <XhButtonIndicator>
        <Icon icon="lucide:message-square-quote" width="14" />
      </XhButtonIndicator>
      <XhButtonLabel>{{ t('workflow.opinions.picker') }}</XhButtonLabel>
    </XhButton>
  </XDropdown>
  <ApprovalOpinionsDrawer v-model:open="manageOpen" @changed="load" />
</template>
