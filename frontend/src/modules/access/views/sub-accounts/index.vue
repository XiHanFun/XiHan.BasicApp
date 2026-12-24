<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { Tone } from '@xihan-ui/core'
import type { IssuedPassword, PermissionTreeNode, SubAccountRow, SubAccountStatus } from './use-sub-accounts'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import { XhButton, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { computed, h, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, renderCopyField, renderTag, SchemaPage, statusConfirmText, XEditModal, XFieldLabel, XInput, XTree } from '~/components'
import { dialog, runWithToast, toast, toastLoadFailed, useFieldErrors } from '~/composables'
import { subAccounts } from '~/contracts'
import { IP_ALLOW_LIST_MAX } from '~/utils'
import { passwordProblems, SUB_ACCOUNT_STATUSES, subAccountProblems, subAccountsResource, useSubAccountEditor, useSubAccountPassword } from './use-sub-accounts'

/** 子账号：外部主体的主账号给自己人开账号、勾权限 */
defineOptions({ name: 'AccessSubAccountsPage' })

const { t } = useI18n()
const resource = subAccountsResource()
const editor = useSubAccountEditor()
const passwordReset = useSubAccountPassword()
/** 弹窗的保存钮靠这些 id 关联到各自的表单，点它才会走整表提交 */
const editFormId = useId()
const resetFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const editErrors = useFieldErrors({
  validate: () => subAccountProblems(t, editor.form, editor.isEdit.value),
  root: editFormId,
})
const resetErrors = useFieldErrors({
  validate: () => passwordProblems(t, passwordReset.form),
  root: resetFormId,
})

/** SchemaPage 的行类型放宽过，回调里按本页的行类型取用 */
const asRow = (row: object) => row as SubAccountRow

/** 按当前查询条件重新取列表 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 状态的文案；状态值是契约字面量，文案键静态写出以便 i18n 门禁核对 */
function statusLabel(status: SubAccountStatus): string {
  switch (status) {
    case 'Locked': return t('access.sub_accounts.status.locked')
    case 'Disabled': return t('access.sub_accounts.status.disabled')
    default: return t('access.sub_accounts.status.active')
  }
}

/** 状态的语气：正常绿、锁定黄、停用红 */
function statusTone(status: SubAccountStatus): Tone {
  switch (status) {
    case 'Locked': return 'warning'
    case 'Disabled': return 'danger'
    default: return 'success'
  }
}

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('access.sub_accounts.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('access.sub_accounts.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'userName',
    title: t('access.sub_accounts.fields.user_name'),
    dataType: 'string',
    sortable: true,
    minWidth: 140,
    fixed: 'left',
    order: 1,
  },
  {
    key: 'displayName',
    title: t('access.sub_accounts.fields.display_name'),
    dataType: 'string',
    minWidth: 140,
    order: 2,
  },
  {
    key: 'status',
    title: t('access.sub_accounts.fields.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    options: SUB_ACCOUNT_STATUSES.map(status => ({
      label: statusLabel(status),
      value: status,
    })),
    width: 100,
    order: 3,
    render: row => renderTag(statusLabel(asRow(row).status), statusTone(asRow(row).status)),
  },
  {
    key: 'permissionCount',
    title: t('access.sub_accounts.fields.permission_count'),
    dataType: 'number',
    width: 100,
    order: 4,
  },
  {
    key: 'twoFactorEnabled',
    title: t('access.sub_accounts.fields.two_factor'),
    dataType: 'boolean',
    width: 110,
    order: 5,
    render: row => asRow(row).twoFactorEnabled
      ? renderTag(t('access.sub_accounts.two_factor_on'), 'success')
      : renderTag(t('access.sub_accounts.two_factor_off'), 'neutral'),
  },
  {
    key: 'loginIpAllowList',
    title: t('access.sub_accounts.fields.login_ip_allow_list'),
    dataType: 'string',
    minWidth: 180,
    order: 6,
    render: row => asRow(row).loginIpAllowList.join(', ') || t('access.sub_accounts.ip_unlimited'),
  },
  {
    key: 'lastLoginAt',
    title: t('access.sub_accounts.fields.last_login_at'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 7,
  },
  {
    key: 'createdAt',
    title: t('access.sub_accounts.fields.created_at'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 8,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'access.sub-accounts',
  pageName: t('access.sub_accounts.title'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('access.sub_accounts.add'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'access.sub-accounts.create',
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'access.sub-accounts.update',
    },
    // 管理员锁定的，主账号启停都不行，两个入口都不出
    {
      key: 'disable',
      title: t('access.sub_accounts.actions.disable'),
      scope: 'row',
      tone: 'warning',
      icon: 'lucide:ban',
      confirm: true,
      confirmText: row => statusConfirmText(t, true, asRow(row).displayName),
      visible: row => asRow(row).status === 'Active',
      permission: 'access.sub-accounts.update',
    },
    {
      key: 'enable',
      title: t('access.sub_accounts.actions.enable'),
      scope: 'row',
      icon: 'lucide:circle-check',
      confirm: true,
      confirmText: row => statusConfirmText(t, false, asRow(row).displayName),
      visible: row => asRow(row).status === 'Disabled',
      permission: 'access.sub-accounts.update',
    },
    {
      key: 'resetPassword',
      title: t('access.sub_accounts.actions.reset_password'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:key-square',
      permission: 'access.sub-accounts.reset-credentials',
    },
    // 没开双因素的没有可重置的
    {
      key: 'resetTwoFactor',
      title: t('access.sub_accounts.actions.reset_two_factor'),
      scope: 'row',
      tone: 'warning',
      icon: 'lucide:shield-off',
      confirm: true,
      confirmText: row => t('access.sub_accounts.confirm_reset_two_factor', { name: asRow(row).displayName }),
      visible: row => asRow(row).twoFactorEnabled,
      permission: 'access.sub-accounts.reset-credentials',
    },
  ],
}))

/** 按动作键分发；除新建外都要带着行才处理 */
function onAction(payload: SchemaActionPayload) {
  if (payload.key === 'create') {
    openEditor(null)
    return
  }
  if (!payload.row)
    return
  const row = asRow(payload.row)
  switch (payload.key) {
    case 'edit':
      openEditor(row.id)
      break
    case 'disable':
    case 'enable':
      void setStatus(row, payload.key === 'enable')
      break
    case 'resetPassword':
      resetErrors.clear()
      passwordReset.start(row)
      break
    case 'resetTwoFactor':
      void resetTwoFactor(row)
      break
  }
}

// ── 新建 / 编辑 ──
const editTitle = computed(() => editor.editing.value
  ? t('access.sub_accounts.edit_title', { name: editor.editing.value.userName })
  : t('access.sub_accounts.add'))

/** 打开弹窗；能勾的权限取不到就提示，弹窗不开 */
function openEditor(id: null | string) {
  editErrors.clear()
  editor.start(id).catch((error: unknown) => toastLoadFailed(error))
}

/** 权限节点的标签：改不了的后面注明原因 */
function renderPermission(node: Record<string, unknown>) {
  const { label, mark } = node as unknown as PermissionTreeNode
  if (!mark)
    return label
  return h('span', { class: 'inline-flex items-center gap-2' }, [
    label,
    mark === 'denied'
      ? renderTag(t('access.sub_accounts.permission_denied'), 'danger')
      : renderTag(t('access.sub_accounts.permission_inherited'), 'neutral'),
  ])
}

/** 密码只在这里显示一次，带复制钮 */
function showPassword(title: string, issued: IssuedPassword) {
  void dialog.success({
    title,
    okText: t('common.actions.close'),
    content: () => renderCopyField(issued.password, t('access.sub_accounts.password_content', { name: issued.displayName }), t('access.sub_accounts.copy_password')),
  })
}

/** 提交子账号弹窗，存好后刷新列表；新建的再把初始密码亮一次 */
async function onSubmitEditor() {
  // 没填对的报在字段下方，不发请求
  if (!editErrors.check())
    return
  try {
    const issued = await editor.submit()
    if (issued)
      showPassword(t('access.sub_accounts.created_title'), issued)
    else
      toast.success(t('common.messages.save_success'))
    reload()
  }
  catch (error) {
    // 被拒（用户名被占用、到了上限、权限冲突等）时弹窗留着，改了再提交
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
}

// ── 启停与重置 ──
/** 停用（会话下线、不能登录）或启用一个子账号 */
async function setStatus(row: SubAccountRow, isEnabled: boolean) {
  await runWithToast('status', () => subAccounts.setStatus({ id: row.id, isEnabled }), reload)
}

/** 重置双因素：清掉全部方式，此人下次只凭密码登录 */
async function resetTwoFactor(row: SubAccountRow) {
  try {
    await subAccounts.resetTwoFactor({ id: row.id })
    toast.success(t('access.sub_accounts.two_factor_reset'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}

/** 提交重置密码，成功后把新密码亮一次 */
async function onSubmitReset() {
  if (!resetErrors.check())
    return
  try {
    const issued = await passwordReset.submit()
    if (issued)
      showPassword(t('access.sub_accounts.reset_done_title'), issued)
  }
  catch (error) {
    // 被拒（如不合密码策略）时弹窗留着，换一个再提交
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <!-- 新建 / 编辑 -->
    <XEditModal
      v-model:show="editor.open.value"
      :title="editTitle"
      :width="720"
      :loading="editor.submitting.value"
      :form-id="editFormId"
    >
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="sub-account-form" @submit="onSubmitEditor">
        <XhFieldRoot :invalid="editErrors.invalid('userName')" :required="!editor.isEdit.value">
          <XFieldLabel :help="t('access.sub_accounts.user_name_help')">
            {{ t('access.sub_accounts.fields.user_name') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.userName" name="userName" autocomplete="off" :disabled="editor.isEdit.value" :max-length="64" />
          </XhFieldControl>
          <XhFieldErrorText>{{ editErrors.error('userName') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="editErrors.invalid('displayName')" required>
          <XhFieldLabel>{{ t('access.sub_accounts.fields.display_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.displayName" name="displayName" :max-length="64" />
          </XhFieldControl>
          <XhFieldErrorText>{{ editErrors.error('displayName') }}</XhFieldErrorText>
        </XhFieldRoot>
        <template v-if="!editor.isEdit.value">
          <XhFieldRoot class="xh-span-2" :invalid="editErrors.invalid('password')" required>
            <XFieldLabel :help="t('access.sub_accounts.password_help')">
              {{ t('access.sub_accounts.fields.password') }}
            </XFieldLabel>
            <XhFieldControl>
              <XInput v-model:value="editor.form.password" name="password" type="password" autocomplete="new-password" :max-length="128" />
            </XhFieldControl>
            <XhFieldErrorText>{{ editErrors.error('password') }}</XhFieldErrorText>
          </XhFieldRoot>
          <div class="xh-span-2">
            <XhButton type="button" variant="subtle" size="sm" @click="editor.regenerate()">
              <Icon icon="lucide:refresh-cw" width="14" height="14" />
              {{ t('access.sub_accounts.actions.generate_password') }}
            </XhButton>
          </div>
        </template>
        <XhFieldRoot class="xh-span-2">
          <XFieldLabel :help="t('access.sub_accounts.permissions_help')">
            {{ t('access.sub_accounts.fields.permissions') }}
          </XFieldLabel>
          <p v-if="editor.tree.value.length === 0" class="m-0 text-caption text-fg-muted">
            {{ t('access.sub_accounts.permissions_empty') }}
          </p>
          <XTree
            v-else
            v-model:selected-keys="editor.form.permissions"
            v-model:expanded-keys="editor.expanded.value"
            class="sub-account-permissions"
            data-testid="sub-account-permissions"
            variant="outline"
            :data="editor.tree.value"
            :render-label="renderPermission"
            :aria-label="t('access.sub_accounts.fields.permissions')"
            multiple
            cascade
          />
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2" :invalid="editErrors.invalid('loginIpAllowList')" @focusout="editErrors.reveal('loginIpAllowList')">
          <XFieldLabel :help="t('access.sub_accounts.login_ip_help', { max: IP_ALLOW_LIST_MAX })">
            {{ t('access.sub_accounts.fields.login_ip_allow_list') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.loginIpAllowList" name="loginIpAllowList" type="textarea" placeholder="192.168.1.1&#10;10.0.0.0/24" :autosize="{ minRows: 2, maxRows: 6 }" />
          </XhFieldControl>
          <XhFieldErrorText>{{ editErrors.error('loginIpAllowList') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('access.sub_accounts.fields.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.remark" name="remark" type="textarea" :rows="2" :max-length="500" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>

    <!-- 重置密码 -->
    <XEditModal
      v-model:show="passwordReset.open.value"
      :title="t('access.sub_accounts.reset_title', { name: passwordReset.target.value?.displayName ?? '' })"
      :width="480"
      :loading="passwordReset.submitting.value"
      :form-id="resetFormId"
      :save-text="t('access.sub_accounts.reset_confirm')"
      save-tone="danger"
    >
      <XhFormRoot :id="resetFormId" class="xh-edit-form-grid" data-testid="sub-account-password-form" @submit="onSubmitReset">
        <p class="xh-span-2 m-0 mb-2 text-caption text-fg-muted">
          {{ t('access.sub_accounts.reset_hint') }}
        </p>
        <XhFieldRoot class="xh-span-2" :invalid="resetErrors.invalid('newPassword')" required>
          <XhFieldLabel>{{ t('access.sub_accounts.fields.new_password') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="passwordReset.form.newPassword" name="newPassword" type="password" autocomplete="new-password" :max-length="128" />
          </XhFieldControl>
          <XhFieldErrorText>{{ resetErrors.error('newPassword') }}</XhFieldErrorText>
        </XhFieldRoot>
        <div class="xh-span-2">
          <XhButton type="button" variant="subtle" size="sm" @click="passwordReset.regenerate()">
            <Icon icon="lucide:refresh-cw" width="14" height="14" />
            {{ t('access.sub_accounts.actions.generate_password') }}
          </XhButton>
        </div>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>

<style scoped>
/* 比缺省限低一档：权限多时在框里滚动，不把弹窗撑长 */
.sub-account-permissions {
  --xh-tree-max-h: var(--xh-viewport-h-md);
}
</style>
