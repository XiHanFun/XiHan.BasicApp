<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { TelegramBotCommand, TelegramBotForm, TelegramBotIdField, TelegramBotRow } from './telegram-bot'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSwitch } from '@xihan-ui/vue'
import { computed, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { renderTag, SchemaPage, XCombobox, XEditModal, XFieldLabel, XInput, XNumberInput, XSelect, XTagsInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { LOCALE_OPTIONS } from '~/constants'
import { telegramBots as telegramBotsApi } from '~/contracts'
import { errorText, localeLabel } from '~/utils'
import { enabledLabel, enabledOptions } from '../../labels'
import { commandOptions, emptyTelegramBotForm, ID_SEPARATORS, MAX_TRANSLATED_LENGTH, telegramBotProblems, telegramBotResource, toCreateBody, toMainCommands, toTelegramBotForm, toUpdateBody } from './telegram-bot'

defineOptions({ name: 'NotificationTelegramBotsView' })

const { t } = useI18n()
const resource = telegramBotResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 重新取列表，保存、启停与删除成功后调用 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 行类型在 SchemaPage 边界放宽成 object，这里按本页的行类型取用 */
const asRow = (row: object) => row as TelegramBotRow
const statusOptions = computed<SelectOption[]>(() => enabledOptions(t))
/** 兜底回复与群内互译的搜索选项：后端按 true / false 精确匹配 */
const switchOptions = computed<SelectOption[]>(() => [
  {
    label: t('notification.telegram_bots.fallback.on'),
    value: 'true',
  },
  {
    label: t('notification.telegram_bots.fallback.off'),
    value: 'false',
  },
])

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；可排序的只放后端白名单里的：名称、排序、创建时间） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('notification.telegram_bots.columns.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('notification.telegram_bots.columns.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'name',
    title: t('notification.telegram_bots.columns.bot_name'),
    dataType: 'string',
    sortable: true,
    minWidth: 160,
    order: 1,
  },
  {
    key: 'hasToken',
    title: t('notification.telegram_bots.columns.has_token'),
    dataType: 'enum',
    width: 100,
    order: 2,
    render: row => (asRow(row).hasToken
      ? renderTag(t('notification.telegram_bots.tag.token_configured'), 'success')
      : renderTag(t('notification.telegram_bots.tag.token_missing'), 'warning')),
  },
  {
    key: 'language',
    title: t('notification.telegram_bots.columns.language'),
    dataType: 'string',
    width: 110,
    order: 3,
    render: row => localeLabel(asRow(row).language),
  },
  {
    key: 'enableFallbackReply',
    title: t('notification.telegram_bots.columns.fallback_reply'),
    dataType: 'enum',
    searchable: true,
    options: switchOptions.value,
    searchPlaceholder: t('notification.telegram_bots.columns.fallback_reply_placeholder'),
    width: 110,
    order: 4,
    render: row => (asRow(row).enableFallbackReply
      ? renderTag(t('notification.telegram_bots.fallback.on'), 'info')
      : '-'),
  },
  {
    key: 'enableTranslation',
    title: t('notification.telegram_bots.columns.translation'),
    dataType: 'enum',
    searchable: true,
    options: switchOptions.value,
    searchPlaceholder: t('notification.telegram_bots.columns.translation_placeholder'),
    width: 110,
    order: 5,
    render: row => (asRow(row).enableTranslation
      ? renderTag(t('notification.telegram_bots.fallback.on'), 'info')
      : '-'),
  },
  {
    key: 'isEnabled',
    title: t('notification.telegram_bots.columns.status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    searchPlaceholder: t('notification.telegram_bots.columns.status_placeholder'),
    width: 90,
    order: 6,
    render: row => renderTag(enabledLabel(t, asRow(row).isEnabled), asRow(row).isEnabled
      ? 'success'
      : 'danger'),
  },
  {
    key: 'order',
    title: t('notification.telegram_bots.columns.sort'),
    dataType: 'number',
    sortable: true,
    width: 80,
    order: 7,
  },
  {
    key: 'createdAt',
    title: t('notification.telegram_bots.columns.created_time'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 8,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'notification.telegram-bots',
  pageName: t('notification.telegram_bots.title'),
  statusPermission: 'notification.telegram-bots.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('notification.telegram_bots.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'notification.telegram-bots.create',
    },
    {
      key: 'edit',
      title: t('notification.telegram_bots.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'notification.telegram-bots.update',
    },
    {
      key: 'toggle',
      title: t('notification.telegram_bots.actions.toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => toggleConfirmText(asRow(row)),
      permission: 'notification.telegram-bots.update',
    },
    {
      key: 'delete',
      title: t('notification.telegram_bots.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => t('notification.telegram_bots.message.delete_content', { name: asRow(row).name }),
      permission: 'notification.telegram-bots.delete',
    },
  ],
}))

/** 启停前的确认文案：按这行现在的状态问停用还是启用 */
function toggleConfirmText(row: TelegramBotRow): string {
  return row.isEnabled
    ? t('notification.telegram_bots.message.disable_content', { name: row.name })
    : t('notification.telegram_bots.message.enable_content', { name: row.name })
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
    case 'delete':
      if (row)
        void removeRow(row)
      break
  }
}

// ── 新建 / 编辑 ─────────────────────────────────────────────────
const modalVisible = ref(false)
const submitting = ref(false)
/** 编辑的机器人是否已存了令牌：已存的留空即保留，占位提示随之改 */
const editingHasToken = ref(false)
const form = reactive<TelegramBotForm>(emptyTelegramBotForm())
const modalTitle = computed(() => (form.id
  ? t('notification.telegram_bots.form.edit_title')
  : t('notification.telegram_bots.form.add_title')))
const tokenPlaceholder = computed(() => (form.id && editingHasToken.value
  ? t('notification.telegram_bots.form.token_configured')
  : t('notification.telegram_bots.form.token_placeholder')))
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => telegramBotProblems(t, form),
  root: editFormId,
})

/** 登记的命令，命令白名单从里面选；还没取到为 null */
const commands = ref<null | TelegramBotCommand[]>(null)
const loadingCommands = ref(false)
/** 选项里只有主命令，存的是别名时按主命令显示 */
const selectedCommands = computed(() => toMainCommands(commands.value, form.allowedCommands))
const allowedCommandOptions = computed(() => commandOptions(t, commands.value, selectedCommands.value))

/** 取登记的命令：每次打开弹窗都取，换过语言后说明也跟着换；取不到只提示，其余字段照样能改 */
async function loadCommands() {
  loadingCommands.value = true
  try {
    const options = await telegramBotsApi.options({})
    commands.value = options.commands
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_bots.message.load_commands_failed'))
  }
  finally {
    loadingCommands.value = false
  }
}

/** ID 清单增删一条：成了标签就算填完，当场查出不是整数的 */
function changeIds(field: TelegramBotIdField, ids: string[]) {
  form[field] = ids
  fieldErrors.reveal(field)
}

/** 命令白名单换了选择：多选给的是数组，清空是 null */
function changeCommands(value: Array<number | string> | null | number | string) {
  form.allowedCommands = Array.isArray(value)
    ? value.map(String)
    : []
  fieldErrors.reveal('allowedCommands')
}

/** 打开新建弹窗：表单、令牌占位与报错都回到初始 */
function openCreate() {
  Object.assign(form, emptyTelegramBotForm())
  editingHasToken.value = false
  fieldErrors.clear()
  modalVisible.value = true
  void loadCommands()
}

/** 打开编辑弹窗，按最新详情回填 */
async function openEdit(row: TelegramBotRow) {
  // 列表里的行可能已经过时，先取一份最新的；取不到就不开弹窗
  try {
    const current = await telegramBotsApi.get({ id: row.id })
    Object.assign(form, toTelegramBotForm(current))
    // 令牌不回显，只知道存没存过，占位提示据此说明留空的含义
    editingHasToken.value = current.hasToken
    fieldErrors.clear()
    modalVisible.value = true
    void loadCommands()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_bots.message.load_detail_failed'))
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
      await telegramBotsApi.update(toUpdateBody({ ...form, id: form.id }))
    else
      await telegramBotsApi.create(toCreateBody(form))
    toast.success(t('notification.telegram_bots.message.save_success'))
    modalVisible.value = false
    reload()
  }
  catch (error) {
    // 后端拒绝时弹窗不关，填好的内容还在，改完可以再提交
    toast.danger(errorText(error) || t('notification.telegram_bots.message.save_failed'))
  }
  finally {
    submitting.value = false
  }
}

// ── 启停 / 删除 ─────────────────────────────────────────────────
/** 切换启停 */
async function toggleStatus(row: TelegramBotRow) {
  try {
    // 没有单独的启停接口，资源里取最新一份、改掉启用状态再整体保存
    await resource.updateStatus?.(row.id, !row.isEnabled)
    toast.success(t('notification.telegram_bots.message.status_updated'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_bots.message.status_update_failed'))
  }
}

/** 删除一个机器人 */
async function removeRow(row: TelegramBotRow) {
  // 批量接口逐项返回结果，被拒时资源把原因抛成错误，走下面的提示
  try {
    await resource.remove?.(row.id)
    toast.success(t('notification.telegram_bots.message.delete_success'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_bots.message.delete_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <XEditModal v-model:show="modalVisible" :title="modalTitle" :loading="submitting" :form-id="editFormId">
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="telegram-bot-form" @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('notification.telegram_bots.form.bot_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.name" name="name" clearable :max-length="64" autocomplete="off" :placeholder="t('notification.telegram_bots.form.bot_name_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('token')" :required="!(form.id && editingHasToken)">
          <XhFieldLabel>{{ t('notification.telegram_bots.form.token') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.token" name="token" type="password" :max-length="256" autocomplete="new-password" :placeholder="tokenPlaceholder" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('token') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('adminUsers')" class="xh-span-2">
          <XFieldLabel :help="t('notification.telegram_bots.form.admin_users_hint')">
            {{ t('notification.telegram_bots.form.admin_users') }}
          </XFieldLabel>
          <XhFieldControl>
            <XTagsInput :value="form.adminUsers" name="adminUsers" :delimiter="ID_SEPARATORS" add-on-paste blur-behavior="add" :placeholder="t('notification.telegram_bots.form.admin_users_placeholder')" @update:value="changeIds('adminUsers', $event)" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('adminUsers') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('allowedGroupChatIds')" class="xh-span-2">
          <XFieldLabel :help="t('notification.telegram_bots.form.allowed_group_chat_ids_hint')">
            {{ t('notification.telegram_bots.form.allowed_group_chat_ids') }}
          </XFieldLabel>
          <XhFieldControl>
            <XTagsInput :value="form.allowedGroupChatIds" name="allowedGroupChatIds" :delimiter="ID_SEPARATORS" add-on-paste blur-behavior="add" :placeholder="t('notification.telegram_bots.form.allowed_group_chat_ids_placeholder')" @update:value="changeIds('allowedGroupChatIds', $event)" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('allowedGroupChatIds') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('allowedCommands')" class="xh-span-2">
          <XhFieldLabel>{{ t('notification.telegram_bots.form.allowed_commands') }}</XhFieldLabel>
          <XhFieldControl>
            <XCombobox :value="selectedCommands" name="allowedCommands" multiple clearable :loading="loadingCommands" :options="allowedCommandOptions" :placeholder="t('notification.telegram_bots.form.allowed_commands_placeholder')" @update:value="changeCommands" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('allowedCommands') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('broadcastChatIds')" class="xh-span-2">
          <XFieldLabel :help="t('notification.telegram_bots.form.broadcast_chat_ids_hint')">
            {{ t('notification.telegram_bots.form.broadcast_chat_ids') }}
          </XFieldLabel>
          <XhFieldControl>
            <XTagsInput :value="form.broadcastChatIds" name="broadcastChatIds" :delimiter="ID_SEPARATORS" add-on-paste blur-behavior="add" :placeholder="t('notification.telegram_bots.form.broadcast_chat_ids_placeholder')" @update:value="changeIds('broadcastChatIds', $event)" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('broadcastChatIds') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot required>
          <XFieldLabel :help="t('notification.telegram_bots.form.language_hint')">
            {{ t('notification.telegram_bots.form.language') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.language" name="language" :options="LOCALE_OPTIONS" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.telegram_bots.form.sort') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.order" name="order" :min="0" :max="100000" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.telegram_bots.form.enable_fallback_reply') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.enableFallbackReply" name="enableFallbackReply" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XFieldLabel :help="t('notification.telegram_bots.form.enable_translation_hint', { max: MAX_TRANSLATED_LENGTH })">
            {{ t('notification.telegram_bots.form.enable_translation') }}
          </XFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.enableTranslation" name="enableTranslation" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!form.id">
          <XhFieldLabel>{{ t('notification.telegram_bots.form.is_enabled') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.isEnabled" name="isEnabled" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('notification.telegram_bots.form.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" name="remark" clearable :max-length="500" :placeholder="t('notification.telegram_bots.form.remark_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <p class="xh-span-2 m-0 text-caption text-fg-muted">
          {{ t('notification.telegram_bots.form.platform_settings_hint', { settingsKey: 'notification.telegram', secretKey: 'notification.telegram.webhook-secret-token' }) }}
        </p>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>
