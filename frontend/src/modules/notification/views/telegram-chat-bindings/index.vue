<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { TelegramChatBindingCode, TelegramChatBindingForm, TelegramChatBindingOptions, TelegramChatBindingRow } from './telegram-chat-binding'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhButton, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFlex, XhFormRoot } from '@xihan-ui/vue'
import { computed, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, renderTag, SchemaPage, XCombobox, XEditModal, XFieldLabel, XInput, XNumberInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { telegramChatBindings as bindingsApi } from '~/contracts'
import { copyToClipboard, formatDate } from '~/utils'
import { errorText } from '../../labels'
import {
  bindingDisplayStatus,
  bindingStatusLabel,
  bindingStatusTone,
  chatLabel,
  confirmBinding,
  emptyTelegramChatBindingForm,
  searchOwners,
  telegramChatBindingProblems,
  telegramChatBindingResource,
  toCreateBody,
  VALID_MINUTES,
} from './telegram-chat-binding'

defineOptions({ name: 'NotificationTelegramChatBindingsView' })

const { t } = useI18n()
const resource = telegramChatBindingResource()

/** 生成弹窗的提交钮靠这个 id 关联到表单 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)

function reload() {
  void schemaPageRef.value?.reload()
}

const asRow = (row: object) => row as TelegramChatBindingRow
const statusOptions = computed<SelectOption[]>(() => [
  {
    label: t('notification.telegram_chat_bindings.status.code_issued'),
    value: 'CodeIssued',
  },
  {
    label: t('notification.telegram_chat_bindings.status.awaiting'),
    value: 'AwaitingConfirmation',
  },
  {
    label: t('notification.telegram_chat_bindings.status.active'),
    value: 'Active',
  },
])

function statusTag(row: TelegramChatBindingRow) {
  const status = bindingDisplayStatus(row)
  return renderTag(bindingStatusLabel(t, status), bindingStatusTone(status))
}

// ── 字段单一事实源（可排序的只放后端白名单里的：到期、确认与生成时间） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('notification.telegram_chat_bindings.columns.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('notification.telegram_chat_bindings.columns.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'ownerName',
    title: t('notification.telegram_chat_bindings.columns.owner'),
    dataType: 'string',
    minWidth: 160,
    order: 1,
  },
  {
    key: 'ownerKindLabel',
    title: t('notification.telegram_chat_bindings.columns.owner_kind'),
    dataType: 'string',
    minWidth: 120,
    order: 2,
  },
  {
    key: 'botName',
    title: t('notification.telegram_chat_bindings.columns.bot'),
    dataType: 'string',
    width: 120,
    order: 3,
  },
  {
    key: 'status',
    title: t('notification.telegram_chat_bindings.columns.status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    searchPlaceholder: t('notification.telegram_chat_bindings.columns.status_placeholder'),
    width: 110,
    order: 4,
    render: row => statusTag(asRow(row)),
  },
  {
    key: 'chatTitle',
    title: t('notification.telegram_chat_bindings.columns.chat'),
    dataType: 'string',
    minWidth: 200,
    order: 5,
    ellipsis: true,
    render: row => chatLabel(asRow(row)) || '-',
  },
  {
    key: 'codeExpiresAt',
    title: t('notification.telegram_chat_bindings.columns.code_expires_at'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 6,
  },
  {
    key: 'confirmedAt',
    title: t('notification.telegram_chat_bindings.columns.confirmed_at'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 7,
  },
  {
    key: 'createdAt',
    title: t('notification.telegram_chat_bindings.columns.created_time'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 8,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'notification.telegram-chat-bindings',
  pageName: t('notification.telegram_chat_bindings.title'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('notification.telegram_chat_bindings.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'notification.telegram-chat-bindings.create',
    },
    {
      key: 'confirm',
      title: t('notification.telegram_chat_bindings.actions.confirm'),
      scope: 'row',
      icon: 'lucide:check',
      confirm: true,
      confirmText: row => t('notification.telegram_chat_bindings.message.confirm_content', {
        name: asRow(row).ownerName,
        chat: chatLabel(asRow(row)),
      }),
      permission: 'notification.telegram-chat-bindings.confirm',
      visible: row => asRow(row).status === 'AwaitingConfirmation',
    },
    {
      key: 'delete',
      title: t('notification.telegram_chat_bindings.actions.delete'),
      scope: 'row',
      icon: 'lucide:unlink',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(asRow(row)),
      permission: 'notification.telegram-chat-bindings.delete',
    },
  ],
}))

function deleteConfirmText(row: TelegramChatBindingRow): string {
  return row.status === 'CodeIssued'
    ? t('notification.telegram_chat_bindings.message.revoke_content', { name: row.ownerName })
    : t('notification.telegram_chat_bindings.message.unbind_content', {
        name: row.ownerName,
        chat: chatLabel(row),
      })
}

function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      void openCreate()
      break
    case 'confirm':
      if (row)
        void confirmRow(row)
      break
    case 'delete':
      if (row)
        void removeRow(row)
      break
  }
}

// ── 生成绑定码 ─────────────────────────────────────────────────
const modalVisible = ref(false)
const submitting = ref(false)
const form = reactive<TelegramChatBindingForm>(emptyTelegramChatBindingForm())
const options = ref<TelegramChatBindingOptions>({ ownerKinds: [], bots: [] })
const ownerOptions = ref<SelectOption[]>([])
const ownerLoading = ref(false)
const botOptions = computed<SelectOption[]>(() => options.value.bots.map(bot => ({
  label: bot.isEnabled
    ? bot.name
    : t('notification.telegram_chat_bindings.form.bot_disabled', { name: bot.name }),
  value: bot.id,
})))
const kindOptions = computed<SelectOption[]>(() => options.value.ownerKinds.map(kind => ({ label: kind.label, value: kind.kind })))
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => telegramChatBindingProblems(t, form),
  root: editFormId,
})

async function openCreate() {
  try {
    options.value = await bindingsApi.options({})
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_chat_bindings.message.load_options_failed'))
    return
  }
  Object.assign(form, emptyTelegramChatBindingForm())
  if (options.value.bots.length === 1)
    form.botId = options.value.bots[0]!.id
  ownerOptions.value = []
  fieldErrors.clear()
  modalVisible.value = true
  if (options.value.ownerKinds.length === 1)
    onKindChange(options.value.ownerKinds[0]!.kind)
}

function onKindChange(value: unknown) {
  form.ownerKind = typeof value === 'string' && value
    ? value
    : null
  form.ownerKey = null
  ownerOptions.value = []
  if (form.ownerKind)
    void onSearchOwners('')
}

/** 只认最后一次搜索的结果；已选的主体留在候选里 */
let searchSequence = 0
async function onSearchOwners(keyword: string) {
  const kind = form.ownerKind
  if (!kind)
    return
  const sequence = ++searchSequence
  ownerLoading.value = true
  try {
    const found = await searchOwners(kind, keyword)
    if (sequence !== searchSequence)
      return
    const selected = ownerOptions.value.filter(option => option.value === form.ownerKey)
    ownerOptions.value = [
      ...selected,
      ...found.filter(option => option.value !== form.ownerKey),
    ]
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_chat_bindings.message.load_owners_failed'))
  }
  finally {
    if (sequence === searchSequence)
      ownerLoading.value = false
  }
}

// ── 绑定码（只显示这一次） ─────────────────────────────────────
const codeVisible = ref(false)
const issued = ref<TelegramChatBindingCode | null>(null)

async function onSubmit() {
  if (!fieldErrors.check())
    return
  submitting.value = true
  try {
    issued.value = await bindingsApi.create(toCreateBody(form))
    modalVisible.value = false
    codeVisible.value = true
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_chat_bindings.message.create_failed'))
  }
  finally {
    submitting.value = false
  }
}

function copyCommand() {
  if (!issued.value)
    return
  void copyToClipboard(issued.value.command).then((copied) => {
    if (copied)
      toast.success(t('notification.telegram_chat_bindings.message.copied'))
    else
      toast.danger(t('notification.telegram_chat_bindings.message.copy_failed'))
  })
}

// ── 确认 / 解绑 ─────────────────────────────────────────────────
async function confirmRow(row: TelegramChatBindingRow) {
  try {
    await confirmBinding(row.id)
    toast.success(t('notification.telegram_chat_bindings.message.confirm_success'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_chat_bindings.message.confirm_failed'))
  }
}

async function removeRow(row: TelegramChatBindingRow) {
  try {
    await resource.remove?.(row.id)
    toast.success(t('notification.telegram_chat_bindings.message.delete_success'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_chat_bindings.message.delete_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <XEditModal v-model:show="modalVisible" :title="t('notification.telegram_chat_bindings.form.title')" :loading="submitting" :form-id="editFormId">
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" novalidate data-testid="telegram-chat-binding-form" @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('botId')" required>
          <XhFieldLabel>{{ t('notification.telegram_chat_bindings.form.bot') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.botId" name="botId" :options="botOptions" :placeholder="t('notification.telegram_chat_bindings.form.bot_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('botId') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('ownerKind')" required>
          <XhFieldLabel>{{ t('notification.telegram_chat_bindings.form.owner_kind') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect :value="form.ownerKind" name="ownerKind" :options="kindOptions" :placeholder="t('notification.telegram_chat_bindings.form.owner_kind_placeholder')" @update:value="onKindChange" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('ownerKind') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('ownerKey')" class="xh-span-2" required>
          <XFieldLabel :help="t('notification.telegram_chat_bindings.form.owner_help')">
            {{ t('notification.telegram_chat_bindings.form.owner') }}
          </XFieldLabel>
          <XhFieldControl>
            <XCombobox
              class="binding-owner"
              remote
              :options="ownerOptions"
              :value="form.ownerKey"
              :loading="ownerLoading"
              :disabled="!form.ownerKind"
              :placeholder="t('notification.telegram_chat_bindings.form.owner_placeholder')"
              @search="onSearchOwners"
              @update:value="value => form.ownerKey = typeof value === 'string' && value ? value : null"
            />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('ownerKey') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('validMinutes')" required>
          <XFieldLabel :help="t('notification.telegram_chat_bindings.form.valid_minutes_help', { min: VALID_MINUTES.min, max: VALID_MINUTES.max })">
            {{ t('notification.telegram_chat_bindings.form.valid_minutes') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.validMinutes" name="validMinutes" :min="VALID_MINUTES.min" :max="VALID_MINUTES.max" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('validMinutes') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.telegram_chat_bindings.form.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" name="remark" clearable :max-length="500" :placeholder="t('notification.telegram_chat_bindings.form.remark_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <p v-if="kindOptions.length === 0" class="xh-span-2 text-caption text-fg-muted">
          {{ t('notification.telegram_chat_bindings.form.no_owner_kinds') }}
        </p>
        <p class="xh-span-2 text-caption text-fg-muted">
          {{ t('notification.telegram_chat_bindings.form.flow_hint') }}
        </p>
      </XhFormRoot>
    </XEditModal>

    <XhDrawerRoot v-model:open="codeVisible" placement="right">
      <XhDrawerContent class="w-lg">
        <XhDrawerTitle>{{ t('notification.telegram_chat_bindings.code.title') }}</XhDrawerTitle>
        <XhDrawerCloseTrigger />
        <XhFlex v-if="issued" orientation="vertical" gap="md">
          <XhDescriptionsRoot :columns="1" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.telegram_chat_bindings.code.command') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <div class="p-3 font-mono text-sm break-all bg-muted rounded" data-testid="telegram-binding-command">
                  {{ issued.command }}
                </div>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.telegram_chat_bindings.code.expires_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(issued.expiresAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
          <div class="text-caption text-fg-muted">
            {{ t('notification.telegram_chat_bindings.code.tip') }}
          </div>
          <XhButton full-width variant="solid" tone="brand" @click="copyCommand">
            <span><Icon icon="lucide:copy" /></span>
            {{ t('notification.telegram_chat_bindings.code.copy') }}
          </XhButton>
          <XhButton variant="subtle" full-width @click="codeVisible = false">
            {{ t('notification.telegram_chat_bindings.code.close') }}
          </XhButton>
        </XhFlex>
      </XhDrawerContent>
    </XhDrawerRoot>
  </SchemaPage>
</template>

<style scoped>
.binding-owner {
  inline-size: 100%;
}
</style>
