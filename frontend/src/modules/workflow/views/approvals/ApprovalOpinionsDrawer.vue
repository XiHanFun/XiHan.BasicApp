<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { OpinionRow } from './approval-opinions'
import type { XDataTableColumn } from '~/components'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhDrawerBody, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerHeader, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { computed, reactive, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, renderRowActionMenu, XDataTable, XEditModal, XFieldLabel, XInput, XNumberInput } from '~/components'
import { confirmDanger, toast, useFieldErrors } from '~/composables'
import { myWorkflowOpinions } from '~/contracts'
import { emptyOpinionForm, MAX_OPINION_LENGTH, MAX_OPINIONS, opinionForm, opinionProblems, toOpinionRequest } from './approval-opinions'

/**
 * 本人的常用意见：新建、修改与删除，办理时在意见框旁点选
 */
defineOptions({ name: 'ApprovalOpinionsDrawer' })

const emit = defineEmits<{
  /** 新建、修改或删除之后 */
  changed: []
}>()

const open = defineModel<boolean>('open', { required: true })

const { t } = useI18n()
const rows = ref<OpinionRow[]>([])
const loading = ref(false)
const editorOpen = ref(false)
const saving = ref(false)
const form = reactive(emptyOpinionForm())

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => opinionProblems(t, form),
  root: editFormId,
})

/** 取本人的全部常用意见 */
async function load() {
  loading.value = true
  try {
    rows.value = [
      ...(await myWorkflowOpinions.list({})).items,
    ]
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.opinions.err_load'))
  }
  finally {
    loading.value = false
  }
}

/** 打开编辑弹窗，不给行即新建 */
function startEdit(row?: OpinionRow) {
  fieldErrors.clear()
  Object.assign(form, row
    ? opinionForm(row)
    : emptyOpinionForm())
  editorOpen.value = true
}

/** 保存意见，存好后收起弹窗、重取列表，并让意见框旁的菜单跟着刷新 */
async function save() {
  // 内容没填，错误已显示在字段下方
  if (!fieldErrors.check())
    return
  saving.value = true
  try {
    const request = toOpinionRequest(form)
    if (form.id) {
      await myWorkflowOpinions.update({ ...request, id: form.id })
      toast.success(t('workflow.opinions.msg_updated'))
    }
    else {
      await myWorkflowOpinions.create(request)
      toast.success(t('workflow.opinions.msg_created'))
    }
    editorOpen.value = false
    await load()
    emit('changed')
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('common.messages.save_failed'))
  }
  finally {
    saving.value = false
  }
}

/** 确认后删除一条意见 */
function confirmRemove(row: OpinionRow) {
  void confirmDanger({
    title: t('common.actions.delete'),
    content: t('workflow.opinions.delete_confirm', { content: row.content }),
    okText: t('common.actions.delete'),
    cancelText: t('common.actions.cancel'),
    onOk: async () => {
      try {
        const result = await myWorkflowOpinions.delete({
          ids: [row.id],
        })
        // 删除是批量形态，被拒的在逐项结果里，不会抛出来
        const failure = result.failed[0]
        if (failure) {
          toast.danger(failure.message || t('common.messages.delete_failed'))
          return
        }
        toast.success(t('workflow.opinions.msg_deleted'))
        await load()
        emit('changed')
      }
      catch (error) {
        toast.danger((error as Error)?.message || t('common.messages.delete_failed'))
      }
    },
  })
}

/** 行上「更多」菜单的分发 */
function onRowAction(row: OpinionRow, key: string) {
  if (key === 'edit')
    startEdit(row)
  else if (key === 'delete')
    confirmRemove(row)
}

const columns = computed<XDataTableColumn<OpinionRow>[]>(() => [
  {
    key: 'content',
    title: t('workflow.opinions.col_content'),
    minWidth: 260,
    ellipsis: true,
  },
  {
    key: 'sort',
    title: t('workflow.opinions.col_sort'),
    width: 90,
  },
  {
    key: 'actions',
    title: t('component.schema_page.actions_column'),
    width: 90,
    // 与列表页同一个「更多」菜单
    render: row => renderRowActionMenu([
      {
        key: 'edit',
        title: t('common.actions.edit'),
        icon: 'lucide:pencil',
      },
      {
        key: 'delete',
        title: t('common.actions.delete'),
        icon: 'lucide:trash-2',
        tone: 'danger' as const,
      },
    ], t('component.schema_page.more'), key => onRowAction(row, key)),
  },
])

// 每次打开抽屉都重取
watch(open, (value) => {
  if (value)
    void load()
})
</script>

<template>
  <XhDrawerRoot v-model:open="open" placement="right">
    <XhDrawerContent class="w-3xl">
      <XhDrawerHeader>
        <XhDrawerTitle>{{ t('workflow.opinions.title') }}</XhDrawerTitle>
      </XhDrawerHeader>
      <XhDrawerCloseTrigger />
      <XhDrawerBody class="xh-overlay-body approval-opinions" data-testid="approval-opinions-drawer">
        <p class="approval-opinions__tip">
          {{ t('workflow.opinions.tip', { max: MAX_OPINIONS }) }}
        </p>
        <div class="approval-opinions__bar">
          <XhButton variant="solid" tone="brand" size="sm" :disabled="rows.length >= MAX_OPINIONS" @click="startEdit()">
            <XhButtonIndicator>
              <Icon icon="lucide:plus" width="14" />
            </XhButtonIndicator>
            <XhButtonLabel>{{ t('workflow.opinions.create') }}</XhButtonLabel>
          </XhButton>
          <XhButton variant="ghost" size="sm" :loading="loading" @click="load">
            <XhButtonIndicator>
              <Icon icon="lucide:refresh-cw" width="14" />
            </XhButtonIndicator>
            <XhButtonLabel>{{ t('workflow.opinions.refresh') }}</XhButtonLabel>
          </XhButton>
        </div>
        <XDataTable
          :columns="columns"
          :data="rows"
          row-key="id"
          :loading="loading"
          :empty-text="t('workflow.opinions.empty')"
        />
      </XhDrawerBody>
    </XhDrawerContent>
  </XhDrawerRoot>

  <XEditModal
    v-model:show="editorOpen"
    :title="form.id ? t('workflow.opinions.edit_title') : t('workflow.opinions.create_title')"
    :width="520"
    :loading="saving"
    :form-id="editFormId"
  >
    <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="approval-opinion-form" @submit="save">
      <XhFieldRoot class="xh-span-2" :invalid="fieldErrors.invalid('content')" required>
        <XFieldLabel :help="t('workflow.opinions.field_content_help')">
          {{ t('workflow.opinions.field_content') }}
        </XFieldLabel>
        <XhFieldControl>
          <XInput
            v-model:value="form.content"
            name="content"
            type="textarea"
            :max-length="MAX_OPINION_LENGTH"
            :autosize="{ minRows: 2, maxRows: 6 }"
            :invalid="fieldErrors.invalid('content')"
            :placeholder="t('workflow.opinions.ph_content')"
          />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('content') }}</XhFieldErrorText>
      </XhFieldRoot>
      <XhFieldRoot>
        <XFieldLabel :help="t('workflow.opinions.field_sort_help')">
          {{ t('workflow.opinions.field_sort') }}
        </XFieldLabel>
        <XhFieldControl>
          <XNumberInput v-model:value="form.sort" name="sort" :min="0" :max="9999" :precision="0" />
        </XhFieldControl>
      </XhFieldRoot>
    </XhFormRoot>
  </XEditModal>
</template>

<style scoped>
.approval-opinions {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.approval-opinions__tip {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.approval-opinions__bar {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
}
</style>
