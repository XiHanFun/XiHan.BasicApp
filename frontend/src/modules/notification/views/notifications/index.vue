<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { NotificationDetail, NotificationForm, NotificationRow, ReadStats, RecipientRow, TenantDeliveryFilter, TenantDeliveryRow } from './notification'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance, XDataTableColumn } from '~/components'
import type { DeliveryChannel, NotificationRecipientFilter, NotificationTargetType } from '~/contracts'
import type { SelectOption } from '~/types'
import type { NotificationContentFormat as ShellContentFormat } from '~/types/enums'
import {
  XhButton,
  XhCheckboxGroupIndicator,
  XhCheckboxGroupItem,
  XhCheckboxGroupItemText,
  XhCheckboxGroupRoot,
  XhDescriptionsItem,
  XhDescriptionsLabel,
  XhDescriptionsRoot,
  XhDescriptionsValue,
  XhDrawerBody,
  XhDrawerCloseTrigger,
  XhDrawerContent,
  XhDrawerHeader,
  XhDrawerRoot,
  XhDrawerTitle,
  XhFieldControl,
  XhFieldErrorText,
  XhFieldLabel,
  XhFieldRoot,
  XhFormRoot,
  XhProgress,
  XhStatisticLabel,
  XhStatisticRoot,
  XhStatisticValue,
  XhSwitch,
  XhTagLabel,
  XhTagRoot,
} from '@xihan-ui/vue'
import { computed, h, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { htmlPlainText, IconPicker, NotificationContent, renderTag, SchemaPage, XContentEditorField, XDataTable, XDatePicker, XEditModal, XFieldLabel, XInput, XMdEditor, XPopconfirm, XRichTextEditor, XSegmented, XSelect, XTagsInput } from '~/components'
import { dialog, toast, useFieldErrors } from '~/composables'
import { NotificationContentFormat as CONTENT_FORMATS, DeliveryChannel as DELIVERY_CHANNELS, notifications as notificationsApi, NotificationPriority as PRIORITIES, NotificationTargetType as TARGET_TYPES, TenantAudience as TENANT_AUDIENCES, NotificationType as TYPES } from '~/contracts'
import { useAuthStore } from '~/stores'
import { downloadBlob, formatDate } from '~/utils'
import { contentFormatLabel, deliveryChannelLabel, errorText, notificationTypeLabel, notificationTypeTone, priorityLabel, targetTypeLabel, tenantAudienceLabel, tenantDeliveryStatusLabel, tenantDeliveryStatusTone } from '../../labels'
import {
  channelsFor,
  emptyNotificationForm,
  isTenantTarget,
  loadDepartmentOptions,
  loadEditionOptions,
  loadRecipients,
  loadRoleOptions,
  loadTenantDeliveries,
  loadTenantOptions,
  loadUnreadForExport,
  needsTargets,
  normalizeChannels,
  notificationProblems,
  notificationResource,
  pendingRecipients,
  readRate,
  RECIPIENT_PAGE_SIZE,
  recipientFilterLabel,
  recipientFilters,
  redeliverFailed,
  TENANT_DELIVERY_FILTERS,
  toCreateBody,
  toNotificationForm,
  toUpdateBody,
  unreadCsv,
} from './notification'

defineOptions({ name: 'NotificationNotificationsView' })

const { t } = useI18n()
const auth = useAuthStore()
const resource = notificationResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 重新取列表，保存、发布与删除成功后调用 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 行类型在 SchemaPage 边界放宽成 object，这里按本页的行类型取用 */
const asRow = (row: object) => row as NotificationRow
/** 平台一侧没有部门（后端拒绝按部门投递），表单不给这一档 */
const isPlatformCaller = () => auth.tenantId === null
/** 投给租户只在平台一侧、另要群发权限 */
const canBroadcast = computed(() => isPlatformCaller() && auth.can('notification.notifications.broadcast'))

// ── 选项 ─────────────────────────────────────────────────────────
const typeOptions = computed<SelectOption[]>(() => TYPES.map(type => ({
  label: notificationTypeLabel(t, type),
  value: type,
})))
const priorityOptions = computed<SelectOption[]>(() => PRIORITIES.map(priority => ({
  label: priorityLabel(t, priority),
  value: priority,
})))
const contentFormatOptions = computed<SelectOption[]>(() => CONTENT_FORMATS.map(format => ({
  label: contentFormatLabel(t, format),
  value: format,
})))
/** 展示用全集 */
const targetTypeOptions = computed<SelectOption[]>(() => TARGET_TYPES.map(type => ({
  label: targetTypeLabel(t, type),
  value: type,
})))
/** 表单可选目标：平台一侧没有部门；投给租户的只给有群发权限的平台用户 */
const formTargetTypeOptions = computed<SelectOption[]>(() => targetTypeOptions.value.filter((option) => {
  const type = option.value as NotificationTargetType
  if (type === 'Department')
    return !isPlatformCaller()
  return !isTenantTarget(type) || canBroadcast.value
}))
const audienceOptions = computed<SelectOption[]>(() => TENANT_AUDIENCES.map(audience => ({
  label: tenantAudienceLabel(t, audience),
  value: audience,
})))
const publishedOptions = computed<SelectOption[]>(() => [
  {
    label: t('notification.notifications.published'),
    value: 'true',
  },
  {
    label: t('notification.notifications.unpublished'),
    value: 'false',
  },
])

/** 已发布 / 未发布的标签 */
function publishedTag(published: boolean) {
  return renderTag(published
    ? t('notification.notifications.published')
    : t('notification.notifications.unpublished'), published ? 'success' : 'neutral')
}

/** 投递渠道的勾选项：站内信始终投递，固定勾选、不可取消 */
const deliveryChannelOptions = computed(() => DELIVERY_CHANNELS.map(channel => ({
  label: deliveryChannelLabel(t, channel),
  value: channel,
  disabled: channel === 'InApp',
})))

/**
 * 列表里的渠道标签
 * h() 节点不带页面 scope，样式写 :deep()
 */
function channelTags(channels: readonly DeliveryChannel[]) {
  return h('span', { class: 'notification-channels' }, normalizeChannels(channels).map(channel => renderTag(deliveryChannelLabel(t, channel), channel === 'InApp'
    ? 'neutral'
    : 'info')))
}

/** 详情里的渠道文案，用斜杠隔开 */
function formatChannels(channels: readonly DeliveryChannel[]): string {
  return normalizeChannels(channels).map(channel => deliveryChannelLabel(t, channel)).join(' / ')
}

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；可排序的只放后端白名单里的：发布时间、创建时间） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('notification.notifications.col_keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('notification.notifications.search_keyword_placeholder'),
    order: 0,
  },
  {
    key: 'title',
    title: t('notification.notifications.col_title'),
    dataType: 'string',
    minWidth: 220,
    order: 10,
  },
  {
    key: 'notificationType',
    title: t('notification.notifications.col_type'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    options: typeOptions.value,
    searchPlaceholder: t('notification.notifications.search_type_placeholder'),
    width: 110,
    order: 11,
    render: row => renderTag(notificationTypeLabel(t, asRow(row).notificationType), notificationTypeTone(asRow(row).notificationType)),
  },
  {
    key: 'targetType',
    title: t('notification.notifications.col_target_type'),
    dataType: 'enum',
    options: targetTypeOptions.value,
    width: 110,
    order: 12,
    render: row => targetTypeLabel(t, asRow(row).targetType),
  },
  {
    key: 'deliveryChannels',
    title: t('notification.notifications.col_delivery_channels'),
    dataType: 'string',
    width: 170,
    order: 13,
    render: row => channelTags(asRow(row).deliveryChannels),
  },
  {
    key: 'isPublished',
    title: t('notification.notifications.col_is_published'),
    dataType: 'enum',
    searchable: true,
    options: publishedOptions.value,
    searchPlaceholder: t('notification.notifications.search_published_placeholder'),
    width: 100,
    order: 14,
    render: row => publishedTag(asRow(row).isPublished),
  },
  {
    key: 'publishedAt',
    title: t('notification.notifications.col_send_time'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 15,
  },
  {
    key: 'expiresAt',
    title: t('notification.notifications.col_expiration_time'),
    dataType: 'datetime',
    minWidth: 170,
    order: 16,
  },
  {
    key: 'createdAt',
    title: t('notification.notifications.col_created_time'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 17,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'notification.notifications',
  pageName: t('notification.notifications.title'),
  exportPermission: 'notification.notifications.read',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('notification.notifications.action_create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'notification.notifications.create',
    },
    {
      key: 'view',
      title: t('notification.notifications.action_view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'stats',
      title: t('notification.notifications.action_stats'),
      scope: 'row',
      icon: 'lucide:bar-chart-3',
      permission: 'notification.notifications.read',
      visible: row => asRow(row).isPublished,
    },
    // 已发布的不能再改、不能重复发布（后端同样拒绝），入口随之收起
    {
      key: 'edit',
      title: t('notification.notifications.action_edit'),
      scope: 'row',
      icon: 'lucide:pen',
      permission: 'notification.notifications.update',
      visible: row => !asRow(row).isPublished,
    },
    {
      key: 'publish',
      title: t('notification.notifications.action_publish'),
      scope: 'row',
      tone: 'brand',
      icon: 'lucide:send',
      permission: 'notification.notifications.publish',
      visible: row => !asRow(row).isPublished,
    },
    {
      key: 'delete',
      title: t('notification.notifications.action_delete'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:trash-2',
      permission: 'notification.notifications.delete',
      confirm: true,
      confirmText: t('notification.notifications.confirm_delete'),
    },
  ],
}))

/** 分发页面与行操作；删除由 SchemaPage 先确认，发布在这里另弹带目标范围的确认框 */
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
    case 'stats':
      if (row)
        void openStats(row)
      break
    case 'edit':
      if (row)
        void openEdit(row)
      break
    case 'publish':
      if (row)
        confirmPublish(row)
      break
    case 'delete':
      if (row)
        void removeRow(row)
      break
  }
}

// ── 详情（抽屉） ─────────────────────────────────────────────────
const detailVisible = ref(false)
const currentDetail = ref<NotificationDetail | null>(null)

/** 取到详情再打开抽屉，取不到只提示 */
async function openDetail(row: NotificationRow) {
  try {
    currentDetail.value = await notificationsApi.get({ id: row.id })
    detailVisible.value = true
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.notifications.msg_load_detail_failed'))
  }
}

/** 布尔值显示成是 / 否 */
function yesNo(value: boolean): string {
  return value
    ? t('common.statuses.yes')
    : t('common.statuses.no')
}

// ── 角色 / 部门 / 套餐 / 租户目标的候选（选到这一档时取一次） ──────
const targetOptions = reactive<Partial<Record<NotificationTargetType, SelectOption[]>>>({})
const targetLoaders: Partial<Record<NotificationTargetType, () => Promise<SelectOption[]>>> = {
  Role: loadRoleOptions,
  Department: loadDepartmentOptions,
  Editions: loadEditionOptions,
  Tenants: loadTenantOptions,
}
const targetLoading = ref(false)
/** 候选已经取到的目标类型；取失败的不记，再选到时会重取 */
const loadedTargets = new Set<NotificationTargetType>()

/** 选目标对象的字段名随目标类型 */
function targetIdsLabel(type: NotificationTargetType): string {
  switch (type) {
    case 'Role': return t('notification.notifications.form_role_ids')
    case 'Editions': return t('notification.notifications.form_edition_ids')
    case 'Tenants': return t('notification.notifications.form_tenant_ids')
    default: return t('notification.notifications.form_department_ids')
  }
}

/** 需要从候选里选的目标类型，第一次选到时取一次候选 */
async function ensureTargetOptions(type: NotificationTargetType) {
  const loader = targetLoaders[type]
  // 全员、全部租户与手填用户 ID 没有候选；取过的直接用
  if (!loader || loadedTargets.has(type))
    return
  targetLoading.value = true
  try {
    targetOptions[type] = await loader()
    // 取成功才记下，失败了下次还能再取
    loadedTargets.add(type)
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.notifications.msg_load_targets_failed'))
  }
  finally {
    targetLoading.value = false
  }
}

// ── 新建 / 编辑（未发布才可） ────────────────────────────────────
const modalVisible = ref(false)
const submitting = ref(false)
const form = reactive<NotificationForm>(emptyNotificationForm())
/** 正文编辑器随格式换：Markdown 用 Markdown 编辑器，HTML 用富文本编辑器，纯文本用文本框 */
const isMarkdownContent = computed(() => form.contentFormat === 'Markdown')
const isHtmlContent = computed(() => form.contentFormat === 'Html')
/** 投给租户的不走机器人渠道，勾选项随之禁用 */
const formChannelOptions = computed(() => deliveryChannelOptions.value.map(option => (option.value === 'Bot' && isTenantTarget(form.targetType)
  ? { ...option, disabled: true }
  : option)))
const modalTitle = computed(() => (form.id
  ? t('notification.notifications.edit_title')
  : t('notification.notifications.add_title')))
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => notificationProblems(t, form),
  root: editFormId,
})

/** 打开新建弹窗，表单与报错回到初始 */
function openCreate() {
  Object.assign(form, emptyNotificationForm())
  fieldErrors.clear()
  modalVisible.value = true
}

/** 打开编辑弹窗，按最新详情回填 */
async function openEdit(row: NotificationRow) {
  try {
    const detail = await notificationsApi.get({ id: row.id })
    // 列表打开之后别人可能已经发布：已发布的不能改，刷新列表让按钮跟上
    if (detail.isPublished) {
      toast.warning(t('notification.notifications.msg_published_cannot_edit'))
      reload()
      return
    }
    Object.assign(form, toNotificationForm(detail))
    fieldErrors.clear()
    // 候选边开弹窗边取，到了才显示出已选对象的名称
    void ensureTargetOptions(form.targetType)
    modalVisible.value = true
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.notifications.msg_load_failed'))
  }
}

/** 换目标类型即清空已选对象：角色、部门、用户、套餐与租户的 ID 不通用；投给租户的去掉机器人渠道 */
function changeTargetType(value: unknown) {
  form.targetType = value as NotificationTargetType
  form.targetIds = []
  form.deliveryChannels = channelsFor(form.targetType, form.deliveryChannels)
  void ensureTargetOptions(form.targetType)
}

/** 记下选中的目标对象；清空时控件给的不是数组 */
function changeTargetIds(value: unknown) {
  form.targetIds = Array.isArray(value)
    ? value.map(String)
    : []
}

/** 勾选渠道：站内信总在内 */
function changeChannels(value: string[]) {
  form.deliveryChannels = channelsFor(form.targetType, value)
}

/** 保存草稿：新建或整体修改，成功才关弹窗；发布是另一步 */
async function onSubmit() {
  // 前端查出问题就停在这里，错误显示在字段下方
  if (!fieldErrors.check())
    return
  submitting.value = true
  try {
    // 有 ID 是编辑，没有是新建
    if (form.id) {
      await notificationsApi.update(toUpdateBody({ ...form, id: form.id }))
      toast.success(t('notification.notifications.msg_update_success'))
    }
    else {
      await notificationsApi.create(toCreateBody(form))
      toast.success(t('notification.notifications.msg_create_success'))
    }
    modalVisible.value = false
    reload()
  }
  catch (error) {
    // 后端拒绝时弹窗不关，填好的内容还在
    toast.danger(errorText(error) || t('notification.notifications.msg_save_failed'))
  }
  finally {
    submitting.value = false
  }
}

// ── 发布（确认对话框；目标范围沿用草稿里设定的） ─────────────────
/** 发布前确认：说清投给谁再让人点，发布后不能再编辑 */
function confirmPublish(row: NotificationRow) {
  const target = isTenantTarget(row.targetType)
    ? t('notification.notifications.publish_target_tenants')
    : row.targetType === 'All'
      ? t('notification.notifications.publish_target_all')
      : t('notification.notifications.publish_target_user')
  void dialog.confirm({
    badge: 'warning',
    title: t('notification.notifications.publish_dialog_title'),
    content: t('notification.notifications.publish_confirm_content', { title: row.title, target }),
    okText: t('notification.notifications.publish_positive'),
    cancelText: t('common.actions.cancel'),
    // 用户确认后才发布：草稿 → 已发布
    onOk: async () => {
      try {
        const result = await notificationsApi.publish({ id: row.id })
        // 投给租户的只是排队、由后台逐个租户投递，给的是租户数；其余当场送达，给的是人数
        toast.success(result.tenantCount === null || result.tenantCount === undefined
          ? t('notification.notifications.msg_publish_success', { count: result.recipientCount })
          : t('notification.notifications.msg_publish_queued', { count: result.tenantCount }))
        reload()
      }
      catch (error) {
        toast.danger(errorText(error) || t('notification.notifications.msg_publish_failed'))
      }
    },
  })
}

// ── 删除 ─────────────────────────────────────────────────────────
/** 删除一条通知；已发布的连同各人收件箱里的那一条一起删 */
async function removeRow(row: NotificationRow) {
  // 批量接口逐项返回结果，被拒时资源把原因抛成错误，走下面的提示
  try {
    await resource.remove?.(row.id)
    toast.success(t('notification.notifications.msg_delete_success'))
    reload()
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.notifications.msg_delete_failed'))
  }
}

// ── 运营数据（抽屉） ─────────────────────────────────────────────
const statsVisible = ref(false)
const statsLoading = ref(false)
/** 抽屉里正在看的通知；broadcast 表示投给租户，决定看投递情况还是接收人 */
const statsRow = ref<{ id: string, title: string, broadcast: boolean } | null>(null)
const readStats = ref<ReadStats | null>(null)
const recipientFilter = ref<NotificationRecipientFilter>('Unread')
const recipients = ref<RecipientRow[]>([])
const recipientTotal = ref(0)
const recipientPage = ref(1)
const remindLoading = ref(false)
const exportLoading = ref(false)
// 群发：接收人在各租户里，这里看逐租户的投递
const deliveryFilter = ref<TenantDeliveryFilter>('All')
const deliveries = ref<TenantDeliveryRow[]>([])
const deliveryTotal = ref(0)
const deliveryPage = ref(1)
const redeliverLoading = ref(false)
const isBroadcastStats = computed(() => statsRow.value?.broadcast ?? false)
const tenantSummary = computed(() => readStats.value?.tenants ?? null)
/** 投递失败的租户数 */
const failedTenants = computed(() => tenantSummary.value?.failed ?? 0)
/** 有失败的租户、且有群发权限才给重投 */
const canRedeliver = computed(() => canBroadcast.value && failedTenants.value > 0)
/** 群发的人数由后台定时汇总：说明最近一次统计的时间，还没统计过的另给一句 */
const tenantStatsNote = computed(() => (tenantSummary.value?.statsAt
  ? t('notification.notifications.stats_tenant_note', {
      time: formatDate(tenantSummary.value.statsAt),
    })
  : t('notification.notifications.stats_tenant_note_pending')))
const deliveryFilterOptions = computed(() => TENANT_DELIVERY_FILTERS.map(filter => ({
  label: filter === 'All'
    ? t('notification.notifications.stats_filter_all')
    : tenantDeliveryStatusLabel(t, filter),
  value: filter,
})))

const statsTitle = computed(() => (statsRow.value
  ? `${t('notification.notifications.stats_title')} · ${statsRow.value.title}`
  : t('notification.notifications.stats_title')))
const statsReadRate = computed(() => (readStats.value
  ? readRate(readStats.value)
  : 0))
const canRemind = computed(() => auth.can('notification.notifications.publish'))
/** 催办前的确认：说清推给多少人，要求确认的通知连没确认的一起算 */
const remindConfirmText = computed(() => (readStats.value
  ? t(readStats.value.needConfirm
      ? 'notification.notifications.stats_remind_confirm_pending'
      : 'notification.notifications.stats_remind_confirm', {
      count: pendingRecipients(readStats.value),
    })
  : ''))
const recipientFilterOptions = computed(() => recipientFilters(readStats.value?.needConfirm ?? false).map(filter => ({
  label: recipientFilterLabel(t, filter),
  value: filter,
})))

const recipientColumns = computed<XDataTableColumn<RecipientRow>[]>(() => [
  {
    key: 'userName',
    title: t('notification.notifications.col_user_name'),
    minWidth: 140,
  },
  {
    key: 'displayName',
    title: t('notification.notifications.col_display_name'),
    minWidth: 120,
    render: row => row.displayName || '-',
  },
  {
    key: 'status',
    title: t('notification.notifications.col_status'),
    width: 90,
    render: row => (row.status === 'Read'
      ? renderTag(t('notification.notifications.stats_read'), 'success')
      : renderTag(t('notification.notifications.stats_unread'), 'warning')),
  },
  {
    key: 'receivedAt',
    title: t('notification.notifications.col_received_time'),
    minWidth: 170,
    render: row => formatDate(row.receivedAt),
  },
  {
    key: 'readAt',
    title: t('notification.notifications.col_read_time'),
    minWidth: 170,
    render: row => formatDate(row.readAt),
  },
  ...(readStats.value?.needConfirm
    ? [
        {
          key: 'confirmedAt',
          title: t('notification.notifications.col_confirm_time'),
          minWidth: 170,
          render: (row: RecipientRow) => formatDate(row.confirmedAt),
        },
      ]
    : []),
])

const deliveryColumns = computed<XDataTableColumn<TenantDeliveryRow>[]>(() => [
  {
    key: 'tenantName',
    title: t('notification.notifications.col_tenant_name'),
    minWidth: 140,
  },
  {
    key: 'tenantId',
    title: t('notification.notifications.col_tenant_id'),
    minWidth: 110,
  },
  {
    key: 'status',
    title: t('notification.notifications.col_status'),
    width: 90,
    render: row => renderTag(tenantDeliveryStatusLabel(t, row.status), tenantDeliveryStatusTone(row.status)),
  },
  // 失败的行最要紧的是原因：紧跟状态，过长截断，悬停看全文
  {
    key: 'errorMessage',
    title: t('notification.notifications.col_failure_reason'),
    minWidth: 220,
    ellipsis: true,
    render: row => (row.errorMessage
      ? h('span', { title: row.errorMessage }, row.errorMessage)
      : '-'),
  },
  {
    key: 'recipientCount',
    title: t('notification.notifications.stats_recipient'),
    width: 80,
  },
  {
    key: 'readCount',
    title: t('notification.notifications.stats_read'),
    width: 80,
  },
  ...(readStats.value?.needConfirm
    ? [
        {
          key: 'confirmedCount',
          title: t('notification.notifications.stats_confirm'),
          width: 80,
        },
      ]
    : []),
  {
    key: 'deliveredAt',
    title: t('notification.notifications.col_delivered_time'),
    minWidth: 170,
    render: row => formatDate(row.deliveredAt),
  },
])

/** 取一页逐租户的投递，取到了才换页码 */
async function fetchDeliveries(id: string, page: number) {
  const result = await loadTenantDeliveries(id, deliveryFilter.value, page)
  deliveries.value = result.items
  deliveryTotal.value = Number(result.total)
  deliveryPage.value = page
}

/** 取一页接收人，取到了才换页码 */
async function fetchRecipients(id: string, page: number) {
  const result = await loadRecipients(id, recipientFilter.value, page)
  recipients.value = result.items
  recipientTotal.value = Number(result.total)
  recipientPage.value = page
}

/** 打开运营数据抽屉：统计与第一页明细一起取 */
async function openStats(row: NotificationRow) {
  // 投给租户的看逐租户投递，其余看接收人，两套明细只取用得着的那套
  const broadcast = isTenantTarget(row.targetType)
  statsRow.value = { id: row.id, title: row.title, broadcast }
  // 筛选、明细与页码全部回到初始，免得露出上一条通知的数据
  readStats.value = null
  recipientFilter.value = 'Unread'
  recipients.value = []
  recipientTotal.value = 0
  recipientPage.value = 1
  deliveryFilter.value = 'All'
  deliveries.value = []
  deliveryTotal.value = 0
  deliveryPage.value = 1
  statsVisible.value = true
  statsLoading.value = true
  try {
    const [stats] = await Promise.all([
      notificationsApi.readStats({ id: row.id }),
      broadcast
        ? fetchDeliveries(row.id, 1)
        : fetchRecipients(row.id, 1),
    ])
    readStats.value = stats
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.notifications.msg_load_failed'))
  }
  finally {
    statsLoading.value = false
  }
}

/** 翻接收人的页；换筛选也走这里 */
async function changeRecipients(page: number) {
  // 抽屉还没打开过，没有要查的通知
  if (!statsRow.value)
    return
  statsLoading.value = true
  try {
    await fetchRecipients(statsRow.value.id, page)
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.notifications.msg_load_failed'))
  }
  finally {
    statsLoading.value = false
  }
}

/** 换接收人筛选，回到第一页 */
function changeRecipientFilter(value: NotificationRecipientFilter) {
  recipientFilter.value = value
  void changeRecipients(1)
}

/** 翻租户投递的页；换筛选也走这里 */
async function changeDeliveries(page: number) {
  if (!statsRow.value)
    return
  statsLoading.value = true
  try {
    await fetchDeliveries(statsRow.value.id, page)
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.notifications.msg_load_failed'))
  }
  finally {
    statsLoading.value = false
  }
}

/** 换投递状态筛选，回到第一页 */
function changeDeliveryFilter(value: TenantDeliveryFilter) {
  deliveryFilter.value = value
  void changeDeliveries(1)
}

/** 重投全部失败的租户：改回排队，后台作业随即投递 */
async function confirmRedeliver() {
  const row = statsRow.value
  if (!row)
    return
  redeliverLoading.value = true
  try {
    const count = await redeliverFailed(row.id)
    toast.success(t('notification.notifications.stats_redeliver_success', { count }))
    // 失败的改回排队后数字都变了，统计与明细一起重取
    readStats.value = await notificationsApi.readStats({ id: row.id })
    await fetchDeliveries(row.id, 1)
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.notifications.stats_redeliver_failed'))
  }
  finally {
    redeliverLoading.value = false
  }
}

/** 催办：再推一次给还没读（要求确认的还包括没确认）的人，收件箱不会多出一条 */
async function confirmRemind() {
  const row = statsRow.value
  if (!row)
    return
  remindLoading.value = true
  try {
    const result = await notificationsApi.remind({ id: row.id })
    toast.success(t('notification.notifications.stats_remind_success', { count: result.recipientCount }))
    // 催办期间可能又有人读了，顺便取最新的统计
    readStats.value = await notificationsApi.readStats({ id: row.id })
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.notifications.stats_remind_failed'))
  }
  finally {
    remindLoading.value = false
  }
}

/** 把未读人员导出成 CSV，在浏览器里生成 */
async function exportUnread() {
  const row = statsRow.value
  if (!row)
    return
  exportLoading.value = true
  try {
    const { rows, truncated } = await loadUnreadForExport(row.id)
    // 人数超过导出上限：照样导出前一部分，但说清没导全
    if (truncated)
      toast.warning(t('notification.notifications.stats_export_truncated'))
    const header = [
      t('notification.notifications.col_user_name'),
      t('notification.notifications.col_display_name'),
      t('notification.notifications.col_received_time'),
    ] as const
    const csv = unreadCsv(header, rows, value => formatDate(value))
    downloadBlob(new Blob([csv], { type: 'text/csv;charset=utf-8' }), `unread-users-${row.id}.csv`)
  }
  catch (error) {
    toast.danger(errorText(error) || t('notification.notifications.stats_export_failed'))
  }
  finally {
    exportLoading.value = false
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <!-- 新建 / 编辑 -->
    <XEditModal v-model:show="modalVisible" :title="modalTitle" :loading="submitting" :form-id="editFormId" :width="760">
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="notification-form" @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('title')" class="xh-span-2" required>
          <XhFieldLabel>{{ t('notification.notifications.form_title') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.title" name="title" clearable :max-length="200" :placeholder="t('notification.notifications.form_title_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('title') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_priority') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.priority" name="priority" :options="priorityOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_content_format') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.contentFormat" name="contentFormat" :options="contentFormatOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('notification.notifications.form_content') }}</XhFieldLabel>
          <XhFieldControl :as-child="false">
            <XContentEditorField
              v-model="form.content"
              :title="t('notification.notifications.form_content_drawer_title')"
              :placeholder="t('notification.notifications.form_content_placeholder')"
              :edit-text="t('notification.notifications.form_content_edit')"
              :confirm-text="t('common.actions.confirm')"
              :cancel-text="t('common.actions.cancel')"
              :count-label="(count: number) => t('notification.notifications.form_content_count', { count })"
              :plain-text="isHtmlContent ? htmlPlainText : undefined"
            >
              <template #editor="{ value, update }">
                <XMdEditor v-if="isMarkdownContent" editor-id="notification-content-editor" :model-value="value" @update:model-value="update" />
                <XRichTextEditor
                  v-else-if="isHtmlContent"
                  :model-value="value"
                  :placeholder="t('notification.notifications.form_content_placeholder')"
                  :aria-label="t('notification.notifications.form_content')"
                  autofocus
                  @update:model-value="update"
                />
                <XInput v-else :value="value" type="textarea" :placeholder="t('notification.notifications.form_content_placeholder')" @update:value="update" />
              </template>
            </XContentEditorField>
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.notificationType" name="notificationType" :options="typeOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_target_type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect :value="form.targetType" name="targetType" :options="formTargetTypeOptions" @update:value="changeTargetType" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XFieldLabel :help="t('notification.notifications.form_delivery_channels_hint')">
            {{ t('notification.notifications.form_delivery_channels') }}
          </XFieldLabel>
          <XhFieldControl>
            <XhCheckboxGroupRoot class="notification-channel-picker" orientation="horizontal" name="deliveryChannels" :value="form.deliveryChannels" @update:value="changeChannels">
              <XhCheckboxGroupItem v-for="option in formChannelOptions" :key="option.value" :value="option.value" :disabled="option.disabled">
                <XhCheckboxGroupIndicator />
                <XhCheckboxGroupItemText>{{ option.label }}</XhCheckboxGroupItemText>
              </XhCheckboxGroupItem>
            </XhCheckboxGroupRoot>
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="form.targetType === 'User'" :invalid="fieldErrors.invalid('targetIds')" class="xh-span-2" required>
          <XhFieldLabel>{{ t('notification.notifications.form_user_ids') }}</XhFieldLabel>
          <XhFieldControl>
            <XTagsInput v-model:value="form.targetIds" :placeholder="t('notification.notifications.form_user_ids_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('targetIds') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-else-if="needsTargets(form.targetType)" :invalid="fieldErrors.invalid('targetIds')" class="xh-span-2" required>
          <XhFieldLabel>{{ targetIdsLabel(form.targetType) }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect :value="form.targetIds" name="targetIds" multiple clearable :loading="targetLoading" :options="targetOptions[form.targetType] ?? []" @update:value="changeTargetIds" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('targetIds') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-if="isTenantTarget(form.targetType)" class="xh-span-2">
          <XFieldLabel :help="t('notification.notifications.form_tenant_audience_hint')">
            {{ t('notification.notifications.form_tenant_audience') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.tenantAudience" name="tenantAudience" :options="audienceOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_icon') }}</XhFieldLabel>
          <XhFieldControl :as-child="false">
            <IconPicker v-model="form.icon" :placeholder="t('notification.notifications.form_icon_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_link') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.link" name="link" clearable :max-length="500" :placeholder="t('notification.notifications.form_link_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_start_time') }}</XhFieldLabel>
          <XhFieldControl>
            <XDatePicker v-model:value="form.startsAt" show-time clearable />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XFieldLabel :help="t('notification.notifications.form_expiration_placeholder')">
            {{ t('notification.notifications.form_expiration_time') }}
          </XFieldLabel>
          <XhFieldControl>
            <XDatePicker v-model:value="form.expiresAt" show-time clearable />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_need_confirm') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.needConfirm" name="needConfirm" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_mandatory') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.isMandatory" name="isMandatory" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_banner') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.isBanner" name="isBanner" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('notification.notifications.form_popup') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="form.isPopup" name="isPopup" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>

    <!-- 详情（抽屉） -->
    <XhDrawerRoot v-model:open="detailVisible" placement="right">
      <XhDrawerContent style="--xh-drawer-size: 35rem">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ t('notification.notifications.detail_title') }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody v-if="currentDetail" class="xh-overlay-body">
          <XhDescriptionsRoot :columns="2" variant="outline" size="sm">
            <XhDescriptionsItem class="notification-detail__wide">
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.title') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.title }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.type') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ notificationTypeLabel(t, currentDetail.notificationType) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.target_type') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ targetTypeLabel(t, currentDetail.targetType) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="isTenantTarget(currentDetail.targetType)">
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.tenant_audience') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ tenantAudienceLabel(t, currentDetail.tenantAudience) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.delivery_channels') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatChannels(currentDetail.deliveryChannels) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.is_published') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <XhTagRoot variant="subtle" size="sm" :tone="currentDetail.isPublished ? 'success' : 'neutral'">
                  <XhTagLabel>
                    {{ currentDetail.isPublished ? t('notification.notifications.published') : t('notification.notifications.unpublished') }}
                  </XhTagLabel>
                </XhTagRoot>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.priority') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ priorityLabel(t, currentDetail.priority) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.need_confirm') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ yesNo(currentDetail.needConfirm) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.mandatory') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ yesNo(currentDetail.isMandatory) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.banner') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ yesNo(currentDetail.isBanner) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.popup') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ yesNo(currentDetail.isPopup) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.start_time') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(currentDetail.startsAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.send_time') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(currentDetail.publishedAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.expiration_time') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.expiresAt ? formatDate(currentDetail.expiresAt) : t('notification.notifications.never_expire') }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.icon') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.icon || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.link') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.link || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.business_type') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.businessType || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.business_id') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.businessId || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.created_time') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(currentDetail.createdAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem class="notification-detail__wide">
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.remark') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ currentDetail.remark || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem class="notification-detail__wide">
              <XhDescriptionsLabel>{{ t('notification.notifications.detail.label.content') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <NotificationContent
                  v-if="currentDetail.content"
                  :content="currentDetail.content"
                  :format="currentDetail.contentFormat as ShellContentFormat"
                />
                <span v-else>{{ t('notification.notifications.detail_no_content') }}</span>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
        </XhDrawerBody>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 运营数据（抽屉） -->
    <XhDrawerRoot v-model:open="statsVisible" placement="right">
      <XhDrawerContent style="--xh-drawer-size: 45rem">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ statsTitle }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body">
          <div v-if="readStats" class="notification-stats" data-testid="notification-stats">
            <!-- 统计区 -->
            <div class="notification-stats__cards">
              <XhStatisticRoot>
                <XhStatisticLabel>{{ t('notification.notifications.stats_recipient') }}</XhStatisticLabel>
                <XhStatisticValue>{{ readStats.recipientCount }}</XhStatisticValue>
              </XhStatisticRoot>
              <XhStatisticRoot>
                <XhStatisticLabel>{{ t('notification.notifications.stats_read') }}</XhStatisticLabel>
                <XhStatisticValue>{{ readStats.readCount }}</XhStatisticValue>
              </XhStatisticRoot>
              <XhStatisticRoot>
                <XhStatisticLabel>{{ t('notification.notifications.stats_unread') }}</XhStatisticLabel>
                <XhStatisticValue>{{ readStats.unreadCount }}</XhStatisticValue>
              </XhStatisticRoot>
              <XhStatisticRoot v-if="readStats.needConfirm">
                <XhStatisticLabel>{{ t('notification.notifications.stats_confirm') }}</XhStatisticLabel>
                <XhStatisticValue>{{ readStats.confirmedCount }}</XhStatisticValue>
              </XhStatisticRoot>
            </div>
            <div v-if="tenantSummary" class="notification-stats__cards" data-testid="notification-tenant-summary">
              <XhStatisticRoot>
                <XhStatisticLabel>{{ t('notification.notifications.stats_tenant_total') }}</XhStatisticLabel>
                <XhStatisticValue>{{ tenantSummary.total }}</XhStatisticValue>
              </XhStatisticRoot>
              <XhStatisticRoot>
                <XhStatisticLabel>{{ t('notification.notifications.delivery_delivered') }}</XhStatisticLabel>
                <XhStatisticValue>{{ tenantSummary.delivered }}</XhStatisticValue>
              </XhStatisticRoot>
              <XhStatisticRoot>
                <XhStatisticLabel>{{ t('notification.notifications.delivery_failed') }}</XhStatisticLabel>
                <XhStatisticValue>{{ tenantSummary.failed }}</XhStatisticValue>
              </XhStatisticRoot>
              <XhStatisticRoot>
                <XhStatisticLabel>{{ t('notification.notifications.delivery_pending') }}</XhStatisticLabel>
                <XhStatisticValue>{{ tenantSummary.pending }}</XhStatisticValue>
              </XhStatisticRoot>
            </div>
            <div class="notification-stats__rate">
              <span class="notification-stats__rate-label">{{ t('notification.notifications.stats_read_rate') }}</span>
              <XhProgress
                class="notification-stats__rate-bar"
                semantics="meter"
                :value="statsReadRate"
                :value-text="`${statsReadRate}%`"
                :aria-label="t('notification.notifications.stats_read_rate')"
              />
              <span class="notification-stats__rate-value">{{ statsReadRate }}%</span>
            </div>
            <p v-if="tenantSummary" class="notification-stats__note">
              {{ tenantStatsNote }}
            </p>
            <!-- 操作区 -->
            <div v-if="isBroadcastStats && canRedeliver" class="notification-stats__ops">
              <XPopconfirm :description="t('notification.notifications.stats_redeliver_confirm', { count: failedTenants })" @confirm="confirmRedeliver">
                <template #trigger>
                  <XhButton variant="link" size="sm" class="xh-link-button" :loading="redeliverLoading">
                    {{ t('notification.notifications.stats_redeliver') }}
                  </XhButton>
                </template>
              </XPopconfirm>
            </div>
            <div v-else-if="!isBroadcastStats" class="notification-stats__ops">
              <XPopconfirm v-if="canRemind" :description="remindConfirmText" @confirm="confirmRemind">
                <template #trigger>
                  <XhButton variant="link" size="sm" class="xh-link-button" :loading="remindLoading">
                    {{ t('notification.notifications.stats_remind') }}
                  </XhButton>
                </template>
              </XPopconfirm>
              <XhButton variant="link" size="sm" class="xh-link-button" :loading="exportLoading" @click="exportUnread">
                {{ t('notification.notifications.stats_export') }}
              </XhButton>
            </div>
            <!-- 租户投递（群发） -->
            <template v-if="isBroadcastStats">
              <div class="notification-stats__section">
                <span class="notification-stats__section-title">{{ t('notification.notifications.stats_tenant_deliveries') }}</span>
                <XSegmented :value="deliveryFilter" :options="deliveryFilterOptions" @update:value="changeDeliveryFilter" />
              </div>
              <XDataTable
                :columns="deliveryColumns"
                :data="deliveries"
                :loading="statsLoading"
                :row-key="(row: TenantDeliveryRow) => row.tenantId"
                :pagination="{
                  page: deliveryPage,
                  pageSize: RECIPIENT_PAGE_SIZE,
                  itemCount: deliveryTotal,
                  onUpdatePage: changeDeliveries,
                  compact: true,
                }"
              />
            </template>
            <!-- 接收人员 -->
            <div v-if="!isBroadcastStats" class="notification-stats__section">
              <span class="notification-stats__section-title">{{ t('notification.notifications.stats_recipients') }}</span>
              <XSegmented :value="recipientFilter" :options="recipientFilterOptions" @update:value="changeRecipientFilter" />
            </div>
            <XDataTable
              v-if="!isBroadcastStats"
              :columns="recipientColumns"
              :data="recipients"
              :loading="statsLoading"
              :row-key="(row: RecipientRow) => row.userId"
              :pagination="{
                page: recipientPage,
                pageSize: RECIPIENT_PAGE_SIZE,
                itemCount: recipientTotal,
                onUpdatePage: changeRecipients,
                compact: true,
              }"
            />
          </div>
        </XhDrawerBody>
      </XhDrawerContent>
    </XhDrawerRoot>
  </SchemaPage>
</template>

<style scoped>
/* 列表里的渠道标签：h() 渲染的节点不带页面 scope，经 :deep() 命中 */
:deep(.notification-channels) {
  display: inline-flex;
  flex-wrap: wrap;
  gap: var(--xh-space-1);
}

.notification-channel-picker {
  --xh-checkbox-group-gap: var(--xh-space-3);
}

/* 描述列表里跨两列的项（标题、备注、正文） */
.notification-detail__wide {
  grid-column: span 2;
}

.notification-stats {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
}

.notification-stats__cards {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 7.5rem), 1fr));
  gap: var(--xh-space-3);
}

.notification-stats__rate {
  display: flex;
  align-items: center;
  gap: var(--xh-space-3);
}

.notification-stats__rate-label,
.notification-stats__rate-value {
  flex: none;
  font-size: var(--xh-text-secondary-size);
  color: var(--xh-fg-subtle);
}

.notification-stats__rate-value {
  font-variant-numeric: tabular-nums;
}

.notification-stats__rate-bar {
  flex: 1;
  min-width: 0;
}

.notification-stats__note {
  margin: 0;
  font-size: var(--xh-text-secondary-size);
  color: var(--xh-fg-subtle);
}

.notification-stats__ops {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-3);
}

.notification-stats__section {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: var(--xh-space-2);
}

.notification-stats__section-title {
  font-size: var(--xh-font-size-md);
  font-weight: var(--xh-font-weight-semibold);
}
</style>
