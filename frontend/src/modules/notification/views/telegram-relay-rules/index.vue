<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { TelegramRelayBot, TelegramRelayRuleForm, TelegramRelayRuleRow, TelegramRelaySenderField } from './telegram-relay-rule'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSwitch } from '@xihan-ui/vue'
import { computed, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { renderTag, SchemaPage, XEditModal, XFieldLabel, XInput, XNumberInput, XSelect, XTagsInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { telegramRelayRules as relayRulesApi } from '~/contracts'
import { errorText } from '~/utils'
import { enabledLabel, enabledOptions } from '../../labels'
import { ID_SEPARATORS } from '../telegram-bots/telegram-bot'
import {
  emptyTelegramRelayRuleForm,
  MAX_ASKS_PER_MINUTE,
  sendersLabel,
  telegramRelayRuleProblems,
  telegramRelayRuleResource,
  TEMPLATE_EXAMPLE,
  TEMPLATE_VARIABLES,
  toCreateBody,
  toTelegramRelayRuleForm,
  toUpdateBody,
  WAIT_MINUTES,
} from './telegram-relay-rule'

defineOptions({ name: 'NotificationTelegramRelayRulesView' })

const { t } = useI18n()
const resource = telegramRelayRuleResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 重新取列表，保存、启停与删除成功后调用 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 行类型在 SchemaPage 边界放宽成 object，这里按本页的行类型取用 */
const asRow = (row: object) => row as TelegramRelayRuleRow
const statusOptions = computed<SelectOption[]>(() => enabledOptions(t))

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；可排序的只放后端白名单里的：等待分钟数、创建时间） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('notification.telegram_relay_rules.columns.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('notification.telegram_relay_rules.columns.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'botName',
    title: t('notification.telegram_relay_rules.columns.bot'),
    dataType: 'string',
    minWidth: 120,
    order: 1,
  },
  {
    key: 'sourceChatId',
    title: t('notification.telegram_relay_rules.columns.source_chat'),
    dataType: 'string',
    minWidth: 160,
    order: 2,
  },
  {
    key: 'sourceSenders',
    title: t('notification.telegram_relay_rules.columns.source_senders'),
    dataType: 'string',
    minWidth: 150,
    order: 3,
    render: row => sendersLabel(asRow(row).sourceSenders),
  },
  {
    key: 'targetChatId',
    title: t('notification.telegram_relay_rules.columns.target_chat'),
    dataType: 'string',
    minWidth: 160,
    order: 4,
  },
  {
    key: 'targetSenders',
    title: t('notification.telegram_relay_rules.columns.target_senders'),
    dataType: 'string',
    minWidth: 150,
    order: 5,
    render: row => sendersLabel(asRow(row).targetSenders),
  },
  {
    key: 'template',
    title: t('notification.telegram_relay_rules.columns.template'),
    dataType: 'string',
    minWidth: 180,
    order: 6,
  },
  {
    key: 'waitMinutes',
    title: t('notification.telegram_relay_rules.columns.wait_minutes'),
    dataType: 'number',
    sortable: true,
    width: 130,
    order: 7,
  },
  {
    key: 'isEnabled',
    title: t('notification.telegram_relay_rules.columns.status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    searchPlaceholder: t('notification.telegram_relay_rules.columns.status_placeholder'),
    width: 90,
    order: 8,
    render: row => renderTag(enabledLabel(t, asRow(row).isEnabled), asRow(row).isEnabled
      ? 'success'
      : 'danger'),
  },
  {
    key: 'remark',
    title: t('notification.telegram_relay_rules.columns.remark'),
    dataType: 'string',
    minWidth: 140,
    order: 9,
  },
  {
    key: 'createdAt',
    title: t('notification.telegram_relay_rules.columns.created_time'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 10,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'notification.telegram-relay-rules',
  pageName: t('notification.telegram_relay_rules.title'),
  statusPermission: 'notification.telegram-relay-rules.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('notification.telegram_relay_rules.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'notification.telegram-relay-rules.create',
    },
    {
      key: 'edit',
      title: t('notification.telegram_relay_rules.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'notification.telegram-relay-rules.update',
    },
    {
      key: 'toggle',
      title: t('notification.telegram_relay_rules.actions.toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => toggleConfirmText(asRow(row)),
      permission: 'notification.telegram-relay-rules.update',
    },
    {
      key: 'delete',
      title: t('notification.telegram_relay_rules.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => t('notification.telegram_relay_rules.message.delete_content', chatsOf(asRow(row))),
      permission: 'notification.telegram-relay-rules.delete',
    },
  ],
}))

/** 规则没有名称，确认文案里用两边的群指明是哪一条 */
function chatsOf(row: TelegramRelayRuleRow) {
  return {
    source: String(row.sourceChatId),
    target: String(row.targetChatId),
  }
}

/** 启停前的确认文案：按这行现在的状态问停用还是启用 */
function toggleConfirmText(row: TelegramRelayRuleRow): string {
  return row.isEnabled
    ? t('notification.telegram_relay_rules.message.disable_content', chatsOf(row))
    : t('notification.telegram_relay_rules.message.enable_content', chatsOf(row))
}

/** 分发页面与行操作；声明了 confirm 的 SchemaPage 已先问过，到这里就是确认过的 */
function onAction(payload: SchemaActionPayload) {
  // 新建是页面操作，不带行；其余都是行操作，没有行就不动
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      void openCreate()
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
const form = reactive<TelegramRelayRuleForm>(emptyTelegramRelayRuleForm())
const modalTitle = computed(() => (form.id
  ? t('notification.telegram_relay_rules.form.edit_title')
  : t('notification.telegram_relay_rules.form.add_title')))
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => telegramRelayRuleProblems(t, form),
  root: editFormId,
})

/** 能选的机器人，停用的也列出来并写明 */
const bots = ref<TelegramRelayBot[]>([])
const botOptions = computed<SelectOption[]>(() => bots.value.map(bot => ({
  label: bot.isEnabled
    ? bot.name
    : t('notification.telegram_relay_rules.form.bot_disabled', { name: bot.name }),
  value: bot.id,
})))

/** 名单增删一条：成了标签就算填完，当场查出不是用户名或用户 ID 的 */
function changeSenders(field: TelegramRelaySenderField, senders: string[]) {
  form[field] = senders
  fieldErrors.reveal(field)
}

/** 打开新建弹窗：先取能选的机器人，取不到就不开 */
async function openCreate() {
  try {
    const options = await relayRulesApi.options({})
    bots.value = options.bots
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_relay_rules.message.load_options_failed'))
    return
  }
  Object.assign(form, emptyTelegramRelayRuleForm())
  // 只有一个机器人就替人选好
  if (bots.value.length === 1)
    form.botId = bots.value[0]!.id
  fieldErrors.clear()
  modalVisible.value = true
}

/** 打开编辑弹窗，按最新详情回填 */
async function openEdit(row: TelegramRelayRuleRow) {
  // 列表里的行可能已经过时，先取一份最新的；有一样取不到就不开弹窗
  try {
    const [
      current,
      options,
    ] = await Promise.all([
      relayRulesApi.get({ id: row.id }),
      relayRulesApi.options({}),
    ])
    bots.value = options.bots
    Object.assign(form, toTelegramRelayRuleForm(current))
    // 原来的机器人已经删掉：清空，让人重新选
    if (!options.bots.some(bot => bot.id === current.botId))
      form.botId = null
    fieldErrors.clear()
    modalVisible.value = true
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_relay_rules.message.load_detail_failed'))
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
      await relayRulesApi.update(toUpdateBody({ ...form, id: form.id }))
    else
      await relayRulesApi.create(toCreateBody(form))
    toast.success(t('notification.telegram_relay_rules.message.save_success'))
    modalVisible.value = false
    reload()
  }
  catch (error) {
    // 正则或模板写错、规则成环由后端指出；弹窗不关，改完可以再提交
    toast.danger(errorText(error) || t('notification.telegram_relay_rules.message.save_failed'))
  }
  finally {
    submitting.value = false
  }
}

// ── 启停 / 删除 ─────────────────────────────────────────────────
/** 切换启停 */
async function toggleStatus(row: TelegramRelayRuleRow) {
  try {
    // 没有单独的启停接口，资源里取最新一份、改掉启用状态再整体保存
    await resource.updateStatus?.(row.id, !row.isEnabled)
    toast.success(t('notification.telegram_relay_rules.message.status_updated'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_relay_rules.message.status_update_failed'))
  }
}

/** 删除一条规则 */
async function removeRow(row: TelegramRelayRuleRow) {
  // 批量接口逐项返回结果，被拒时资源把原因抛成错误，走下面的提示
  try {
    await resource.remove?.(row.id)
    toast.success(t('notification.telegram_relay_rules.message.delete_success'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.telegram_relay_rules.message.delete_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <XEditModal v-model:show="modalVisible" :title="modalTitle" :loading="submitting" :form-id="editFormId">
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" novalidate data-testid="telegram-relay-rule-form" @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('botId')" class="xh-span-2" required>
          <XhFieldLabel>{{ t('notification.telegram_relay_rules.form.bot') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.botId" name="botId" :options="botOptions" :placeholder="t('notification.telegram_relay_rules.form.bot_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('botId') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('sourceChatId')" required>
          <XFieldLabel :help="t('notification.telegram_relay_rules.form.source_chat_hint')">
            {{ t('notification.telegram_relay_rules.form.source_chat') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.sourceChatId" name="sourceChatId" clearable :max-length="20" autocomplete="off" :placeholder="t('notification.telegram_relay_rules.form.chat_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('sourceChatId') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('sourceSenders')" required>
          <XFieldLabel :help="t('notification.telegram_relay_rules.form.source_senders_hint')">
            {{ t('notification.telegram_relay_rules.form.source_senders') }}
          </XFieldLabel>
          <XhFieldControl>
            <XTagsInput :value="form.sourceSenders" name="sourceSenders" :delimiter="ID_SEPARATORS" add-on-paste blur-behavior="add" :placeholder="t('notification.telegram_relay_rules.form.senders_placeholder')" @update:value="changeSenders('sourceSenders', $event)" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('sourceSenders') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('targetChatId')" required>
          <XhFieldLabel>{{ t('notification.telegram_relay_rules.form.target_chat') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.targetChatId" name="targetChatId" clearable :max-length="20" autocomplete="off" :placeholder="t('notification.telegram_relay_rules.form.chat_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('targetChatId') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('targetSenders')" required>
          <XFieldLabel :help="t('notification.telegram_relay_rules.form.target_senders_hint')">
            {{ t('notification.telegram_relay_rules.form.target_senders') }}
          </XFieldLabel>
          <XhFieldControl>
            <XTagsInput :value="form.targetSenders" name="targetSenders" :delimiter="ID_SEPARATORS" add-on-paste blur-behavior="add" :placeholder="t('notification.telegram_relay_rules.form.senders_placeholder')" @update:value="changeSenders('targetSenders', $event)" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('targetSenders') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XFieldLabel :help="t('notification.telegram_relay_rules.form.pattern_hint')">
            {{ t('notification.telegram_relay_rules.form.pattern') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.pattern" name="pattern" clearable :max-length="500" autocomplete="off" :placeholder="t('notification.telegram_relay_rules.form.pattern_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('template')" class="xh-span-2" required>
          <XFieldLabel :help="t('notification.telegram_relay_rules.form.template_hint', TEMPLATE_VARIABLES)">
            {{ t('notification.telegram_relay_rules.form.template') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.template" name="template" type="textarea" :max-length="1000" :placeholder="t('notification.telegram_relay_rules.form.template_placeholder', { example: TEMPLATE_EXAMPLE })" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('template') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('waitMinutes')" required>
          <XFieldLabel :help="t('notification.telegram_relay_rules.form.wait_minutes_hint', { min: WAIT_MINUTES.min, max: WAIT_MINUTES.max })">
            {{ t('notification.telegram_relay_rules.form.wait_minutes') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.waitMinutes" name="waitMinutes" :min="WAIT_MINUTES.min" :max="WAIT_MINUTES.max" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('waitMinutes') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XFieldLabel :help="t('notification.telegram_relay_rules.form.notify_on_timeout_hint')">
            {{ t('notification.telegram_relay_rules.form.notify_on_timeout') }}
          </XFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.notifyOnTimeout" name="notifyOnTimeout" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XFieldLabel :help="t('notification.telegram_relay_rules.form.accept_unquoted_hint')">
            {{ t('notification.telegram_relay_rules.form.accept_unquoted') }}
          </XFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.acceptUnquoted" name="acceptUnquoted" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!form.id">
          <XhFieldLabel>{{ t('notification.telegram_relay_rules.form.is_enabled') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.isEnabled" name="isEnabled" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('notification.telegram_relay_rules.form.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" name="remark" clearable :max-length="500" :placeholder="t('notification.telegram_relay_rules.form.remark_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <p class="xh-span-2 m-0 text-caption text-fg-muted">
          {{ t('notification.telegram_relay_rules.form.setup_hint', { max: MAX_ASKS_PER_MINUTE }) }}
        </p>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>
