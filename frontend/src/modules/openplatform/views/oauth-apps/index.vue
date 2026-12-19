<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { OAuthAppForm, OAuthAppRow, OAuthAppSecret } from './oauth-app'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhButton, XhCheckboxGroupIndicator, XhCheckboxGroupItem, XhCheckboxGroupItemText, XhCheckboxGroupRoot, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerRoot, XhDrawerTitle, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFlex, XhFormRoot, XhSpinner, XhSwitch } from '@xihan-ui/vue'
import { computed, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, Icon, renderTag, SchemaPage, statusConfirmText, XEditModal, XIconButton, XInput, XNumberInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { oauthApps as oauthAppsApi } from '~/contracts'
import { copyToClipboard, formatDate } from '~/utils'
import SigningKeysDrawer from './components/SigningKeysDrawer.vue'
import {
  appTypeLabel,
  clientTypeLabel,
  clientTypeTone,
  emptyOAuthAppForm,
  enabledLabel,
  enabledOptions,
  errorText,
  formatSeconds,
  GRANT_TYPES,
  LIFETIME_RANGES,
  normalizeGrantTypes,
  normalizeScopes,
  OAUTH_APP_TYPES,
  OAUTH_CLIENT_TYPES,
  oauthAppProblems,
  oauthAppResource,
  ownerLabel,
  REQUIRED_GRANT_TYPE,
  REQUIRED_SCOPE,
  SCOPES,
  toCreateBody,
  toOAuthAppForm,
  toUpdateBody,
} from './oauth-app'

defineOptions({ name: 'OpenPlatformOAuthAppsView' })

const { t } = useI18n()
const resource = oauthAppResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 重新取应用列表，保存、启停与删除成功后调用 */
function reloadApp() {
  void schemaPageRef.value?.reload()
}

/** 行类型在 SchemaPage 边界放宽成 object，这里按本页的行类型取用 */
const asRow = (row: object) => row as OAuthAppRow
const statusOptions = computed<SelectOption[]>(() => enabledOptions(t))
const appTypeOptions = computed<SelectOption[]>(() => OAUTH_APP_TYPES.map(type => ({
  label: appTypeLabel(t, type),
  value: type,
})))
const clientTypeOptions = computed<SelectOption[]>(() => OAUTH_CLIENT_TYPES.map(type => ({
  label: clientTypeLabel(t, type),
  value: type,
})))
/** 授权确认的搜索选项：后端按 `skipConsent eq true / false` 精确匹配 */
const consentOptions = computed<SelectOption[]>(() => [
  {
    label: t('openplatform.oauth_apps.consent_skip'),
    value: 'true',
  },
  {
    label: t('openplatform.oauth_apps.consent_required'),
    value: 'false',
  },
])
/** 归属的搜索选项：后端按 `personal eq true / false` 区分用户在个人中心建的与平台建的 */
const ownerOptions = computed<SelectOption[]>(() => [
  {
    label: t('openplatform.oauth_apps.owner_platform'),
    value: 'false',
  },
  {
    label: t('openplatform.oauth_apps.owner_personal'),
    value: 'true',
  },
])

/** 空值显示成短横 */
function formatNullable(value: unknown) {
  return value === null || value === undefined || value === ''
    ? '-'
    : String(value)
}

/** 一组值用逗号连起来，没有就是短横 */
function formatList(values: readonly string[]) {
  return values.length > 0
    ? values.join(', ')
    : '-'
}

/** 时间按本地格式显示，没有就是短横 */
function formatNullableDate(value?: null | string) {
  return value
    ? formatDate(value)
    : '-'
}

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；可排序的只放后端白名单里的：名称、Client ID、访问令牌有效期、创建时间） ──
// 导出只取能按选项翻成文案的列：启用与授权确认是布尔值，导出器按字符串选项对不上
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('openplatform.oauth_apps.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('openplatform.oauth_apps.keyword_placeholder'),
    width: 250,
    order: 0,
  },
  {
    key: 'appName',
    title: t('openplatform.oauth_apps.app_name'),
    dataType: 'string',
    sortable: true,
    exportable: true,
    minWidth: 160,
    order: 1,
  },
  {
    key: 'clientId',
    title: t('openplatform.oauth_apps.client_id'),
    dataType: 'string',
    sortable: true,
    exportable: true,
    minWidth: 220,
    order: 2,
  },
  {
    key: 'appType',
    title: t('openplatform.oauth_apps.app_type'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    exportable: true,
    options: appTypeOptions.value,
    searchPlaceholder: t('openplatform.oauth_apps.app_type_placeholder'),
    minWidth: 110,
    order: 3,
    render: row => appTypeLabel(t, asRow(row).appType),
  },
  {
    key: 'clientType',
    title: t('openplatform.oauth_apps.client_type'),
    dataType: 'enum',
    searchable: true,
    exportable: true,
    options: clientTypeOptions.value,
    searchPlaceholder: t('openplatform.oauth_apps.client_type_placeholder'),
    width: 110,
    order: 4,
    render: row => renderTag(clientTypeLabel(t, asRow(row).clientType), clientTypeTone(asRow(row).clientType)),
  },
  {
    key: 'grantTypes',
    title: t('openplatform.oauth_apps.grant_types'),
    dataType: 'string',
    exportable: true,
    ellipsis: true,
    minWidth: 180,
    order: 5,
    render: row => formatList(asRow(row).grantTypes),
  },
  {
    key: 'scopes',
    title: t('openplatform.oauth_apps.scopes'),
    dataType: 'string',
    exportable: true,
    ellipsis: true,
    minWidth: 160,
    order: 6,
    render: row => formatList(asRow(row).scopes),
  },
  {
    key: 'accessTokenLifetime',
    title: t('openplatform.oauth_apps.access_token'),
    dataType: 'number',
    sortable: true,
    exportable: true,
    minWidth: 130,
    order: 7,
    render: row => formatSeconds(t, asRow(row).accessTokenLifetime),
  },
  {
    key: 'skipConsent',
    title: t('openplatform.oauth_apps.skip_consent'),
    dataType: 'enum',
    searchable: true,
    options: consentOptions.value,
    searchPlaceholder: t('openplatform.oauth_apps.skip_consent_placeholder'),
    width: 110,
    order: 8,
    render: row => renderTag(asRow(row).skipConsent
      ? t('openplatform.oauth_apps.tag_skip')
      : t('openplatform.oauth_apps.tag_confirm'), asRow(row).skipConsent
      ? 'warning'
      : 'neutral'),
  },
  {
    key: 'ownerUserName',
    title: t('openplatform.oauth_apps.owner'),
    dataType: 'string',
    exportable: true,
    minWidth: 120,
    order: 9,
    render: row => ownerLabel(t, asRow(row)),
  },
  {
    key: 'personal',
    title: t('openplatform.oauth_apps.owner'),
    dataType: 'enum',
    visible: false,
    searchable: true,
    options: ownerOptions.value,
    searchPlaceholder: t('openplatform.oauth_apps.owner_placeholder'),
    order: 10,
  },
  {
    key: 'isEnabled',
    title: t('openplatform.oauth_apps.status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    searchPlaceholder: t('openplatform.oauth_apps.status_placeholder'),
    width: 90,
    order: 11,
    render: row => renderTag(enabledLabel(t, asRow(row).isEnabled), asRow(row).isEnabled
      ? 'success'
      : 'danger'),
  },
  {
    key: 'createdAt',
    title: t('openplatform.oauth_apps.created_time'),
    dataType: 'datetime',
    sortable: true,
    exportable: true,
    minWidth: 170,
    order: 12,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'openplatform.oauth-apps',
  pageName: t('openplatform.oauth_apps.title'),
  exportPermission: 'openplatform.oauth-apps.read',
  batchRemovable: true,
  removePermission: 'openplatform.oauth-apps.delete',
  statusPermission: 'openplatform.oauth-apps.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('openplatform.oauth_apps.action_create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'openplatform.oauth-apps.create',
    },
    {
      key: 'signing-keys',
      title: t('openplatform.oauth_apps.action_signing_keys'),
      scope: 'page',
      icon: 'lucide:key-round',
      permission: 'openplatform.oauth-signing-keys.read',
    },
    {
      key: 'view',
      title: t('openplatform.oauth_apps.action_view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'edit',
      title: t('openplatform.oauth_apps.action_edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'openplatform.oauth-apps.update',
    },
    {
      key: 'toggle',
      title: t('openplatform.oauth_apps.action_toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).isEnabled, asRow(row).appName),
      permission: 'openplatform.oauth-apps.update',
    },
    // 公开客户端没有密钥（后端拒绝重置），不给入口
    {
      key: 'secret',
      title: t('openplatform.oauth_apps.action_secret'),
      scope: 'row',
      icon: 'lucide:key-square',
      tone: 'danger',
      confirm: true,
      confirmText: row => t('openplatform.oauth_apps.confirm_secret', { name: asRow(row).appName }),
      visible: row => asRow(row).clientType === 'Confidential',
      permission: 'openplatform.oauth-apps.update',
    },
    {
      key: 'delete',
      title: t('openplatform.oauth_apps.action_delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).appName),
      permission: 'openplatform.oauth-apps.delete',
    },
  ],
}))

// ── 签名密钥抽屉 ────────────────────────────────────────────────
const signingKeysVisible = ref(false)

// ── 行/页面操作分发 ─────────────────────────────────────────────
/** 分发页面与行操作；声明了 confirm 的 SchemaPage 已先问过，到这里就是确认过的 */
function onAction(payload: SchemaActionPayload) {
  // 新建与签名密钥是页面操作，不带行；其余都是行操作，没有行就不动
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      handleAdd()
      break
    case 'signing-keys':
      signingKeysVisible.value = true
      break
    case 'view':
      if (row)
        void handleView(row)
      break
    case 'edit':
      if (row)
        void handleEdit(row)
      break
    case 'toggle':
      if (row)
        void handleToggleStatus(row)
      break
    case 'secret':
      if (row)
        void handleRegenerateSecret(row)
      break
    case 'delete':
      if (row)
        void handleDelete(row)
      break
  }
}

// ── 详情抽屉 ────────────────────────────────────────────────────
const detailVisible = ref(false)
const detailLoading = ref(false)
const currentDetail = ref<OAuthAppRow | null>(null)

// ── 密钥抽屉 ────────────────────────────────────────────────────
const secretVisible = ref(false)
/** 刚生成的密钥；后端不再给第二次，关掉抽屉就看不到了 */
const currentSecret = ref<OAuthAppSecret | null>(null)

// ── 新增/编辑弹窗 ───────────────────────────────────────────────
const modalVisible = ref(false)
const submitLoading = ref(false)
const appForm = reactive<OAuthAppForm>(emptyOAuthAppForm())
const modalTitle = computed(() => (appForm.id
  ? t('openplatform.oauth_apps.modal_edit')
  : t('openplatform.oauth_apps.modal_add')))
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => oauthAppProblems(t, appForm),
  root: editFormId,
})

/** 打开详情抽屉并取最新的应用 */
async function handleView(row: OAuthAppRow) {
  detailVisible.value = true
  detailLoading.value = true
  // 先清掉上一个应用，加载中不会看到别的内容
  currentDetail.value = null
  try {
    currentDetail.value = await oauthAppsApi.get({ id: row.id })
  }
  catch (error) {
    currentDetail.value = null
    toast.danger(errorText(error) || t('openplatform.oauth_apps.msg_load_detail_failed'))
  }
  finally {
    detailLoading.value = false
  }
}

/** 打开新建弹窗，表单与报错回到初始 */
function handleAdd() {
  Object.assign(appForm, emptyOAuthAppForm())
  fieldErrors.clear()
  modalVisible.value = true
}

/** 打开编辑弹窗，按最新详情回填 */
async function handleEdit(row: OAuthAppRow) {
  // 列表里的行可能已经过时，先取一份最新的；取不到就不开弹窗
  try {
    const detail = await oauthAppsApi.get({ id: row.id })
    Object.assign(appForm, toOAuthAppForm(detail))
    fieldErrors.clear()
    modalVisible.value = true
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.oauth_apps.msg_load_app_detail_failed'))
  }
}

/** 勾选授权类型 / 范围：授权码与 openid 总在内 */
function changeGrantTypes(value: string[]) {
  appForm.grantTypes = normalizeGrantTypes(value)
}

/** 勾选授权范围，openid 去不掉 */
function changeScopes(value: string[]) {
  appForm.scopes = normalizeScopes(value)
}

/** 保存应用：新建或整体修改，成功才关弹窗 */
async function handleSubmit() {
  // 前端查出问题就停在这里，错误显示在字段下方
  if (!fieldErrors.check())
    return
  submitLoading.value = true
  try {
    // 有 ID 是编辑，没有是新建
    if (appForm.id) {
      await oauthAppsApi.update(toUpdateBody({ ...appForm, id: appForm.id }))
      toast.success(t('openplatform.oauth_apps.msg_save_success'))
    }
    else {
      // 新增成功返回客户端密钥，弹出密钥抽屉（仅显示一次；公开客户端没有密钥，只给 Client ID）
      currentSecret.value = await oauthAppsApi.create(toCreateBody(appForm))
      toast.success(t('openplatform.oauth_apps.msg_save_success'))
      secretVisible.value = true
    }
    modalVisible.value = false
    reloadApp()
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.oauth_apps.msg_save_failed'))
  }
  finally {
    submitLoading.value = false
  }
}

/** 重置客户端密钥并弹出新的；旧密钥立即失效，接入方要换上 */
async function handleRegenerateSecret(row: OAuthAppRow) {
  try {
    currentSecret.value = await oauthAppsApi.resetSecret({ id: row.id })
    secretVisible.value = true
    toast.success(t('openplatform.oauth_apps.msg_secret_regenerated'))
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.oauth_apps.msg_secret_regenerate_failed'))
  }
}

/** 复制一段文本；浏览器可能不许写剪贴板，两种结果都提示 */
function copyText(text: string, successMessage: string) {
  void copyToClipboard(text).then((copied) => {
    if (copied)
      toast.success(successMessage)
    else
      toast.danger(t('openplatform.oauth_apps.msg_copy_failed'))
  })
}

/** 复制 Client ID */
function copyClientId() {
  if (currentSecret.value)
    copyText(currentSecret.value.clientId, t('openplatform.oauth_apps.msg_client_id_copied'))
}

/** 复制客户端密钥；公开客户端没有密钥，不动 */
function copySecret() {
  if (currentSecret.value?.clientSecret)
    copyText(currentSecret.value.clientSecret, t('openplatform.oauth_apps.msg_secret_copied'))
}

/** 切换应用的启停 */
async function handleToggleStatus(row: OAuthAppRow) {
  const enabled = !row.isEnabled
  try {
    // 没有单独的启停接口，资源里取最新一份、改掉启用状态再整体保存
    await resource.updateStatus?.(row.id, enabled)
    toast.success(enabled
      ? t('openplatform.oauth_apps.msg_app_enabled')
      : t('openplatform.oauth_apps.msg_app_disabled'))
    reloadApp()
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.oauth_apps.msg_update_status_failed'))
  }
}

/** 删除一个应用 */
async function handleDelete(row: OAuthAppRow) {
  // 批量接口逐项返回结果，被拒时资源把原因抛成错误，走下面的提示
  try {
    await resource.remove?.(row.id)
    toast.success(t('openplatform.oauth_apps.msg_app_deleted'))
    reloadApp()
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.oauth_apps.msg_delete_failed'))
  }
}
</script>

<template>
  <SchemaPage
    ref="schemaPageRef"
    :schema="schema"
    @action="onAction"
  >
    <!-- 详情抽屉 -->
    <XhDrawerRoot v-model:open="detailVisible" placement="right">
      <XhDrawerContent class="w-2xl">
        <XhDrawerTitle>{{ t('openplatform.oauth_apps.detail_title') }}</XhDrawerTitle>
        <XhDrawerCloseTrigger />
        <div class="xh-loading-stage" :class="{ 'is-loading': detailLoading }">
          <div class="xh-loading-stage__veil">
            <XhSpinner />
          </div>
          <XhEmptyStateRoot v-if="!detailLoading && !currentDetail" class="xh-detail-empty">
            <XhEmptyStateIndicator>
              <Icon icon="lucide:inbox" width="28" />
            </XhEmptyStateIndicator>
            <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
            <XhEmptyStateDescription>{{ t('openplatform.oauth_apps.detail_empty') }}</XhEmptyStateDescription>
          </XhEmptyStateRoot>
          <div v-else-if="currentDetail" class="xh-scroll-area max-h-[calc(100vh-(--spacing(51)))]">
            <XhDescriptionsRoot :columns="1" variant="outline" size="sm">
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_app_name') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ currentDetail.appName }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_app_description') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatNullable(currentDetail.appDescription) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_client_id') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ currentDetail.clientId }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_client_type') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ clientTypeLabel(t, currentDetail.clientType) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_app_type') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ appTypeLabel(t, currentDetail.appType) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_grant_types') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatList(currentDetail.grantTypes) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_scopes') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatList(currentDetail.scopes) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_redirect_uris') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatList(currentDetail.redirectUris) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_homepage') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatNullable(currentDetail.homepage) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_logo') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatNullable(currentDetail.logo) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_access_token_lifetime') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatSeconds(t, currentDetail.accessTokenLifetime) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_refresh_token_lifetime') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatSeconds(t, currentDetail.refreshTokenLifetime) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_authorization_code_lifetime') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatSeconds(t, currentDetail.authorizationCodeLifetime) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_skip_consent') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ currentDetail.skipConsent ? t('openplatform.oauth_apps.detail_skip_consent_yes') : t('openplatform.oauth_apps.detail_skip_consent_no') }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_owner') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ ownerLabel(t, currentDetail) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_status') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ enabledLabel(t, currentDetail.isEnabled) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_remark') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatNullable(currentDetail.remark) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_created_time') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatNullableDate(currentDetail.createdAt) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.detail_modified_time') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  {{ formatNullableDate(currentDetail.modifiedAt) }}
                </XhDescriptionsValue>
              </XhDescriptionsItem>
            </XhDescriptionsRoot>
          </div>
        </div>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 新增/编辑弹窗 -->
    <XEditModal
      v-model:show="modalVisible"
      :title="modalTitle"
      :loading="submitLoading"
      :form-id="editFormId"
    >
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="oauth-app-form" @submit="handleSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('appName')" required>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_app_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="appForm.appName" name="appName" clearable :max-length="100" :placeholder="t('openplatform.oauth_apps.form_app_name_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('appName') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-if="!appForm.id" :invalid="fieldErrors.invalid('clientId')">
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_client_id') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="appForm.clientId" name="clientId" clearable :max-length="100" autocomplete="off" :placeholder="t('openplatform.oauth_apps.form_client_id_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('clientId') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-else>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_client_id') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="appForm.clientId" name="clientId" disabled />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!appForm.id" required>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_client_type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="appForm.clientType" name="clientType" :options="clientTypeOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!appForm.id" required>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_app_type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="appForm.appType" name="appType" :options="appTypeOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2" required>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_grant_types') }}</XhFieldLabel>
          <XhFieldControl>
            <XhCheckboxGroupRoot class="oauth-app-picker" orientation="horizontal" name="grantTypes" :value="appForm.grantTypes" @update:value="changeGrantTypes">
              <XhCheckboxGroupItem v-for="grantType in GRANT_TYPES" :key="grantType" :value="grantType" :disabled="grantType === REQUIRED_GRANT_TYPE">
                <XhCheckboxGroupIndicator />
                <XhCheckboxGroupItemText>{{ grantType }}</XhCheckboxGroupItemText>
              </XhCheckboxGroupItem>
            </XhCheckboxGroupRoot>
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2" required>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_scopes') }}</XhFieldLabel>
          <XhFieldControl>
            <XhCheckboxGroupRoot class="oauth-app-picker" orientation="horizontal" name="scopes" :value="appForm.scopes" @update:value="changeScopes">
              <XhCheckboxGroupItem v-for="scope in SCOPES" :key="scope" :value="scope" :disabled="scope === REQUIRED_SCOPE">
                <XhCheckboxGroupIndicator />
                <XhCheckboxGroupItemText>{{ scope }}</XhCheckboxGroupItemText>
              </XhCheckboxGroupItem>
            </XhCheckboxGroupRoot>
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('redirectUris')" class="xh-span-2" required>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_redirect_uris') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="appForm.redirectUris" name="redirectUris" type="textarea" :rows="3" :placeholder="t('openplatform.oauth_apps.form_redirect_uris_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('redirectUris') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_homepage') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="appForm.homepage" name="homepage" clearable :max-length="500" :placeholder="t('openplatform.oauth_apps.form_homepage_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_logo') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="appForm.logo" name="logo" clearable :max-length="500" :placeholder="t('openplatform.oauth_apps.form_logo_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('accessTokenLifetime')" required>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_access_token_lifetime') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="appForm.accessTokenLifetime" name="accessTokenLifetime" :precision="0" :min="LIFETIME_RANGES.accessTokenLifetime.min" :max="LIFETIME_RANGES.accessTokenLifetime.max" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('accessTokenLifetime') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('refreshTokenLifetime')" required>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_refresh_token_lifetime') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="appForm.refreshTokenLifetime" name="refreshTokenLifetime" :precision="0" :min="LIFETIME_RANGES.refreshTokenLifetime.min" :max="LIFETIME_RANGES.refreshTokenLifetime.max" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('refreshTokenLifetime') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('authorizationCodeLifetime')" required>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_authorization_code_lifetime') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="appForm.authorizationCodeLifetime" name="authorizationCodeLifetime" :precision="0" :min="LIFETIME_RANGES.authorizationCodeLifetime.min" :max="LIFETIME_RANGES.authorizationCodeLifetime.max" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('authorizationCodeLifetime') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_skip_consent') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="appForm.skipConsent" name="skipConsent" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!appForm.id">
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_status') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="appForm.isEnabled" name="isEnabled" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_app_description') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="appForm.appDescription"
              name="appDescription"
              clearable
              :max-length="500"
              :placeholder="t('openplatform.oauth_apps.form_app_description_placeholder')"
              :rows="2"
              type="textarea"
            />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('openplatform.oauth_apps.form_remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="appForm.remark"
              name="remark"
              clearable
              :max-length="500"
              :placeholder="t('openplatform.oauth_apps.form_remark_placeholder')"
              :rows="2"
              type="textarea"
            />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>

    <!-- 密钥抽屉 -->
    <XhDrawerRoot v-model:open="secretVisible" placement="right">
      <XhDrawerContent class="w-lg">
        <XhDrawerTitle>{{ t('openplatform.oauth_apps.secret_title') }}</XhDrawerTitle>
        <XhDrawerCloseTrigger />
        <XhFlex v-if="currentSecret" orientation="vertical" gap="md">
          <XhDescriptionsRoot :columns="1" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.secret_client_id') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <div class="flex items-center gap-1">
                  <span class="font-mono text-sm break-all">{{ currentSecret.clientId }}</span>
                  <XIconButton icon="lucide:copy" :label="t('common.actions.copy')" @click="copyClientId" />
                </div>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="currentSecret.clientSecret">
              <XhDescriptionsLabel>{{ t('openplatform.oauth_apps.secret_client_secret') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <div class="p-3 font-mono text-sm break-all bg-muted rounded">
                  {{ currentSecret.clientSecret }}
                </div>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
          <div class="mt-2 text-caption text-fg-muted">
            {{ currentSecret.clientSecret ? t('openplatform.oauth_apps.secret_tip') : t('openplatform.oauth_apps.secret_public_tip') }}
          </div>
          <XhButton v-if="currentSecret.clientSecret" full-width variant="solid" tone="brand" @click="copySecret">
            <span><Icon icon="lucide:copy" /></span>
            {{ t('openplatform.oauth_apps.secret_copy') }}
          </XhButton>
          <XhButton variant="subtle" full-width @click="secretVisible = false">
            {{ t('openplatform.oauth_apps.secret_close') }}
          </XhButton>
        </XhFlex>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 签名密钥抽屉 -->
    <SigningKeysDrawer v-model:open="signingKeysVisible" />
  </SchemaPage>
</template>

<style scoped>
.xh-detail-empty {
  padding-block: var(--xh-space-8);
}

.oauth-app-picker {
  --xh-checkbox-group-gap: var(--xh-space-3);
}
</style>
