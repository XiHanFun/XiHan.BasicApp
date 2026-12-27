<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { TemplateForm, TemplateRow } from './template'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { TemplateChannel } from '~/contracts'
import type { SelectOption } from '~/types'
import {
  XhDescriptionsItem,
  XhDescriptionsLabel,
  XhDescriptionsRoot,
  XhDescriptionsValue,
  XhDialogBody,
  XhDialogCloseTrigger,
  XhDialogContent,
  XhDialogHeader,
  XhDialogRoot,
  XhDialogTitle,
  XhFieldControl,
  XhFieldErrorText,
  XhFieldLabel,
  XhFieldRoot,
  XhFormRoot,
  XhSwitch,
} from '@xihan-ui/vue'
import { computed, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { htmlPlainText, renderTag, SchemaPage, statusConfirmText, XCodeEditor, XContentEditorField, XEditModal, XFieldLabel, XInput, XMdEditor, XNumberInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { LOCALE_OPTIONS } from '~/constants'
import { TemplateChannel as CHANNELS, NotificationContentFormat as CONTENT_FORMATS, messageTemplates as templatesApi } from '~/contracts'
import { useAuthStore } from '~/stores'
import { errorText, localeLabel } from '~/utils'
import { contentFormatLabel, enabledLabel, enabledOptions, templateChannelLabel } from '../../labels'
import { canOverrideTemplate, defaultContentFormat, emptyTemplateForm, hasLanguage, hasSubject, isOwnTemplate, templateProblems, templateResource, toCreateBody, toOverrideForm, toTemplateForm, toUpdateBody } from './template'

defineOptions({ name: 'NotificationTemplatesView' })

const { t } = useI18n()
const resource = templateResource()
const auth = useAuthStore()
/** 平台一侧：平台的模板是自己的；租户一侧看得到平台的、只能覆盖 */
const isPlatformCaller = () => auth.tenantId === null

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 重新取列表，保存、启停与删除成功后调用 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 行类型在 SchemaPage 边界放宽成 object，这里按本页的行类型取用 */
const asRow = (row: object) => row as TemplateRow
const channelOptions = computed<SelectOption[]>(() => CHANNELS.map(channel => ({
  label: templateChannelLabel(t, channel),
  value: channel,
})))
const contentFormatOptions = computed<SelectOption[]>(() => CONTENT_FORMATS.map(format => ({
  label: contentFormatLabel(t, format),
  value: format,
})))
const statusOptions = computed<SelectOption[]>(() => enabledOptions(t))

/** 模板归属：平台的还是租户自己的 */
function ownerLabel(row: TemplateRow): string {
  return row.isPlatform
    ? t('notification.templates.owner_platform')
    : t('notification.templates.owner_tenant')
}

/** 这行是不是本侧的：只有本侧的才给编辑、启停与删除 */
const isOwn = (row: object) => isOwnTemplate(asRow(row), isPlatformCaller())

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；可排序的只放后端白名单里的：编码、排序） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('notification.templates.col_keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('notification.templates.search_keyword_placeholder'),
    order: 0,
  },
  {
    key: 'code',
    title: t('notification.templates.col_code'),
    dataType: 'string',
    sortable: true,
    minWidth: 200,
    order: 10,
  },
  {
    key: 'channel',
    title: t('notification.templates.col_channel'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    options: channelOptions.value,
    searchPlaceholder: t('notification.templates.search_channel_placeholder'),
    width: 100,
    order: 11,
    render: row => renderTag(templateChannelLabel(t, asRow(row).channel), 'info'),
  },
  {
    key: 'language',
    title: t('notification.templates.col_language'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    options: LOCALE_OPTIONS,
    searchPlaceholder: t('notification.templates.search_language_placeholder'),
    width: 110,
    order: 12,
    // 站内通知不分语言，只显示短横线
    render: row => asRow(row).language
      ? renderTag(localeLabel(asRow(row).language), 'info')
      : localeLabel(null),
  },
  {
    key: 'name',
    title: t('notification.templates.col_name'),
    dataType: 'string',
    minWidth: 140,
    order: 13,
  },
  {
    key: 'subject',
    title: t('notification.templates.col_subject'),
    dataType: 'string',
    minWidth: 200,
    order: 14,
  },
  {
    key: 'isPlatform',
    title: t('notification.templates.col_owner'),
    dataType: 'enum',
    width: 90,
    order: 15,
    render: row => renderTag(ownerLabel(asRow(row)), asRow(row).isPlatform
      ? 'info'
      : 'neutral'),
  },
  {
    key: 'contentFormat',
    title: t('notification.templates.col_content_format'),
    dataType: 'enum',
    width: 110,
    order: 16,
    render: row => renderTag(contentFormatLabel(t, asRow(row).contentFormat), 'info'),
  },
  {
    key: 'description',
    title: t('notification.templates.col_description'),
    dataType: 'string',
    minWidth: 220,
    order: 17,
  },
  {
    key: 'isEnabled',
    title: t('notification.templates.col_status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    searchPlaceholder: t('notification.templates.search_status_placeholder'),
    width: 90,
    order: 18,
    render: row => renderTag(enabledLabel(t, asRow(row).isEnabled), asRow(row).isEnabled
      ? 'success'
      : 'danger'),
  },
  {
    key: 'order',
    title: t('notification.templates.col_order'),
    dataType: 'number',
    sortable: true,
    width: 80,
    order: 19,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'notification.templates',
  pageName: t('notification.templates.title'),
  exportPermission: 'notification.message-templates.read',
  statusPermission: 'notification.message-templates.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('notification.templates.action_create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'notification.message-templates.create',
    },
    {
      key: 'view',
      title: t('notification.templates.action_view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'edit',
      title: t('notification.templates.action_edit'),
      scope: 'row',
      icon: 'lucide:pen',
      visible: isOwn,
      permission: 'notification.message-templates.update',
    },
    {
      key: 'override',
      title: t('notification.templates.action_override'),
      scope: 'row',
      icon: 'lucide:copy-plus',
      visible: row => canOverrideTemplate(asRow(row), isPlatformCaller()),
      permission: 'notification.message-templates.create',
    },
    {
      key: 'toggle',
      title: t('notification.templates.action_toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).isEnabled, asRow(row).name),
      visible: isOwn,
      permission: 'notification.message-templates.update',
    },
    {
      key: 'delete',
      title: t('notification.templates.action_delete'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:trash-2',
      confirm: true,
      confirmText: t('notification.templates.confirm_delete'),
      visible: isOwn,
      permission: 'notification.message-templates.delete',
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
      openCreate()
      break
    case 'view':
      if (row)
        void openDetail(row)
      break
    case 'edit':
      if (row)
        void openEdit(row)
      break
    case 'override':
      if (row)
        void openOverride(row)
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

// ── 详情 ─────────────────────────────────────────────────────────
const detailVisible = ref(false)
const currentDetail = ref<TemplateRow | null>(null)

/** 取到详情再打开，取不到只提示 */
async function openDetail(row: TemplateRow) {
  try {
    currentDetail.value = await templatesApi.get({ id: row.id })
    detailVisible.value = true
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.templates.msg_load_detail_failed'))
  }
}

// ── 新建 / 编辑 ─────────────────────────────────────────────────
const modalVisible = ref(false)
const submitting = ref(false)
const form = reactive<TemplateForm>(emptyTemplateForm())
/** 覆盖平台模板：照平台那份新建，编码、渠道与语言不改 */
const overriding = ref(false)
const modalTitle = computed(() => {
  if (form.id)
    return t('notification.templates.edit_title')
  return overriding.value
    ? t('notification.templates.override_title')
    : t('notification.templates.add_title')
})
/** 邮件与站内通知才有主题一栏 */
const subjectChannel = computed(() => hasSubject(form.channel))
/** 站内通知不分语言，没有这一栏 */
const languageChannel = computed(() => hasLanguage(form.channel))
/** 站内通知的主题即通知标题 */
const subjectLabel = computed(() => form.channel === 'InApp'
  ? t('notification.templates.form_notice_title')
  : t('notification.templates.form_subject'))
/** 正文的写法说明：机器人渠道写 Markdown，其余只讲变量 */
const contentHint = computed(() => form.channel === 'Bot' && form.contentFormat === 'Markdown'
  ? t('notification.templates.form_content_hint_bot')
  : t('notification.templates.form_content_hint'))
/** 编码、渠道与语言是否锁住：编辑与覆盖都不许改，改了就不是同一份模板 */
const codeLocked = computed(() => Boolean(form.id) || overriding.value)
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => templateProblems(t, form),
  root: editFormId,
})

/** 打开新建弹窗，表单与报错回到初始 */
function openCreate() {
  Object.assign(form, emptyTemplateForm())
  overriding.value = false
  fieldErrors.clear()
  modalVisible.value = true
}

/** 租户覆盖平台模板：照平台那份预填，保存时存成本侧的新模板 */
async function openOverride(row: TemplateRow) {
  // 预填的内容不带 ID，所以提交走的是新建
  try {
    Object.assign(form, toOverrideForm(await templatesApi.get({ id: row.id })))
    overriding.value = true
    fieldErrors.clear()
    modalVisible.value = true
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.templates.msg_load_failed'))
  }
}

/** 打开编辑弹窗，按最新详情回填；取不到就不开 */
async function openEdit(row: TemplateRow) {
  try {
    Object.assign(form, toTemplateForm(await templatesApi.get({ id: row.id })))
    overriding.value = false
    fieldErrors.clear()
    modalVisible.value = true
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.templates.msg_load_failed'))
  }
}

/** 换渠道；语言与主题随渠道显示或收起，正文格式换成新渠道的缺省，之后可以自己改 */
function changeChannel(value: unknown) {
  form.channel = value as TemplateChannel
  form.contentFormat = defaultContentFormat(form.channel)
}

/** 保存：新建（含覆盖平台模板）或整体修改，成功才关弹窗 */
async function onSubmit() {
  // 前端查出问题就停在这里，错误显示在字段下方
  if (!fieldErrors.check())
    return
  submitting.value = true
  try {
    // 有 ID 是编辑，没有是新建或覆盖
    if (form.id) {
      await templatesApi.update(toUpdateBody({ ...form, id: form.id }))
      toast.success(t('notification.templates.msg_update_success'))
    }
    else {
      await templatesApi.create(toCreateBody(form))
      toast.success(t('notification.templates.msg_create_success'))
    }
    modalVisible.value = false
    reload()
  }
  catch (error) {
    // 后端拒绝时弹窗不关，填好的内容还在，改完可以再提交
    toast.danger(errorText(error) || t('notification.templates.msg_save_failed'))
  }
  finally {
    submitting.value = false
  }
}

// ── 启停 / 删除 ─────────────────────────────────────────────────
/** 切换启停 */
async function toggleStatus(row: TemplateRow) {
  try {
    // 没有单独的启停接口，资源里取最新一份、改掉启用状态再整体保存
    await resource.updateStatus?.(row.id, !row.isEnabled)
    toast.success(t('notification.templates.msg_status_updated'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.templates.msg_status_update_failed'))
  }
}

/** 删除一份模板 */
async function removeRow(row: TemplateRow) {
  // 批量接口逐项返回结果，被拒时资源把原因抛成错误，走下面的提示
  try {
    await resource.remove?.(row.id)
    toast.success(t('notification.templates.msg_delete_success'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.templates.msg_delete_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <!-- 新建 / 编辑 -->
    <XEditModal v-model:show="modalVisible" :title="modalTitle" :loading="submitting" :form-id="editFormId" :width="760">
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="template-form" @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('code')" :required="!form.id">
          <XhFieldLabel>{{ t('notification.templates.form_code') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.code" name="code" clearable :max-length="64" :disabled="codeLocked" :placeholder="t('notification.templates.form_code_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot required>
          <XhFieldLabel>{{ t('notification.templates.form_channel') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect :value="form.channel" name="channel" :disabled="codeLocked" :options="channelOptions" @update:value="changeChannel" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('name')" :class="{ 'xh-span-2': !languageChannel }" required>
          <XhFieldLabel>{{ t('notification.templates.form_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.name" name="name" clearable :max-length="128" :placeholder="t('notification.templates.form_name_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-if="languageChannel" required>
          <XFieldLabel :help="t('notification.templates.form_language_hint')">
            {{ t('notification.templates.form_language') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.language" name="language" :disabled="codeLocked" :options="LOCALE_OPTIONS" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XFieldLabel :help="t('notification.templates.form_content_format_hint')">
            {{ t('notification.templates.form_content_format') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.contentFormat" name="contentFormat" :options="contentFormatOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.templates.form_order') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.order" name="order" :min="0" :max="100000" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="subjectChannel" class="xh-span-2">
          <XhFieldLabel>{{ subjectLabel }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.subject" name="subject" clearable :max-length="256" :placeholder="form.channel === 'Email' ? t('notification.templates.form_subject_placeholder') : undefined" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('content')" class="xh-span-2" required>
          <XFieldLabel :help="contentHint">
            {{ t('notification.templates.form_content') }}
          </XFieldLabel>
          <XhFieldControl :as-child="false">
            <XContentEditorField
              v-model="form.content"
              :title="t('notification.templates.form_content_modal_title')"
              :placeholder="t('notification.templates.form_content_placeholder')"
              :edit-text="t('notification.notifications.form_content_edit')"
              :confirm-text="t('common.actions.confirm')"
              :cancel-text="t('common.actions.cancel')"
              :count-label="(count: number) => t('notification.notifications.form_content_count', { count })"
              :plain-text="form.contentFormat === 'Html' ? htmlPlainText : undefined"
            >
              <template #editor="{ value, update }">
                <!-- HTML 写源码：富文本编辑器会清掉整页排版用的标签与内联样式 -->
                <XCodeEditor
                  v-if="form.contentFormat === 'Html'"
                  :value="value"
                  language="html"
                  height="100%"
                  :aria-label="t('notification.templates.form_content')"
                  @update:value="update"
                />
                <XMdEditor v-else-if="form.contentFormat === 'Markdown'" editor-id="message-template-content-editor" :model-value="value" @update:model-value="update" />
                <XInput
                  v-else
                  :value="value"
                  type="textarea"
                  :max-length="100000"
                  :placeholder="t('notification.templates.form_content_placeholder')"
                  :aria-label="t('notification.templates.form_content')"
                  @update:value="update"
                />
              </template>
            </XContentEditorField>
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('content') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-if="!form.id">
          <XhFieldLabel>{{ t('notification.templates.form_is_enabled') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.isEnabled" name="isEnabled" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('notification.templates.form_description') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.description" name="description" clearable :max-length="512" :placeholder="t('notification.templates.form_description_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('notification.templates.form_remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" name="remark" clearable :max-length="500" :placeholder="t('notification.templates.form_remark_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>

    <!-- 详情 -->
    <XhDialogRoot v-model:open="detailVisible">
      <XhDialogContent style="--xh-dialog-max-w: 45rem">
        <XhDialogHeader>
          <XhDialogTitle>{{ t('notification.templates.detail_title') }}</XhDialogTitle>
        </XhDialogHeader>
        <XhDialogCloseTrigger />
        <XhDialogBody v-if="currentDetail" class="template-detail">
          <XhDescriptionsRoot :columns="2" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.templates.detail_code') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.code }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.templates.detail_channel') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ templateChannelLabel(t, currentDetail.channel) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.templates.col_content_format') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ contentFormatLabel(t, currentDetail.contentFormat) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="hasLanguage(currentDetail.channel)">
              <XhDescriptionsLabel>{{ t('notification.templates.col_language') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ localeLabel(currentDetail.language) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.templates.detail_name') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.name }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.templates.detail_status') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ enabledLabel(t, currentDetail.isEnabled) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.templates.col_owner') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ ownerLabel(currentDetail) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
          <XhDescriptionsRoot :columns="1" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.templates.detail_subject') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.subject || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.templates.detail_description') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.description || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
          <div class="template-detail__caption">
            {{ t('notification.templates.detail_content_title') }}
          </div>
          <pre class="template-detail__content">{{ currentDetail.content }}</pre>
        </XhDialogBody>
      </XhDialogContent>
    </XhDialogRoot>
  </SchemaPage>
</template>

<style scoped>
.template-detail {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.template-detail__caption {
  font-size: var(--xh-text-secondary-size);
  color: var(--xh-fg-subtle);
}

/* 模板正文按源码显示：保留换行、限高滚动 */
.template-detail__content {
  max-height: 20rem;
  margin: 0;
  padding: var(--xh-space-3);
  overflow: auto;
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-text-secondary-size);
  line-height: 1.6;
  white-space: pre-wrap;
  word-break: break-word;
  background: var(--xh-bg-subtle);
  border: 1px solid var(--xh-border-subtle);
  border-radius: var(--xh-shape-inset);
}
</style>
