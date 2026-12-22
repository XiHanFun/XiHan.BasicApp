<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { EmailConfigForm, EmailConfigRow } from './email-config'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSwitch } from '@xihan-ui/vue'
import { computed, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { renderTag, SchemaPage, XEditModal, XFieldLabel, XInput, XNumberInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { emailConfigs as emailConfigsApi } from '~/contracts'
import { errorText } from '~/utils'
import { enabledLabel, enabledOptions } from '../../labels'
import { emailConfigProblems, emailConfigResource, emptyEmailConfigForm, toCreateBody, toEmailConfigForm, toUpdateBody } from './email-config'

defineOptions({ name: 'NotificationEmailConfigsView' })

const { t } = useI18n()
const resource = emailConfigResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 重新取列表，保存、启停、设为缺省与删除成功后调用 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 行类型在 SchemaPage 边界放宽成 object，这里按本页的行类型取用 */
const asRow = (row: object) => row as EmailConfigRow
const statusOptions = computed<SelectOption[]>(() => enabledOptions(t))

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；可排序的只放后端白名单里的：排序、创建时间） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('notification.email_configs.columns.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('notification.email_configs.columns.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'code',
    title: t('notification.email_configs.columns.config_code'),
    dataType: 'string',
    minWidth: 140,
    order: 1,
  },
  {
    key: 'name',
    title: t('notification.email_configs.columns.config_name'),
    dataType: 'string',
    minWidth: 140,
    order: 2,
  },
  {
    key: 'smtpHost',
    title: t('notification.email_configs.columns.smtp_host'),
    dataType: 'string',
    minWidth: 160,
    order: 3,
  },
  {
    key: 'smtpPort',
    title: t('notification.email_configs.columns.smtp_port'),
    dataType: 'number',
    width: 90,
    order: 4,
  },
  {
    key: 'fromEmail',
    title: t('notification.email_configs.columns.from_email'),
    dataType: 'string',
    minWidth: 170,
    order: 5,
  },
  {
    key: 'fromName',
    title: t('notification.email_configs.columns.from_name'),
    dataType: 'string',
    minWidth: 120,
    order: 6,
  },
  {
    key: 'isDefault',
    title: t('notification.email_configs.columns.is_default'),
    dataType: 'enum',
    width: 90,
    order: 7,
    render: row => (asRow(row).isDefault
      ? renderTag(t('notification.email_configs.tag.default'), 'warning')
      : '-'),
  },
  {
    key: 'isEnabled',
    title: t('notification.email_configs.columns.status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    searchPlaceholder: t('notification.email_configs.columns.status_placeholder'),
    width: 90,
    order: 8,
    render: row => renderTag(enabledLabel(t, asRow(row).isEnabled), asRow(row).isEnabled
      ? 'success'
      : 'danger'),
  },
  {
    key: 'order',
    title: t('notification.email_configs.columns.sort'),
    dataType: 'number',
    sortable: true,
    width: 80,
    order: 9,
  },
  {
    key: 'createdAt',
    title: t('notification.email_configs.columns.created_time'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 10,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'notification.email-configs',
  pageName: t('notification.email_configs.title'),
  statusPermission: 'notification.email-configs.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('notification.email_configs.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'notification.email-configs.create',
    },
    {
      key: 'edit',
      title: t('notification.email_configs.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'notification.email-configs.update',
    },
    // 缺省配置不能停用也不能删除（后端拒绝），入口随之收起；停用的不能设为缺省
    {
      key: 'toggle',
      title: t('notification.email_configs.actions.toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => toggleConfirmText(asRow(row)),
      visible: row => !asRow(row).isDefault,
      permission: 'notification.email-configs.update',
    },
    {
      key: 'setDefault',
      title: t('notification.email_configs.actions.set_default'),
      scope: 'row',
      icon: 'lucide:star',
      confirm: true,
      confirmText: row => t('notification.email_configs.message.set_default_content', { name: asRow(row).name }),
      visible: row => !asRow(row).isDefault,
      disabled: row => !asRow(row).isEnabled,
      permission: 'notification.email-configs.update',
    },
    {
      key: 'delete',
      title: t('notification.email_configs.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => t('notification.email_configs.message.delete_content', { name: asRow(row).name }),
      visible: row => !asRow(row).isDefault,
      permission: 'notification.email-configs.delete',
    },
  ],
}))

/** 启停前的确认文案：按这行现在的状态问停用还是启用 */
function toggleConfirmText(row: EmailConfigRow): string {
  return row.isEnabled
    ? t('notification.email_configs.message.disable_content', { name: row.name })
    : t('notification.email_configs.message.enable_content', { name: row.name })
}

/** 分发页面与行操作；声明了 confirm 的 SchemaPage 已先问过，到这里就是确认过的 */
function onAction(payload: SchemaActionPayload) {
  // 新建是页面操作，不带行；其余都是行操作，没有行就不动
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      openCreate()
      break
    case 'edit':
      if (row)
        void openEdit(row)
      break
    case 'toggle':
      if (row)
        void toggleStatus(row)
      break
    case 'setDefault':
      if (row)
        void setDefault(row)
      break
    case 'delete':
      if (row)
        void removeRow(row)
      break
  }
}

// ── 新建 / 编辑 ─────────────────────────────────────────────────
const modalVisible = ref(false)
const submitting = ref(false)
/** 编辑的配置是否已存了密码：已存的留空即保留，占位提示随之改 */
const editingHasPassword = ref(false)
const form = reactive<EmailConfigForm>(emptyEmailConfigForm())
const modalTitle = computed(() => (form.id
  ? t('notification.email_configs.form.edit_title')
  : t('notification.email_configs.form.add_title')))
const passwordPlaceholder = computed(() => (form.id && editingHasPassword.value
  ? t('notification.email_configs.form.password_configured')
  : t('notification.email_configs.form.password_placeholder')))
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => emailConfigProblems(t, form),
  root: editFormId,
})

/** 打开新建弹窗：表单、密码占位与报错都回到初始 */
function openCreate() {
  Object.assign(form, emptyEmailConfigForm())
  editingHasPassword.value = false
  fieldErrors.clear()
  modalVisible.value = true
}

/** 打开编辑弹窗，按最新详情回填 */
async function openEdit(row: EmailConfigRow) {
  // 列表里的行可能已经过时，先取一份最新的；取不到就不开弹窗
  try {
    const current = await emailConfigsApi.get({ id: row.id })
    Object.assign(form, toEmailConfigForm(current))
    // 密码不回显，只知道存没存过，占位提示据此说明留空的含义
    editingHasPassword.value = current.hasPassword
    fieldErrors.clear()
    modalVisible.value = true
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.email_configs.message.load_detail_failed'))
  }
}

/** 保存：新建或整体修改，成功才关弹窗 */
async function onSubmit() {
  // 前端查出问题就停在这里，错误显示在字段下方
  if (!fieldErrors.check())
    return
  submitting.value = true
  try {
    // 有 ID 是编辑，没有是新建
    if (form.id)
      await emailConfigsApi.update(toUpdateBody({ ...form, id: form.id }))
    else
      await emailConfigsApi.create(toCreateBody(form))
    toast.success(t('notification.email_configs.message.save_success'))
    modalVisible.value = false
    reload()
  }
  catch (error) {
    // 后端拒绝时弹窗不关，填好的内容还在，改完可以再提交
    toast.danger(errorText(error) || t('notification.email_configs.message.save_failed'))
  }
  finally {
    submitting.value = false
  }
}

// ── 启停 / 设为缺省 / 删除 ──────────────────────────────────────
/** 切换启停；停用缺省配置会被后端拒绝 */
async function toggleStatus(row: EmailConfigRow) {
  try {
    // 没有单独的启停接口，资源里取最新一份、改掉启用状态再整体保存
    await resource.updateStatus?.(row.id, !row.isEnabled)
    toast.success(t('notification.email_configs.message.status_updated'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.email_configs.message.status_update_failed'))
  }
}

/** 设为本侧的缺省配置，原来的缺省由后端一并取消 */
async function setDefault(row: EmailConfigRow) {
  try {
    await emailConfigsApi.setDefault({ id: row.id })
    toast.success(t('notification.email_configs.message.set_default_success'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.email_configs.message.set_default_failed'))
  }
}

/** 删除一份配置 */
async function removeRow(row: EmailConfigRow) {
  // 批量接口逐项返回结果，被拒时资源把原因抛成错误，走下面的提示
  try {
    await resource.remove?.(row.id)
    toast.success(t('notification.email_configs.message.delete_success'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.email_configs.message.delete_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <XEditModal v-model:show="modalVisible" :title="modalTitle" :loading="submitting" :form-id="editFormId">
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="email-config-form" @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('code')" :required="!form.id">
          <XhFieldLabel>{{ t('notification.email_configs.form.config_code') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.code" name="code" clearable :max-length="64" :disabled="Boolean(form.id)" :placeholder="t('notification.email_configs.form.config_code_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('notification.email_configs.form.config_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.name" name="name" clearable :max-length="128" :placeholder="t('notification.email_configs.form.config_name_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('smtpHost')" required>
          <XhFieldLabel>{{ t('notification.email_configs.form.smtp_host') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.smtpHost" name="smtpHost" clearable :max-length="256" :placeholder="t('notification.email_configs.form.smtp_host_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('smtpHost') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('smtpPort')" required>
          <XhFieldLabel>{{ t('notification.email_configs.form.smtp_port') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.smtpPort" name="smtpPort" :min="1" :max="65535" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('smtpPort') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('fromEmail')" required>
          <XhFieldLabel>{{ t('notification.email_configs.form.from_email') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.fromEmail" name="fromEmail" clearable :max-length="256" autocomplete="off" :placeholder="t('notification.email_configs.form.from_email_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('fromEmail') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.email_configs.form.from_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.fromName" name="fromName" clearable :max-length="128" :placeholder="t('notification.email_configs.form.from_name_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.email_configs.form.user_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.userName" name="userName" clearable :max-length="256" autocomplete="off" :placeholder="t('notification.email_configs.form.user_name_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.email_configs.form.password') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.password" name="password" type="password" :max-length="512" autocomplete="new-password" :placeholder="passwordPlaceholder" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.email_configs.form.use_ssl') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.useSsl" name="useSsl" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.email_configs.form.accept_invalid_certificate') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.acceptInvalidCertificate" name="acceptInvalidCertificate" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.email_configs.form.sort') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.order" name="order" :min="0" :max="100000" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!form.id">
          <XFieldLabel :help="t('notification.email_configs.form.first_default_hint')">
            {{ t('notification.email_configs.form.is_enabled') }}
          </XFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.isEnabled" name="isEnabled" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('notification.email_configs.form.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" name="remark" clearable :max-length="500" :placeholder="t('notification.email_configs.form.remark_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>
