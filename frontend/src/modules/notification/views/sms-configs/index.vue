<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { SmsConfigForm, SmsConfigRow } from './sms-config'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SmsProvider } from '~/contracts'
import type { SelectOption } from '~/types'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSwitch } from '@xihan-ui/vue'
import { computed, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { renderTag, SchemaPage, XEditModal, XFieldLabel, XInput, XJsonInput, XNumberInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { SmsProvider as PROVIDERS, smsConfigs as smsConfigsApi } from '~/contracts'
import { errorText } from '~/utils'
import { enabledLabel, enabledOptions, smsProviderLabel } from '../../labels'
import { emptySmsConfigForm, needsSdkAppId, smsConfigProblems, smsConfigResource, toCreateBody, toSmsConfigForm, toUpdateBody } from './sms-config'

defineOptions({ name: 'NotificationSmsConfigsView' })

const { t } = useI18n()
const resource = smsConfigResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 重新取列表，保存、启停、设为缺省与删除成功后调用 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 行类型在 SchemaPage 边界放宽成 object，这里按本页的行类型取用 */
const asRow = (row: object) => row as SmsConfigRow
const providerOptions = computed<SelectOption[]>(() => PROVIDERS.map(provider => ({
  label: smsProviderLabel(t, provider),
  value: provider,
})))
const statusOptions = computed<SelectOption[]>(() => enabledOptions(t))
/** 模板映射的示例：JSON 不进文案（花括号与引号要转义），各区域同一份 */
const TEMPLATE_MAP_EXAMPLE = '{ "auth-sms-login-code": "SMS_123456789" }'

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；可排序的只放后端白名单里的：排序、创建时间） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('notification.sms_configs.columns.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('notification.sms_configs.columns.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'code',
    title: t('notification.sms_configs.columns.config_code'),
    dataType: 'string',
    minWidth: 140,
    order: 1,
  },
  {
    key: 'name',
    title: t('notification.sms_configs.columns.config_name'),
    dataType: 'string',
    minWidth: 140,
    order: 2,
  },
  {
    key: 'provider',
    title: t('notification.sms_configs.columns.provider'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    options: providerOptions.value,
    searchPlaceholder: t('notification.sms_configs.columns.provider_placeholder'),
    width: 110,
    order: 3,
    render: row => renderTag(smsProviderLabel(t, asRow(row).provider), 'info'),
  },
  {
    key: 'signName',
    title: t('notification.sms_configs.columns.sign_name'),
    dataType: 'string',
    minWidth: 120,
    order: 4,
  },
  {
    key: 'isDefault',
    title: t('notification.sms_configs.columns.is_default'),
    dataType: 'enum',
    width: 90,
    order: 5,
    render: row => (asRow(row).isDefault
      ? renderTag(t('notification.sms_configs.tag.default'), 'warning')
      : '-'),
  },
  {
    key: 'isEnabled',
    title: t('notification.sms_configs.columns.status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    searchPlaceholder: t('notification.sms_configs.columns.status_placeholder'),
    width: 90,
    order: 6,
    render: row => renderTag(enabledLabel(t, asRow(row).isEnabled), asRow(row).isEnabled
      ? 'success'
      : 'danger'),
  },
  {
    key: 'order',
    title: t('notification.sms_configs.columns.sort'),
    dataType: 'number',
    sortable: true,
    width: 80,
    order: 7,
  },
  {
    key: 'createdAt',
    title: t('notification.sms_configs.columns.created_time'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 8,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'notification.sms-configs',
  pageName: t('notification.sms_configs.title'),
  statusPermission: 'notification.sms-configs.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('notification.sms_configs.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'notification.sms-configs.create',
    },
    {
      key: 'edit',
      title: t('notification.sms_configs.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'notification.sms-configs.update',
    },
    // 缺省配置不能停用也不能删除（后端拒绝），入口随之收起；停用的不能设为缺省
    {
      key: 'toggle',
      title: t('notification.sms_configs.actions.toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => toggleConfirmText(asRow(row)),
      visible: row => !asRow(row).isDefault,
      permission: 'notification.sms-configs.update',
    },
    {
      key: 'setDefault',
      title: t('notification.sms_configs.actions.set_default'),
      scope: 'row',
      icon: 'lucide:star',
      confirm: true,
      confirmText: row => t('notification.sms_configs.message.set_default_content', { name: asRow(row).name }),
      visible: row => !asRow(row).isDefault,
      disabled: row => !asRow(row).isEnabled,
      permission: 'notification.sms-configs.update',
    },
    {
      key: 'delete',
      title: t('notification.sms_configs.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => t('notification.sms_configs.message.delete_content', { name: asRow(row).name }),
      visible: row => !asRow(row).isDefault,
      permission: 'notification.sms-configs.delete',
    },
  ],
}))

/** 启停前的确认文案：按这行现在的状态问停用还是启用 */
function toggleConfirmText(row: SmsConfigRow): string {
  return row.isEnabled
    ? t('notification.sms_configs.message.disable_content', { name: row.name })
    : t('notification.sms_configs.message.enable_content', { name: row.name })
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
/** 编辑的配置是否已存了访问密钥：已存的留空即保留，占位提示随之改 */
const editingHasSecret = ref(false)
const form = reactive<SmsConfigForm>(emptySmsConfigForm())
const modalTitle = computed(() => (form.id
  ? t('notification.sms_configs.form.edit_title')
  : t('notification.sms_configs.form.add_title')))
/** 选的是腾讯云：多出应用 ID 一栏 */
const tencent = computed(() => needsSdkAppId(form.provider))
const secretPlaceholder = computed(() => (form.id && editingHasSecret.value
  ? t('notification.sms_configs.form.secret_configured')
  : t('notification.sms_configs.form.secret_placeholder')))
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => smsConfigProblems(t, form, editingHasSecret.value),
  root: editFormId,
})

/** 打开新建弹窗：表单、密钥占位与报错都回到初始 */
function openCreate() {
  Object.assign(form, emptySmsConfigForm())
  editingHasSecret.value = false
  fieldErrors.clear()
  modalVisible.value = true
}

/** 打开编辑弹窗，按最新详情回填 */
async function openEdit(row: SmsConfigRow) {
  // 列表里的行可能已经过时，先取一份最新的；取不到就不开弹窗
  try {
    const current = await smsConfigsApi.get({ id: row.id })
    Object.assign(form, toSmsConfigForm(current))
    // 密钥不回显，只知道存没存过：存过的留空即保留，没存过的必填
    editingHasSecret.value = current.hasAccessKeySecret
    fieldErrors.clear()
    modalVisible.value = true
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.sms_configs.message.load_detail_failed'))
  }
}

/** 换服务商 */
function changeProvider(value: unknown) {
  form.provider = value as SmsProvider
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
      await smsConfigsApi.update(toUpdateBody({ ...form, id: form.id }))
    else
      await smsConfigsApi.create(toCreateBody(form))
    toast.success(t('notification.sms_configs.message.save_success'))
    modalVisible.value = false
    reload()
  }
  catch (error) {
    // 后端拒绝时弹窗不关，填好的内容还在，改完可以再提交
    toast.danger(errorText(error) || t('notification.sms_configs.message.save_failed'))
  }
  finally {
    submitting.value = false
  }
}

// ── 启停 / 设为缺省 / 删除 ──────────────────────────────────────
/** 切换启停；停用缺省配置会被后端拒绝 */
async function toggleStatus(row: SmsConfigRow) {
  try {
    // 没有单独的启停接口，资源里取最新一份、改掉启用状态再整体保存
    await resource.updateStatus?.(row.id, !row.isEnabled)
    toast.success(t('notification.sms_configs.message.status_updated'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.sms_configs.message.status_update_failed'))
  }
}

/** 设为本侧的缺省配置，原来的缺省由后端一并取消 */
async function setDefault(row: SmsConfigRow) {
  try {
    await smsConfigsApi.setDefault({ id: row.id })
    toast.success(t('notification.sms_configs.message.set_default_success'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.sms_configs.message.set_default_failed'))
  }
}

/** 删除一份配置 */
async function removeRow(row: SmsConfigRow) {
  // 批量接口逐项返回结果，被拒时资源把原因抛成错误，走下面的提示
  try {
    await resource.remove?.(row.id)
    toast.success(t('notification.sms_configs.message.delete_success'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.sms_configs.message.delete_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <XEditModal v-model:show="modalVisible" :title="modalTitle" :loading="submitting" :form-id="editFormId">
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="sms-config-form" @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('code')" :required="!form.id">
          <XhFieldLabel>{{ t('notification.sms_configs.form.config_code') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.code" name="code" clearable :max-length="64" :disabled="Boolean(form.id)" :placeholder="t('notification.sms_configs.form.config_code_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('notification.sms_configs.form.config_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.name" name="name" clearable :max-length="128" :placeholder="t('notification.sms_configs.form.config_name_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot required>
          <XhFieldLabel>{{ t('notification.sms_configs.form.provider') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect :value="form.provider" name="provider" :options="providerOptions" @update:value="changeProvider" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('signName')" required>
          <XhFieldLabel>{{ t('notification.sms_configs.form.sign_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.signName" name="signName" clearable :max-length="64" :placeholder="t('notification.sms_configs.form.sign_name_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('signName') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('accessKeyId')" required>
          <XhFieldLabel>{{ t('notification.sms_configs.form.access_key_id') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.accessKeyId" name="accessKeyId" clearable :max-length="256" autocomplete="off" :placeholder="t('notification.sms_configs.form.access_key_id_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('accessKeyId') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('accessKeySecret')" :required="!(form.id && editingHasSecret)">
          <XhFieldLabel>{{ t('notification.sms_configs.form.access_key_secret') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.accessKeySecret" name="accessKeySecret" type="password" :max-length="512" autocomplete="new-password" :placeholder="secretPlaceholder" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('accessKeySecret') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-if="tencent" :invalid="fieldErrors.invalid('sdkAppId')" required>
          <XhFieldLabel>{{ t('notification.sms_configs.form.sdk_app_id') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.sdkAppId" name="sdkAppId" clearable :max-length="64" :placeholder="t('notification.sms_configs.form.sdk_app_id_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('sdkAppId') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.sms_configs.form.region') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.region" name="region" clearable :max-length="64" :placeholder="tencent ? t('notification.sms_configs.form.region_placeholder_tencent') : t('notification.sms_configs.form.region_placeholder_aliyun')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('templateMap')" class="xh-span-2" @focusout="fieldErrors.reveal('templateMap')">
          <XFieldLabel :help="t('notification.sms_configs.form.template_map_hint')">
            {{ t('notification.sms_configs.form.template_map') }}
          </XFieldLabel>
          <XhFieldControl>
            <XJsonInput v-model:value="form.templateMap" name="templateMap" :placeholder="TEMPLATE_MAP_EXAMPLE" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('templateMap') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.sms_configs.form.sort') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.order" name="order" :min="0" :max="100000" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!form.id">
          <XFieldLabel :help="t('notification.sms_configs.form.first_default_hint')">
            {{ t('notification.sms_configs.form.is_enabled') }}
          </XFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.isEnabled" name="isEnabled" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('notification.sms_configs.form.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" name="remark" clearable :max-length="500" :placeholder="t('notification.sms_configs.form.remark_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>
