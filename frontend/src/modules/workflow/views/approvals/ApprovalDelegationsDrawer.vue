<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { DelegationRow } from './approval-delegations'
import type { XDataTableColumn } from '~/components'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhDrawerBody, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerHeader, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { computed, reactive, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, renderRowActionMenu, renderTag, XDataTable, XDatePicker, XEditModal, XFieldLabel, XInput } from '~/components'
import { confirmDanger, toast, useFieldErrors } from '~/composables'
import { myWorkflowDelegations } from '~/contracts'
import { formatDate } from '~/utils'
import WorkflowUserPicker from '../../components/WorkflowUserPicker.vue'
import { DELEGATION_STATUS_TONE, delegationForm, delegationProblems, delegationStatusLabel, emptyDelegationForm, toDelegationRequest } from './approval-delegations'

/**
 * 本人的审批代理：设定的时间里新到本人名下的待办自动转给代理人
 */
defineOptions({ name: 'ApprovalDelegationsDrawer' })

const open = defineModel<boolean>('open', { required: true })

const { t } = useI18n()
const rows = ref<DelegationRow[]>([])
const loading = ref(false)
const editorOpen = ref(false)
const saving = ref(false)
const form = reactive(emptyDelegationForm())

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => delegationProblems(t, form),
  root: editFormId,
})

/** 代理的起止时间 */
function periodText(row: DelegationRow): string {
  return t('workflow.delegations.period_range', {
    from: formatDate(row.startsAt),
    to: formatDate(row.endsAt),
  })
}

/** 取本人的全部代理 */
async function load() {
  loading.value = true
  try {
    rows.value = [
      ...(await myWorkflowDelegations.list({})).items,
    ]
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.delegations.err_load'))
  }
  finally {
    loading.value = false
  }
}

/** 打开编辑弹窗，不给行即新建 */
function startEdit(row?: DelegationRow) {
  fieldErrors.clear()
  Object.assign(form, row
    ? delegationForm(row)
    : emptyDelegationForm())
  editorOpen.value = true
}

/** 保存代理，存好后收起弹窗并重取列表 */
async function save() {
  // 代理人或起止时间没填对，错误已显示在字段下方
  if (!fieldErrors.check())
    return
  saving.value = true
  try {
    const request = toDelegationRequest(form)
    if (form.id) {
      await myWorkflowDelegations.update({ ...request, id: form.id })
      toast.success(t('workflow.delegations.msg_updated'))
    }
    else {
      await myWorkflowDelegations.create(request)
      toast.success(t('workflow.delegations.msg_created'))
    }
    editorOpen.value = false
    await load()
  }
  catch (error) {
    // 与别的代理时间重叠等由后端拒绝，弹窗留着可改
    toast.danger((error as Error)?.message || t('common.messages.save_failed'))
  }
  finally {
    saving.value = false
  }
}

/** 确认后删除一条代理 */
function confirmRemove(row: DelegationRow) {
  void confirmDanger({
    title: t('common.actions.delete'),
    content: t('workflow.delegations.delete_confirm', {
      user: row.delegateUserName ?? row.delegateUserId,
      period: periodText(row),
    }),
    okText: t('common.actions.delete'),
    cancelText: t('common.actions.cancel'),
    onOk: async () => {
      try {
        const result = await myWorkflowDelegations.delete({
          ids: [row.id],
        })
        // 删除是批量形态，被拒的在逐项结果里，不会抛出来
        const failure = result.failed[0]
        if (failure) {
          toast.danger(failure.message || t('common.messages.delete_failed'))
          return
        }
        toast.success(t('workflow.delegations.msg_deleted'))
        await load()
      }
      catch (error) {
        toast.danger((error as Error)?.message || t('common.messages.delete_failed'))
      }
    },
  })
}

/** 行上「更多」菜单的分发 */
function onRowAction(row: DelegationRow, key: string) {
  if (key === 'edit')
    startEdit(row)
  else if (key === 'delete')
    confirmRemove(row)
}

const columns = computed<XDataTableColumn<DelegationRow>[]>(() => [
  {
    key: 'delegateUserName',
    title: t('workflow.delegations.col_delegate'),
    minWidth: 140,
    render: row => row.delegateUserName ?? row.delegateUserId,
  },
  {
    key: 'period',
    title: t('workflow.delegations.col_period'),
    minWidth: 300,
    render: row => periodText(row),
  },
  {
    key: 'status',
    title: t('workflow.delegations.col_status'),
    width: 100,
    render: row => renderTag(delegationStatusLabel(t, row.status), DELEGATION_STATUS_TONE[row.status]),
  },
  {
    key: 'remark',
    title: t('workflow.delegations.col_remark'),
    minWidth: 160,
    ellipsis: true,
    render: row => row.remark ?? '-',
  },
  {
    key: 'actions',
    title: t('component.schema_page.actions_column'),
    width: 90,
    // 与列表页同一个「更多」菜单：已结束的只能删
    render: row => renderRowActionMenu([
      ...(row.status === 'Ended'
        ? []
        : [
            {
              key: 'edit',
              title: t('common.actions.edit'),
              icon: 'lucide:pencil',
            },
          ]),
      {
        key: 'delete',
        title: t('common.actions.delete'),
        icon: 'lucide:trash-2',
        tone: 'danger' as const,
      },
    ], t('component.schema_page.more'), key => onRowAction(row, key)),
  },
])

// 每次打开抽屉都重取，别处改过的也看得到
watch(open, (value) => {
  if (value)
    void load()
})
</script>

<template>
  <XhDrawerRoot v-model:open="open" placement="right">
    <XhDrawerContent class="w-5xl">
      <XhDrawerHeader>
        <XhDrawerTitle>{{ t('workflow.delegations.title') }}</XhDrawerTitle>
      </XhDrawerHeader>
      <XhDrawerCloseTrigger />
      <XhDrawerBody class="xh-overlay-body approval-delegations" data-testid="approval-delegations-drawer">
        <p class="approval-delegations__tip">
          {{ t('workflow.delegations.tip') }}
        </p>
        <div class="approval-delegations__bar">
          <XhButton variant="solid" tone="brand" size="sm" @click="startEdit()">
            <XhButtonIndicator>
              <Icon icon="lucide:plus" width="14" />
            </XhButtonIndicator>
            <XhButtonLabel>{{ t('workflow.delegations.create') }}</XhButtonLabel>
          </XhButton>
          <XhButton variant="ghost" size="sm" :loading="loading" @click="load">
            <XhButtonIndicator>
              <Icon icon="lucide:refresh-cw" width="14" />
            </XhButtonIndicator>
            <XhButtonLabel>{{ t('workflow.delegations.refresh') }}</XhButtonLabel>
          </XhButton>
        </div>
        <XDataTable
          :columns="columns"
          :data="rows"
          row-key="id"
          :loading="loading"
          :empty-text="t('workflow.delegations.empty')"
        />
      </XhDrawerBody>
    </XhDrawerContent>
  </XhDrawerRoot>

  <XEditModal
    v-model:show="editorOpen"
    :title="form.id ? t('workflow.delegations.edit_title') : t('workflow.delegations.create_title')"
    :loading="saving"
    :form-id="editFormId"
  >
    <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="approval-delegation-form" @submit="save">
      <XhFieldRoot class="xh-span-2" :invalid="fieldErrors.invalid('delegateUserId')" required>
        <XFieldLabel :help="t('workflow.delegations.field_delegate_help')">
          {{ t('workflow.delegations.field_delegate') }}
        </XFieldLabel>
        <XhFieldControl>
          <WorkflowUserPicker
            :value="form.delegateUserId"
            :invalid="fieldErrors.invalid('delegateUserId')"
            :placeholder="t('workflow.approvals.user_placeholder')"
            @update:value="(value: string | string[] | null) => form.delegateUserId = Array.isArray(value) ? (value[0] ?? null) : value"
          />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('delegateUserId') }}</XhFieldErrorText>
      </XhFieldRoot>
      <XhFieldRoot :invalid="fieldErrors.invalid('startsAt')" required>
        <XFieldLabel :help="t('workflow.delegations.field_starts_help')">
          {{ t('workflow.delegations.field_starts') }}
        </XFieldLabel>
        <XhFieldControl>
          <XDatePicker v-model:value="form.startsAt" clearable show-time />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('startsAt') }}</XhFieldErrorText>
      </XhFieldRoot>
      <XhFieldRoot :invalid="fieldErrors.invalid('endsAt')" required>
        <XFieldLabel :help="t('workflow.delegations.field_ends_help')">
          {{ t('workflow.delegations.field_ends') }}
        </XFieldLabel>
        <XhFieldControl>
          <XDatePicker v-model:value="form.endsAt" clearable show-time />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('endsAt') }}</XhFieldErrorText>
      </XhFieldRoot>
      <XhFieldRoot class="xh-span-2">
        <XFieldLabel :help="t('workflow.delegations.field_remark_help')">
          {{ t('workflow.delegations.field_remark') }}
        </XFieldLabel>
        <XhFieldControl>
          <XInput v-model:value="form.remark" name="remark" type="textarea" :rows="2" maxlength="500" clearable :placeholder="t('workflow.delegations.ph_remark')" />
        </XhFieldControl>
      </XhFieldRoot>
    </XhFormRoot>
  </XEditModal>
</template>

<style scoped>
.approval-delegations {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.approval-delegations__tip {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.approval-delegations__bar {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
}
</style>
