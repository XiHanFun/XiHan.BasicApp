<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { BatchOutcome, ExternalCategory, ExternalPartyAccount, ExternalPartyRow, PartyForm } from './use-external-parties'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance, XDataTableColumn } from '~/components'
import { XhButton, XhButtonLabel, XhDrawerBody, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerHeader, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { computed, onMounted, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, renderRowActionMenu, renderTag, SchemaPage, statusConfirmText, XCombobox, XDataTable, XEditModal, XFieldLabel, XInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { externalParties } from '~/contracts'
import { useAuthStore } from '~/stores'
import { categoryLabel, categoryOptions, emptyPartyForm, externalPartiesResource, firstFailure, partyFormProblems, toPartyPayload, useExternalPartyAccounts } from './use-external-parties'

defineOptions({ name: 'IdentityExternalPartiesView' })

const { t } = useI18n()
const auth = useAuthStore()
const resource = externalPartiesResource()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
const categories = ref<ExternalCategory[]>([])
/** 列配置与动作给的行不带类型，转成本页的行类型 */
const asRow = (row: object) => row as ExternalPartyRow
const canUpdate = computed(() => auth.can('identity.external-parties.update'))
const accountsDrawer = useExternalPartyAccounts()

/** 按当前查询条件重新取列表 */
function reload() {
  void schemaPageRef.value?.reload()
}

// 进入页面取一次类别，给筛选、列与表单共用；取不到只提示，列表照常能用
onMounted(() => {
  externalParties.categories({})
    .then((result) => {
      categories.value = [...result.items]
    })
    .catch((error: unknown) => toast.danger((error as Error).message))
})

const statusOptions = computed(() => [
  {
    label: t('identity.external_parties.status_active'),
    value: 'Active',
  },
  {
    label: t('identity.external_parties.status_disabled'),
    value: 'Disabled',
  },
])
const filterCategoryOptions = computed(() => categoryOptions(categories.value, false))
const formCategoryOptions = computed(() => categoryOptions(categories.value, true))

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('identity.external_parties.col_keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('identity.external_parties.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'code',
    title: t('identity.external_parties.col_code'),
    dataType: 'string',
    sortable: true,
    minWidth: 120,
    order: 10,
  },
  {
    key: 'name',
    title: t('identity.external_parties.col_name'),
    dataType: 'string',
    minWidth: 160,
    order: 11,
  },
  {
    key: 'category',
    title: t('identity.external_parties.col_category'),
    dataType: 'enum',
    searchable: true,
    options: filterCategoryOptions.value,
    minWidth: 120,
    order: 12,
    render: row => renderTag(categoryLabel(categories.value, asRow(row).category), 'info'),
  },
  {
    key: 'status',
    title: t('identity.external_parties.col_status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    width: 100,
    order: 13,
    render: row => asRow(row).status === 'Active'
      ? renderTag(t('identity.external_parties.status_active'), 'success')
      : renderTag(t('identity.external_parties.status_disabled'), 'neutral'),
  },
  {
    key: 'masterUserName',
    title: t('identity.external_parties.col_master'),
    dataType: 'string',
    minWidth: 120,
    order: 14,
  },
  {
    key: 'accountCount',
    title: t('identity.external_parties.col_accounts'),
    dataType: 'number',
    width: 100,
    order: 15,
  },
  {
    key: 'createdAt',
    title: t('identity.external_parties.col_created'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 16,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'identity.external-parties',
  pageName: t('identity.external_parties.title'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('identity.external_parties.action_create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'identity.external-parties.create',
    },
    {
      key: 'accounts',
      title: t('identity.external_parties.action_accounts'),
      scope: 'row',
      icon: 'lucide:users',
      permission: 'identity.external-parties.read',
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'identity.external-parties.update',
    },
    {
      key: 'disable',
      title: t('identity.external_parties.action_disable'),
      scope: 'row',
      icon: 'lucide:circle-pause',
      tone: 'danger',
      confirm: true,
      confirmText: row => statusConfirmText(t, true, asRow(row).name),
      permission: 'identity.external-parties.update',
      visible: row => asRow(row).status === 'Active',
    },
    {
      key: 'enable',
      title: t('identity.external_parties.action_enable'),
      scope: 'row',
      icon: 'lucide:circle-play',
      confirm: true,
      confirmText: row => statusConfirmText(t, false, asRow(row).name),
      permission: 'identity.external-parties.update',
      visible: row => asRow(row).status !== 'Active',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).name),
      permission: 'identity.external-parties.delete',
    },
    {
      key: 'disable',
      title: t('identity.external_parties.action_disable'),
      scope: 'batch',
      icon: 'lucide:circle-pause',
      tone: 'danger',
      confirm: true,
      permission: 'identity.external-parties.update',
    },
    {
      key: 'enable',
      title: t('identity.external_parties.action_enable'),
      scope: 'batch',
      icon: 'lucide:circle-play',
      confirm: true,
      permission: 'identity.external-parties.update',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'batch',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      permission: 'identity.external-parties.delete',
    },
  ],
}))

/** 动作的对象：行操作是那一行，批量操作是勾选的全部 */
function targetsOf(payload: SchemaActionPayload): ExternalPartyRow[] {
  return payload.row
    ? [
        asRow(payload.row),
      ]
    : (payload.rows ?? []).map(asRow)
}

/** 跑一次批量操作并提示结果 */
async function runBatch(call: () => Promise<BatchOutcome>, done: string) {
  try {
    const failure = firstFailure(await call())
    // 逐个给结果：有被拒的报第一个原因，其余照样生效，所以都刷新列表
    if (failure)
      toast.warning(failure)
    else
      toast.success(done)
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message)
  }
}

/** 工具栏、行与批量操作的分发；编辑与账号只对第一个对象 */
function onAction(payload: SchemaActionPayload) {
  const targets = targetsOf(payload)
  switch (payload.key) {
    case 'create':
      openEditor(null)
      break
    case 'edit':
      if (targets[0])
        openEditor(targets[0])
      break
    case 'accounts':
      if (targets[0])
        accountsDrawer.start(targets[0].id).catch((error: unknown) => toast.danger((error as Error).message))
      break
    case 'disable':
    case 'enable':
      void runBatch(() => externalParties.setStatus({
        ids: targets.map(r => r.id),
        status: payload.key === 'enable'
          ? 'Active'
          : 'Disabled',
      }), t('identity.external_parties.msg_status_changed'))
      break
    case 'delete':
      void runBatch(() => externalParties.delete({
        ids: targets.map(r => r.id),
      }), t('common.messages.delete_success'))
      break
  }
}

// ── 新建 / 修改 ──────────────────────────────────────────────────
const editorFormId = useId()
const editorOpen = ref(false)
const editorSaving = ref(false)
const form = ref<PartyForm>(emptyPartyForm())
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const formErrors = useFieldErrors({
  validate: () => partyFormProblems(t, form.value),
  root: editorFormId,
})

/** 打开主体弹窗：给了行就填上它的资料来改，没给就是新建 */
function openEditor(row: ExternalPartyRow | null) {
  form.value = row
    ? {
        id: row.id,
        code: row.code,
        name: row.name,
        category: row.category,
        remark: row.remark ?? '',
      }
    : emptyPartyForm()
  formErrors.clear()
  editorOpen.value = true
}

/** 提交主体弹窗，成功后关弹窗并刷新列表 */
async function onSubmitEditor() {
  // 没填对的报在字段下方，不发请求
  if (!formErrors.check())
    return

  editorSaving.value = true
  try {
    const payload = toPartyPayload(form.value)
    // 带 id 的是修改，没有的是新建
    if ('id' in payload)
      await externalParties.update(payload)
    else
      await externalParties.create(payload)
    toast.success(t('common.messages.save_success'))
    editorOpen.value = false
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
  finally {
    editorSaving.value = false
  }
}

// ── 账号 ────────────────────────────────────────────────────────

/** 挂入账号时按关键字找用户，失败只提示 */
function searchUsers(keyword: string) {
  accountsDrawer.searchUsers(keyword).catch((error: unknown) => toast.danger((error as Error).message))
}

/** 把选中的用户挂到主体下；账号数变了，列表一并刷新 */
async function attachAccounts() {
  try {
    const failure = await accountsDrawer.attach()
    if (failure)
      toast.warning(failure)
    else
      toast.success(t('identity.external_parties.msg_accounts_attached'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message)
  }
}

/** 账号行的操作：设为主账号，或移出主体 */
async function onAccountAction(account: ExternalPartyAccount, key: string) {
  try {
    if (key === 'master') {
      await accountsDrawer.setMaster(account.id)
      toast.success(t('identity.external_parties.msg_master_set'))
    }
    else {
      const failure = await accountsDrawer.detach(account.id)
      if (failure)
        toast.warning(failure)
      else
        toast.success(t('identity.external_parties.msg_account_detached'))
    }
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message)
  }
}

const accountColumns = computed<XDataTableColumn<ExternalPartyAccount>[]>(() => [
  {
    key: 'displayName',
    title: t('identity.external_parties.th_account'),
    minWidth: 140,
    ellipsis: true,
    render: account => account.isMaster
      ? `${account.displayName} · ${t('identity.external_parties.master_mark')}`
      : account.displayName,
  },
  {
    key: 'userName',
    title: t('identity.external_parties.th_user_name'),
    minWidth: 120,
    ellipsis: true,
    render: account => account.userName,
  },
  {
    key: 'status',
    title: t('identity.external_parties.th_status'),
    width: 90,
    render: account => account.status === 'Active'
      ? renderTag(t('identity.external_parties.status_active'), 'success')
      : renderTag(t('identity.external_parties.status_disabled'), 'neutral'),
  },
  {
    key: 'actions',
    title: t('component.schema_page.actions_column'),
    width: 90,
    render: account => canUpdate.value
      ? renderRowActionMenu([
          ...(account.isMaster
            ? []
            : [
                {
                  key: 'master',
                  title: t('identity.external_parties.action_set_master'),
                  icon: 'lucide:crown',
                  disabled: accountsDrawer.saving.value,
                },
              ]),
          {
            key: 'detach',
            title: t('identity.external_parties.action_detach'),
            icon: 'lucide:user-minus',
            tone: 'danger' as const,
            disabled: accountsDrawer.saving.value,
          },
        ], t('component.schema_page.more'), key => void onAccountAction(account, key))
      : '-',
  },
])
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <XEditModal
      v-model:show="editorOpen"
      :title="form.id ? t('identity.external_parties.edit_title') : t('identity.external_parties.create_title')"
      :loading="editorSaving"
      :form-id="editorFormId"
    >
      <XhFormRoot :id="editorFormId" class="xh-edit-form-grid" data-testid="external-party-form" @submit.prevent="onSubmitEditor">
        <XhFieldRoot :invalid="formErrors.invalid('code')" :required="form.id === null">
          <XFieldLabel :help="t('identity.external_parties.help_code')">
            {{ t('identity.external_parties.col_code') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.code" name="code" :disabled="form.id !== null" maxlength="64" />
          </XhFieldControl>
          <XhFieldErrorText>{{ formErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="formErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('identity.external_parties.col_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.name" name="name" maxlength="128" />
          </XhFieldControl>
          <XhFieldErrorText>{{ formErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="formErrors.invalid('category')" required>
          <XFieldLabel :help="t('identity.external_parties.help_category')">
            {{ t('identity.external_parties.col_category') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.category" name="category" :options="formCategoryOptions" />
          </XhFieldControl>
          <XhFieldErrorText>{{ formErrors.error('category') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('identity.external_parties.col_remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" name="remark" maxlength="512" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>

    <XhDrawerRoot v-model:open="accountsDrawer.open.value" placement="right">
      <XhDrawerContent class="w-3xl">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ t('identity.external_parties.accounts_title', { name: accountsDrawer.detail.value?.party.name ?? '' }) }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body party-accounts">
          <p class="party-accounts__tip">
            {{ t('identity.external_parties.accounts_tip') }}
          </p>
          <div v-if="canUpdate" class="party-accounts__attach">
            <XCombobox
              v-model:value="accountsDrawer.picked.value"
              :options="accountsDrawer.userOptions.value"
              :loading="accountsDrawer.userLoading.value"
              :placeholder="t('identity.external_parties.attach_placeholder')"
              :aria-label="t('identity.external_parties.attach_placeholder')"
              class="party-accounts__picker"
              multiple
              remote
              clearable
              @search="searchUsers"
            />
            <XhButton variant="subtle" tone="brand" :disabled="accountsDrawer.picked.value.length === 0 || accountsDrawer.saving.value" @click="attachAccounts">
              <XhButtonLabel>{{ t('identity.external_parties.action_attach') }}</XhButtonLabel>
            </XhButton>
          </div>
          <XDataTable
            :columns="accountColumns"
            :data="accountsDrawer.accounts.value"
            row-key="id"
            :loading="accountsDrawer.loading.value"
            :empty-text="t('identity.external_parties.empty_accounts')"
          />
        </XhDrawerBody>
      </XhDrawerContent>
    </XhDrawerRoot>
  </SchemaPage>
</template>

<style scoped>
.party-accounts {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.party-accounts__tip {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.party-accounts__attach {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
}

.party-accounts__picker {
  flex: 1;
  min-inline-size: 0;
}
</style>
