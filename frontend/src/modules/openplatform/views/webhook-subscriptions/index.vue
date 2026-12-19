<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { WebhookEventType, WebhookSubscriptionForm, WebhookSubscriptionRow, WebhookSubscriptionSecret } from './webhook-subscription'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import { XhButton, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFlex, XhFormRoot, XhSpinner, XhSwitch } from '@xihan-ui/vue'
import { computed, onMounted, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, Icon, renderTag, SchemaPage, statusConfirmText, XCombobox, XEditModal, XFieldLabel, XIconButton, XInput, XNumberInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { webhookSubscriptions } from '~/contracts'
import { useAuthStore } from '~/stores'
import { copyToClipboard, formatDate, webhookEventLabels } from '~/utils'
import {
  emptyWebhookSubscriptionForm,
  errorText,
  eventTypeOptions,
  FAILURE_THRESHOLD_RANGE,
  failuresText,
  MAX_URL_LENGTH,
  renderEventTypes,
  statusLabel,
  statusOptions,
  statusTone,
  toCreateBody,
  toUpdateBody,
  toWebhookSubscriptionForm,
  useOwnerOptions,
  webhookSubscriptionProblems,
  webhookSubscriptionResource,
} from './webhook-subscription'

/**
 * Webhook 订阅：本侧把公开事件推给哪些地址
 * 订阅方在个人中心建的也在这里；签名密钥只在新建与重置时显示一次
 */
defineOptions({ name: 'OpenPlatformWebhookSubscriptionsView' })

const { t } = useI18n()
const auth = useAuthStore()
const resource = webhookSubscriptionResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 重新取列表，保存、启停与删除成功后调用 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 行类型在 SchemaPage 边界放宽成 object，这里按本页的行类型取用 */
const asRow = (row: object) => row as WebhookSubscriptionRow

/** 可订阅的事件：新建、编辑与按事件筛选共用 */
const eventTypes = ref<WebhookEventType[]>([])
const eventOptions = computed(() => eventTypeOptions(eventTypes.value))

/** 取可订阅的事件，进页面取一次；失败只提示，列表照常可看 */
async function loadEventTypes() {
  try {
    eventTypes.value = (await webhookSubscriptions.eventTypes({})).items
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.webhook_subscriptions.msg_load_event_types_failed'))
  }
}

onMounted(loadEventTypes)

/** 空值显示成短横 */
function formatNullable(value: unknown) {
  return value === null || value === undefined || value === ''
    ? '-'
    : String(value)
}

/** 时间按本地格式显示，没有就是短横 */
function formatNullableDate(value?: null | string) {
  return value
    ? formatDate(value)
    : '-'
}

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('openplatform.webhook_subscriptions.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('openplatform.webhook_subscriptions.keyword_placeholder'),
    width: 220,
    order: 0,
  },
  {
    key: 'name',
    title: t('openplatform.webhook_subscriptions.name'),
    dataType: 'string',
    sortable: true,
    exportable: true,
    minWidth: 150,
    order: 1,
  },
  {
    key: 'url',
    title: t('openplatform.webhook_subscriptions.url'),
    dataType: 'string',
    ellipsis: true,
    exportable: true,
    minWidth: 240,
    order: 2,
  },
  {
    key: 'eventTypes',
    title: t('openplatform.webhook_subscriptions.event_types'),
    dataType: 'string',
    ellipsis: true,
    exportable: true,
    minWidth: 240,
    order: 3,
    render: row => renderEventTypes(asRow(row).eventTypes, eventTypes.value),
  },
  {
    key: 'eventType',
    title: t('openplatform.webhook_subscriptions.event_type'),
    dataType: 'enum',
    visible: false,
    searchable: true,
    options: eventOptions.value,
    searchPlaceholder: t('openplatform.webhook_subscriptions.event_type'),
    order: 4,
  },
  {
    key: 'status',
    title: t('openplatform.webhook_subscriptions.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    options: statusOptions(t),
    searchPlaceholder: t('openplatform.webhook_subscriptions.status'),
    exportable: true,
    width: 110,
    order: 5,
    render: row => renderTag(statusLabel(t, asRow(row).status), statusTone(asRow(row).status)),
  },
  {
    key: 'consecutiveFailures',
    title: t('openplatform.webhook_subscriptions.failures'),
    dataType: 'string',
    width: 120,
    order: 6,
    render: row => failuresText(asRow(row)),
  },
  {
    key: 'userName',
    title: t('openplatform.webhook_subscriptions.owner'),
    dataType: 'string',
    exportable: true,
    minWidth: 120,
    order: 7,
  },
  {
    key: 'autoDisabledAt',
    title: t('openplatform.webhook_subscriptions.auto_disabled_at'),
    dataType: 'datetime',
    visible: false,
    exportable: true,
    minWidth: 170,
    order: 8,
  },
  {
    key: 'createdAt',
    title: t('openplatform.webhook_subscriptions.created_at'),
    dataType: 'datetime',
    sortable: true,
    exportable: true,
    minWidth: 170,
    order: 9,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'openplatform.webhook-subscriptions',
  pageName: t('openplatform.webhook_subscriptions.title'),
  exportPermission: 'openplatform.webhook-subscriptions.read',
  batchRemovable: true,
  removePermission: 'openplatform.webhook-subscriptions.delete',
  statusPermission: 'openplatform.webhook-subscriptions.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('openplatform.webhook_subscriptions.action_create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'openplatform.webhook-subscriptions.create',
    },
    {
      key: 'view',
      title: t('openplatform.webhook_subscriptions.action_view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'edit',
      title: t('openplatform.webhook_subscriptions.action_edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'openplatform.webhook-subscriptions.update',
    },
    {
      key: 'toggle',
      title: t('openplatform.webhook_subscriptions.action_toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).status === 'Enabled', asRow(row).name),
      permission: 'openplatform.webhook-subscriptions.update',
    },
    {
      key: 'secret',
      title: t('openplatform.webhook_subscriptions.action_secret'),
      scope: 'row',
      icon: 'lucide:key-square',
      tone: 'danger',
      confirm: true,
      confirmText: row => t('openplatform.webhook_subscriptions.confirm_secret', { name: asRow(row).name }),
      permission: 'openplatform.webhook-subscriptions.update',
    },
    {
      key: 'delete',
      title: t('openplatform.webhook_subscriptions.action_delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).name),
      permission: 'openplatform.webhook-subscriptions.delete',
    },
  ],
}))

/** 分发页面与行操作；声明了 confirm 的 SchemaPage 已先问过，到这里就是确认过的 */
function onAction(payload: SchemaActionPayload) {
  // 新建是页面操作，不带行；其余都是行操作，没有行就不动
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      handleAdd()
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
        void handleResetSecret(row)
      break
    case 'delete':
      if (row)
        void handleDelete(row)
      break
  }
}

// 详情抽屉
const detailVisible = ref(false)
const detailLoading = ref(false)
const currentDetail = ref<WebhookSubscriptionRow | null>(null)
/** 详情里的事件：名称下面带主题 */
const detailEvents = computed(() => currentDetail.value
  ? webhookEventLabels(currentDetail.value.eventTypes, eventTypes.value)
  : [])

// 一次性的签名密钥
const secretVisible = ref(false)
const currentSecret = ref<WebhookSubscriptionSecret | null>(null)

// 新建 / 编辑弹窗
const modalVisible = ref(false)
const submitLoading = ref(false)
const form = reactive<WebhookSubscriptionForm>(emptyWebhookSubscriptionForm())
const modalTitle = computed(() => (form.id
  ? t('openplatform.webhook_subscriptions.modal_edit')
  : t('openplatform.webhook_subscriptions.modal_add')))
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => webhookSubscriptionProblems(t, form),
  root: editFormId,
})

/** 新建时可以把订阅交给本侧的另一个账号；检索账号要能读用户，读不了就只能建给自己 */
const canPickOwner = computed(() => auth.can('identity.users.read'))
const owner = useOwnerOptions(() => auth.tenantId === null, () => form.userId)

/** 按关键字检索所属账号，失败只提示 */
function onSearchOwners(keyword: string) {
  owner.search(keyword).catch((error: unknown) => toast.danger(errorText(error) || t('openplatform.webhook_subscriptions.msg_load_owners_failed')))
}

/** 打开详情抽屉并取最新的订阅 */
async function handleView(row: WebhookSubscriptionRow) {
  detailVisible.value = true
  detailLoading.value = true
  // 先清掉上一条，加载中不会看到别的订阅
  currentDetail.value = null
  try {
    currentDetail.value = await webhookSubscriptions.get({ id: row.id })
  }
  catch (error) {
    // 取不到就把抽屉收掉，不留一个空的
    detailVisible.value = false
    toast.danger(errorText(error) || t('openplatform.webhook_subscriptions.msg_load_failed'))
  }
  finally {
    detailLoading.value = false
  }
}

/** 打开新建弹窗，表单、报错与账号候选回到初始 */
function handleAdd() {
  Object.assign(form, emptyWebhookSubscriptionForm())
  fieldErrors.clear()
  owner.reset()
  modalVisible.value = true
  // 能选所属账号时先带出第一批候选，不用先输入
  if (canPickOwner.value)
    onSearchOwners('')
}

/** 打开编辑弹窗，按最新详情回填；取不到就不开 */
async function handleEdit(row: WebhookSubscriptionRow) {
  try {
    Object.assign(form, toWebhookSubscriptionForm(await webhookSubscriptions.get({ id: row.id })))
    fieldErrors.clear()
    modalVisible.value = true
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.webhook_subscriptions.msg_load_failed'))
  }
}

/** 保存订阅：新建或整体修改，成功才关弹窗 */
async function handleSubmit() {
  // 前端查出问题就停在这里，错误显示在字段下方
  if (!fieldErrors.check())
    return
  submitLoading.value = true
  try {
    // 有 ID 是编辑，密钥不变；没有是新建
    if (form.id) {
      await webhookSubscriptions.update(toUpdateBody({ ...form, id: form.id }))
    }
    else {
      // 新建成功返回签名密钥，弹出密钥抽屉（只显示这一次）
      currentSecret.value = await webhookSubscriptions.create(toCreateBody(form))
      secretVisible.value = true
    }
    toast.success(t('openplatform.webhook_subscriptions.msg_save_success'))
    modalVisible.value = false
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.webhook_subscriptions.msg_save_failed'))
  }
  finally {
    submitLoading.value = false
  }
}

/** 重置签名密钥并弹出新的；旧密钥立即不再用于签名，接收方要换上 */
async function handleResetSecret(row: WebhookSubscriptionRow) {
  try {
    currentSecret.value = await webhookSubscriptions.resetSecret({ id: row.id })
    secretVisible.value = true
    toast.success(t('openplatform.webhook_subscriptions.msg_secret_reset'))
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.webhook_subscriptions.msg_secret_reset_failed'))
  }
}

/** 复制签名密钥 */
function copySecret() {
  const secret = currentSecret.value?.secret
  if (!secret)
    return
  void copyToClipboard(secret).then((copied) => {
    // 浏览器可能不许写剪贴板，两种结果都提示
    if (copied)
      toast.success(t('openplatform.webhook_subscriptions.msg_secret_copied'))
    else
      toast.danger(t('openplatform.webhook_subscriptions.msg_copy_failed'))
  })
}

/** 切换启停 */
async function handleToggleStatus(row: WebhookSubscriptionRow) {
  // 手动停用与连续失败自动停用的都从这里恢复，启用时后端把连续失败清零
  const enabled = row.status !== 'Enabled'
  try {
    await resource.updateStatus?.(row.id, enabled)
    toast.success(enabled
      ? t('openplatform.webhook_subscriptions.msg_enabled')
      : t('openplatform.webhook_subscriptions.msg_disabled'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.webhook_subscriptions.msg_update_status_failed'))
  }
}

/** 删除一条订阅 */
async function handleDelete(row: WebhookSubscriptionRow) {
  // 批量接口逐项返回结果，被拒时资源把原因抛成错误，走下面的提示
  try {
    await resource.remove?.(row.id)
    toast.success(t('openplatform.webhook_subscriptions.msg_deleted'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('openplatform.webhook_subscriptions.msg_delete_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <!-- 详情抽屉 -->
    <XhDrawerRoot v-model:open="detailVisible" placement="right">
      <XhDrawerContent class="w-2xl">
        <XhDrawerTitle>{{ t('openplatform.webhook_subscriptions.detail_title') }}</XhDrawerTitle>
        <XhDrawerCloseTrigger />
        <div class="xh-loading-stage" :class="{ 'is-loading': detailLoading }">
          <div class="xh-loading-stage__veil">
            <XhSpinner />
          </div>
          <XhDescriptionsRoot v-if="currentDetail" :columns="1" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.name') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.name }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.url') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <span class="subscription-detail__mono">{{ currentDetail.url }}</span>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.event_types') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <div v-for="event in detailEvents" :key="event.type" class="subscription-detail__event">
                  <span>{{ event.name }}</span>
                  <span v-if="event.named" class="subscription-detail__mono subscription-detail__topic">{{ event.type }}</span>
                </div>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.status') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ statusLabel(t, currentDetail.status) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.success_text') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.successText || t('openplatform.webhook_subscriptions.success_by_status') }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.failures') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ failuresText(currentDetail) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.auto_disabled_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatNullableDate(currentDetail.autoDisabledAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.owner') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatNullable(currentDetail.userName) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.remark') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatNullable(currentDetail.remark) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.created_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatNullableDate(currentDetail.createdAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.modified_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatNullableDate(currentDetail.modifiedAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
        </div>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 新建 / 编辑弹窗 -->
    <XEditModal v-model:show="modalVisible" :title="modalTitle" :loading="submitLoading" :form-id="editFormId">
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" novalidate data-testid="webhook-subscription-form" @submit="handleSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('openplatform.webhook_subscriptions.name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.name" name="name" clearable :max-length="100" :placeholder="t('openplatform.webhook_subscriptions.name_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('failureThreshold')" required>
          <XFieldLabel :help="t('openplatform.webhook_subscriptions.help_failure_threshold')">
            {{ t('openplatform.webhook_subscriptions.failure_threshold') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.failureThreshold" name="failureThreshold" :precision="0" :min="FAILURE_THRESHOLD_RANGE.min" :max="FAILURE_THRESHOLD_RANGE.max" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('failureThreshold') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('url')" class="xh-span-2" required>
          <XFieldLabel :help="t('openplatform.webhook_subscriptions.help_url')">
            {{ t('openplatform.webhook_subscriptions.url') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.url" name="url" clearable :max-length="MAX_URL_LENGTH" autocomplete="off" placeholder="https://example.com/webhooks" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('url') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('eventTypes')" class="xh-span-2" required>
          <XFieldLabel :help="t('openplatform.webhook_subscriptions.help_event_types')">
            {{ t('openplatform.webhook_subscriptions.event_types') }}
          </XFieldLabel>
          <XhFieldControl>
            <XCombobox v-model:value="form.eventTypes" name="eventTypes" multiple clearable :options="eventOptions" :placeholder="t('openplatform.webhook_subscriptions.event_types_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('eventTypes') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-if="!form.id && canPickOwner" class="xh-span-2">
          <XFieldLabel :help="t('openplatform.webhook_subscriptions.help_owner')">
            {{ t('openplatform.webhook_subscriptions.owner') }}
          </XFieldLabel>
          <XhFieldControl>
            <XCombobox
              v-model:value="form.userId"
              name="userId"
              remote
              clearable
              :options="owner.options.value"
              :loading="owner.loading.value"
              :placeholder="t('openplatform.webhook_subscriptions.owner_placeholder')"
              @search="onSearchOwners"
            />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XFieldLabel :help="t('openplatform.webhook_subscriptions.help_success_text')">
            {{ t('openplatform.webhook_subscriptions.success_text') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.successText" name="successText" clearable :max-length="256" :placeholder="t('openplatform.webhook_subscriptions.success_text_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!form.id">
          <XhFieldLabel>{{ t('openplatform.webhook_subscriptions.enabled') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.isEnabled" name="isEnabled" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('openplatform.webhook_subscriptions.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" name="remark" clearable type="textarea" :rows="2" :max-length="500" :placeholder="t('openplatform.webhook_subscriptions.remark_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>

    <!-- 一次性的签名密钥 -->
    <XhDrawerRoot v-model:open="secretVisible" placement="right">
      <XhDrawerContent class="w-lg">
        <XhDrawerTitle>{{ t('openplatform.webhook_subscriptions.secret_title') }}</XhDrawerTitle>
        <XhDrawerCloseTrigger />
        <XhFlex v-if="currentSecret" orientation="vertical" gap="md">
          <XhDescriptionsRoot :columns="1" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('openplatform.webhook_subscriptions.secret_label') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <div class="flex items-center gap-1">
                  <span class="font-mono text-sm break-all">{{ currentSecret.secret }}</span>
                  <XIconButton icon="lucide:copy" :label="t('common.actions.copy')" @click="copySecret" />
                </div>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
          <div class="text-caption text-fg-muted">
            {{ t('openplatform.webhook_subscriptions.secret_tip') }}
          </div>
          <XhButton full-width variant="solid" tone="brand" @click="copySecret">
            <span><Icon icon="lucide:copy" /></span>
            {{ t('openplatform.webhook_subscriptions.secret_copy') }}
          </XhButton>
          <XhButton variant="subtle" full-width @click="secretVisible = false">
            {{ t('openplatform.webhook_subscriptions.secret_close') }}
          </XhButton>
        </XhFlex>
      </XhDrawerContent>
    </XhDrawerRoot>
  </SchemaPage>
</template>

<style scoped>
.subscription-detail__mono {
  font-family: var(--xh-font-family-mono);
  white-space: pre-wrap;
  word-break: break-all;
}

.subscription-detail__event {
  display: flex;
  flex-direction: column;
}

.subscription-detail__event + .subscription-detail__event {
  margin-block-start: var(--xh-space-1);
}

.subscription-detail__topic {
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-muted);
}
</style>
