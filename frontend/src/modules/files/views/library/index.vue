<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { FileUploadFileRejectDetails } from '@xihan-ui/headless'
import type { FileUploadRequest } from '@xihan-ui/vue'
import type { FileDetailsForm, FileRow, FileStorageRow, PreviewKind } from './file-library'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance, XDataTableColumn } from '~/components'
import type { SelectOption } from '~/types'
import { createHighlighter } from '@xihan-ui/code-highlight'
import { createStreamRenderer } from '@xihan-ui/markdown'
import {
  XhButton,
  XhButtonIndicator,
  XhButtonLabel,
  XhCodeViewCode,
  XhCodeViewPre,
  XhCodeViewRoot,
  XhDescriptionsItem,
  XhDescriptionsLabel,
  XhDescriptionsRoot,
  XhDescriptionsValue,
  XhDialogBody,
  XhDialogCloseTrigger,
  XhDialogContent,
  XhDialogDescription,
  XhDialogFooter,
  XhDialogHeader,
  XhDialogRoot,
  XhDialogTitle,
  XhDrawerBody,
  XhDrawerCloseTrigger,
  XhDrawerContent,
  XhDrawerFooter,
  XhDrawerHeader,
  XhDrawerRoot,
  XhDrawerTitle,
  XhFieldControl,
  XhFieldLabel,
  XhFieldRoot,
  XhFileUploadDropzone,
  XhFileUploadHiddenInput,
  XhFileUploadRoot,
  XhMarkdownStreamContent,
  XhMarkdownStreamRoot,
  XhSwitch,
} from '@xihan-ui/vue'
import { computed, h, onBeforeUnmount, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { actionConfirmText, Icon, renderTag, SchemaPage, XDataTable, XDatePicker, XIconButton, XInput, XSelect } from '~/components'
import { confirmDanger, dialog, islandStart, toast } from '~/composables'
import { files as filesApi, storageConfigs as storageConfigsApi } from '~/contracts'
import { typeRejectionOf, uploadAccept, uploadFile } from '~/files'
import { usePermission } from '~/hooks'
import { LONG_TIMEOUT_MS, throwOnFailed } from '~/request'
import { formatDate, formatFileSize } from '~/utils'
import { downloadFile, fetchFileBlob, fileLink } from '../../api'
import { storageTypeLabel } from '../storage-configs/storage-config'
import {
  accessLevelLabel,
  canPreview,
  canSetPrimary,
  defaultExpiry,
  emptyDetailsForm,
  FILE_ACCESS_LEVELS,
  FILE_KINDS,
  FILE_SOURCES,
  FILE_STATUSES,
  fileResource,
  fileStatusLabel,
  fileStatusTone,
  isTextPreview,
  kindIcon,
  kindLabel,
  PREVIEW_TEXT_MAX_BYTES,
  previewKindOf,
  sourceLabel,
  storageReasonLabel,
  storageStatusLabel,
  storageStatusTone,
  storageToggleTarget,
  textLangOf,
  toCsvTable,
  toDetailsForm,
  toFileDetails,
  uploadFailureDetail,
} from './file-library'

defineOptions({ name: 'FilesLibraryView' })

const { t } = useI18n()
const { hasPermission } = usePermission()
const resource = fileResource()

const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 按当前查询条件重新取列表 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 列配置与动作给的行不带类型，转成本页的行类型 */
const asRow = (row: object) => row as FileRow
/** 文件的显示名：原始文件名，没有就用系统文件名 */
const displayName = (file: FileRow) => file.originalName || file.name
const kindOptions = computed<SelectOption[]>(() => FILE_KINDS.map(kind => ({
  label: kindLabel(t, kind),
  value: kind,
})))
const statusOptions = computed<SelectOption[]>(() => FILE_STATUSES.map(status => ({
  label: fileStatusLabel(t, status),
  value: status,
})))
const accessLevelOptions = computed<SelectOption[]>(() => FILE_ACCESS_LEVELS.map(level => ({
  label: accessLevelLabel(t, level),
  value: level,
})))
const sourceOptions = computed<SelectOption[]>(() => FILE_SOURCES.map(source => ({
  label: sourceLabel(t, source),
  value: source,
})))
const yesNoOptions = computed<SelectOption[]>(() => [
  {
    label: t('common.statuses.yes'),
    value: 'true',
  },
  {
    label: t('common.statuses.no'),
    value: 'false',
  },
])

/** 布尔值的文案 */
function yesNo(value: boolean): string {
  return value
    ? t('common.statuses.yes')
    : t('common.statuses.no')
}

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；可排序、可筛选的只放后端白名单里的） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('files.library.fields.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('files.library.placeholders.keyword'),
    width: 220,
    order: 0,
  },
  {
    key: 'originalName',
    title: t('files.library.fields.original_name'),
    dataType: 'string',
    sortable: true,
    exportable: true,
    minWidth: 220,
    fixed: 'left',
    order: 1,
  },
  {
    key: 'name',
    title: t('files.library.fields.name'),
    dataType: 'string',
    exportable: true,
    minWidth: 220,
    order: 2,
  },
  {
    key: 'kindIcon',
    title: t('files.library.fields.kind_icon'),
    dataType: 'string',
    width: 64,
    order: 2.5,
    render: row => h('span', { class: 'flex items-center justify-center' }, h(Icon, {
      icon: kindIcon(asRow(row).kind),
      width: 16,
    })),
  },
  {
    key: 'kind',
    title: t('files.library.fields.kind'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    sortable: true,
    exportable: true,
    options: kindOptions.value,
    searchPlaceholder: t('files.library.placeholders.kind'),
    width: 110,
    order: 3,
    render: row => renderTag(kindLabel(t, asRow(row).kind), 'neutral'),
  },
  {
    key: 'size',
    title: t('files.library.fields.size'),
    dataType: 'number',
    sortable: true,
    exportable: true,
    minWidth: 110,
    order: 4,
    render: row => formatFileSize(Number(asRow(row).size)),
  },
  {
    key: 'status',
    title: t('files.library.fields.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    exportable: true,
    options: statusOptions.value,
    searchPlaceholder: t('files.library.placeholders.status'),
    width: 110,
    order: 5,
    render: row => renderTag(fileStatusLabel(t, asRow(row).status), fileStatusTone(asRow(row).status)),
  },
  {
    key: 'accessLevel',
    title: t('files.library.fields.access_level'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    exportable: true,
    options: accessLevelOptions.value,
    searchPlaceholder: t('files.library.placeholders.access_level'),
    minWidth: 110,
    order: 6,
    render: row => accessLevelLabel(t, asRow(row).accessLevel),
  },
  {
    key: 'isTemporary',
    title: t('files.library.fields.is_temporary'),
    dataType: 'boolean',
    searchable: true,
    exportable: true,
    options: yesNoOptions.value,
    searchPlaceholder: t('files.library.placeholders.is_temporary'),
    width: 82,
    order: 7,
  },
  {
    key: 'extension',
    title: t('files.library.fields.extension'),
    dataType: 'string',
    advancedSearch: true,
    exportable: true,
    searchPlaceholder: t('files.library.placeholders.extension'),
    minWidth: 90,
    order: 9,
  },
  {
    key: 'contentType',
    title: t('files.library.fields.content_type'),
    dataType: 'string',
    advancedSearch: true,
    exportable: true,
    searchPlaceholder: t('files.library.placeholders.content_type'),
    minWidth: 160,
    order: 10,
  },
  {
    key: 'source',
    title: t('files.library.fields.source'),
    dataType: 'enum',
    visible: false,
    advancedSearch: true,
    options: sourceOptions.value,
    searchPlaceholder: t('files.library.placeholders.source'),
    order: 10.5,
  },
  {
    key: 'downloadCount',
    title: t('files.library.fields.download_count'),
    dataType: 'number',
    sortable: true,
    exportable: true,
    minWidth: 90,
    order: 11,
  },
  {
    key: 'expiresAt',
    title: t('files.library.fields.expires_at'),
    dataType: 'datetime',
    visible: false,
    advancedSearch: true,
    searchRange: true,
    order: 12,
  },
  {
    key: 'createdAt',
    title: t('files.library.fields.created_at'),
    dataType: 'datetime',
    sortable: true,
    searchable: true,
    searchRange: true,
    exportable: true,
    minWidth: 170,
    order: 13,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'files.library',
  pageName: t('files.library.title'),
  exportPermission: 'files.files.read',
  batchRemovable: true,
  removePermission: 'files.files.delete',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'upload',
      title: t('files.library.actions.upload'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:upload',
      permission: 'files.files.create',
    },
    {
      key: 'preview',
      title: t('files.library.actions.preview'),
      scope: 'row',
      icon: 'lucide:scan-eye',
      visible: row => canPreview(asRow(row)),
    },
    {
      key: 'download',
      title: t('files.library.actions.download'),
      scope: 'row',
      icon: 'lucide:download',
      visible: row => asRow(row).status === 'Normal',
    },
    {
      key: 'view',
      title: t('files.library.actions.view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'metadata',
      title: t('files.library.actions.metadata'),
      scope: 'row',
      icon: 'lucide:tags',
      permission: 'files.files.update',
    },
    {
      key: 'storages',
      title: t('files.library.actions.storages'),
      scope: 'row',
      icon: 'lucide:hard-drive',
    },
    // 正常的可归档，归档的可恢复（损坏的要经副本修复，不在这里恢复），任意状态可彻底删除
    {
      key: 'archive',
      title: t('files.library.actions.archive'),
      scope: 'row',
      icon: 'lucide:archive',
      tone: 'warning',
      confirm: true,
      confirmText: row => actionConfirmText(t, t('files.library.actions.archive'), displayName(asRow(row))),
      visible: row => asRow(row).status === 'Normal',
      permission: 'files.files.update',
    },
    {
      key: 'restore',
      title: t('files.library.actions.restore'),
      scope: 'row',
      icon: 'lucide:archive-restore',
      visible: row => asRow(row).status === 'Archived',
      permission: 'files.files.update',
    },
    {
      key: 'delete',
      title: t('files.library.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      permission: 'files.files.delete',
    },
  ],
}))

/** 工具栏与行操作的分发；除上传外都要带着行才处理 */
function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'upload':
      openUpload()
      break
    case 'preview':
      if (row)
        void openPreview(row)
      break
    case 'download':
      if (row)
        void download(row)
      break
    case 'view':
      if (row)
        void openFileDetail(row)
      break
    case 'metadata':
      if (row)
        openMetadata(row)
      break
    case 'storages':
      if (row)
        void openStorages(row)
      break
    case 'archive':
      if (row)
        void setFileStatus(row, 'Archived', t('files.library.messages.archived'))
      break
    case 'restore':
      if (row)
        void setFileStatus(row, 'Normal', t('files.library.messages.restored'))
      break
    case 'delete':
      if (row)
        confirmDelete(row)
      break
  }
}

/** 打开「临时」时没填到期时间即按缺省保留天数补上 */
function changeTemporary(target: FileDetailsForm, value: boolean) {
  target.isTemporary = value
  if (value && target.expiresAt == null)
    target.expiresAt = defaultExpiry()
}

// ── 上传 ────────────────────────────────────────────────────────
const uploadVisible = ref(false)
const uploadForm = reactive<FileDetailsForm>(emptyDetailsForm())
// 选择框按通用白名单过滤；取不到时不限制，上传前的预检照样拦下并给出原因
const uploadAcceptTypes = ref<string>()

/** 打开上传弹窗，并按最新的白名单限制选择框 */
function openUpload() {
  // 每次打开重置为缺省，避免上次的开关与备注残留
  Object.assign(uploadForm, emptyDetailsForm())
  uploadVisible.value = true
  uploadAccept('General').then((accept) => {
    uploadAcceptTypes.value = accept
  }, () => undefined)
}

/** 选择框或拖入时按类型拒收的文件，逐个说明原因（只会是类型不符） */
function handleUploadReject(details: FileUploadFileRejectDetails) {
  for (const { file } of details.files)
    toast.danger(typeRejectionOf(file.name))
}

/** 上传一个文件：进度与结果都报给灵动岛，成功后刷新列表 */
async function handleUploadRequest(request: FileUploadRequest) {
  const file = request.file
  const details = toFileDetails(uploadForm)
  // 上传作为持续任务进灵动岛（关掉灵动岛时降级为轻提示）；每个文件一条，文件名放副文本，免得长文件名把胶囊撑宽
  const task = islandStart(`files:upload:${file.name}:${file.size}`, t('files.library.upload.uploading'), { detail: file.name, icon: 'lucide:upload', progress: 0 })
  // 弹窗即时关闭，进度交给灵动岛，不挡用户继续操作；所以不把上传器的中止信号接到请求上（弹窗卸载会触发它）
  uploadVisible.value = false
  try {
    await uploadFile(file, {
      ...details,
      onProgress: (percent) => {
        task.setProgress(percent)
        request.onProgress(percent)
      },
    })
    request.onProgress(100)
    task.success(t('files.library.upload.upload_success'), { detail: file.name })
    reload()
  }
  catch (error) {
    task.error(t('files.library.upload.upload_failed'), {
      detail: uploadFailureDetail(file.name, (error as Error).message),
    })
    // 抛回去让上传器把这一条记成失败态
    throw error
  }
}

// ── 元数据 ──────────────────────────────────────────────────────
const metadataVisible = ref(false)
const metadataSaving = ref(false)
const metadataFile = ref<FileRow | null>(null)
const metadataForm = reactive<FileDetailsForm>(emptyDetailsForm())

/** 打开元数据弹窗，表单先填上这个文件现在的值 */
function openMetadata(row: FileRow) {
  metadataFile.value = row
  Object.assign(metadataForm, toDetailsForm(row))
  metadataVisible.value = true
}

/** 保存元数据，成功后关弹窗并刷新列表 */
async function saveMetadata() {
  const file = metadataFile.value
  if (!file)
    return
  metadataSaving.value = true
  try {
    await filesApi.update({
      id: file.id,
      ...toFileDetails(metadataForm),
    })
    toast.success(t('files.library.metadata.updated'))
    metadataVisible.value = false
    reload()
  }
  catch (error) {
    // 失败只提示，弹窗留着，填过的不丢
    toast.danger((error as Error).message || t('files.library.metadata.update_failed'))
  }
  finally {
    metadataSaving.value = false
  }
}

// ── 归档 / 恢复 / 彻底删除 / 下载 ────────────────────────────────
/** 归档或恢复一个文件 */
async function setFileStatus(row: FileRow, status: 'Archived' | 'Normal', successText: string) {
  try {
    // 接口按批量返回，这一个文件被拒也要当失败处理
    throwOnFailed(await filesApi.setStatus({
      ids: [row.id],
      status,
    }))
    toast.success(successText)
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}

/**
 * 彻底删除前强二次确认：记录与副本一并删掉，不可恢复
 * 内容不再被别的文件用到时随之从存储里删除
 */
function confirmDelete(row: FileRow) {
  void confirmDanger({
    title: t('files.library.messages.delete_title'),
    content: t('files.library.messages.delete_content', {
      name: displayName(row),
    }),
    okText: t('files.library.actions.delete'),
    cancelText: t('common.actions.cancel'),
    /** 确认后才删除，删完刷新列表；失败只提示 */
    onOk: async () => {
      try {
        await resource.remove?.(row.id)
        toast.success(t('files.library.messages.deleted'))
        reload()
      }
      catch (error) {
        toast.danger((error as Error).message || t('common.messages.delete_failed'))
      }
    },
  })
}

/** 经签名地址让浏览器自己下载（带原始文件名） */
async function download(row: FileRow) {
  try {
    await downloadFile(row.id)
  }
  catch (error) {
    toast.danger((error as Error).message || t('files.library.messages.download_failed'))
  }
}

// ── 详情（文件与副本共用一个抽屉） ──────────────────────────────
const detailVisible = ref(false)
const detailLoading = ref(false)
const detailKind = ref<'file' | 'storage'>('file')
const fileDetail = ref<FileRow | null>(null)
const storageDetail = ref<FileStorageRow | null>(null)
const detailTitle = computed(() => (detailKind.value === 'file'
  ? t('files.library.detail.title')
  : t('files.library.detail.storage_title')))

/** 打开文件详情：抽屉先开，内容再按文件 ID 取最新的一份 */
async function openFileDetail(row: FileRow) {
  detailKind.value = 'file'
  // 抽屉与副本详情共用，先清掉看过的副本
  storageDetail.value = null
  detailVisible.value = true
  detailLoading.value = true
  try {
    fileDetail.value = await filesApi.get({ id: row.id })
  }
  catch (error) {
    // 取不到就清空，不留上一个文件的内容
    fileDetail.value = null
    toast.danger((error as Error).message || t('files.library.messages.detail_failed'))
  }
  finally {
    detailLoading.value = false
  }
}

/** 副本详情：副本列表已带全部字段，直接展示 */
function openStorageDetail(storage: FileStorageRow) {
  detailKind.value = 'storage'
  fileDetail.value = null
  storageDetail.value = storage
  detailLoading.value = false
  detailVisible.value = true
}

// ── 存储副本 ────────────────────────────────────────────────────
const storagesVisible = ref(false)
const storagesLoading = ref(false)
const storageRows = ref<FileStorageRow[]>([])
const storageFile = ref<FileRow | null>(null)
/** 副本的写操作（设主副本、校验、启停）都是 files.files.update */
const canUpdateFile = computed(() => hasPermission('files.files.update'))

/** 打开存储副本抽屉，取这个文件的全部副本 */
async function openStorages(row: FileRow) {
  storageFile.value = row
  storageRows.value = []
  storagesVisible.value = true
  await loadStorages()
}

/** 重取当前文件的副本；取不到时清空列表并提示 */
async function loadStorages() {
  const file = storageFile.value
  if (!file)
    return
  storagesLoading.value = true
  try {
    storageRows.value = [
      ...(await filesApi.storages({ id: file.id })).items,
    ]
  }
  catch (error) {
    storageRows.value = []
    toast.danger((error as Error).message || t('files.library.storage_list.load_failed'))
  }
  finally {
    storagesLoading.value = false
  }
}

// 复制到其他存储：目标是本侧启用、还没有这个文件副本的存储配置
const copyVisible = ref(false)
const copyLoading = ref(false)
const copySaving = ref(false)
const copyTarget = ref<string | null>(null)
const copyOptions = ref<SelectOption[]>([])
/** 选目标要列存储配置，所以还要能读存储配置 */
const canCopyStorage = computed(() => canUpdateFile.value && hasPermission('files.storage-configs.read'))

/** 打开「复制到其他存储」弹窗，并备好能选的目标 */
async function openCopy() {
  copyTarget.value = null
  copyOptions.value = []
  copyVisible.value = true
  copyLoading.value = true
  try {
    // 只能复制到启用的存储配置
    const page = await storageConfigsApi.list({
      page: { index: 1, size: 100 },
      filters: [
        { field: 'status', operator: 'in', value: 'Active' },
      ],
    })
    // 已经有这个文件副本的存储配置不再列出
    const used = new Set(storageRows.value.map(row => row.storageConfigId))
    copyOptions.value = page.items
      .filter(config => !used.has(config.id))
      .map(config => ({
        label: t('files.library.storage_list.copy_dialog.option', {
          name: config.name,
          type: storageTypeLabel(t, config.type),
        }),
        value: config.id,
      }))
  }
  catch (error) {
    toast.danger((error as Error).message || t('files.library.messages.copy_options_failed'))
  }
  finally {
    copyLoading.value = false
  }
}

/** 把文件复制到选中的存储，成功后关弹窗并重取副本 */
async function saveCopy() {
  const file = storageFile.value
  const target = copyTarget.value
  if (!file || !target)
    return
  copySaving.value = true
  try {
    // 后端要把整份内容搬过去，超时放宽
    const copy = await filesApi.copyStorage({ id: file.id, storageConfigId: target }, { timeoutMs: LONG_TIMEOUT_MS })
    toast.success(t('files.library.messages.copied', { name: copy.storageConfigName ?? copy.storageConfigCode ?? '' }))
    copyVisible.value = false
    await loadStorages()
  }
  catch (error) {
    toast.danger((error as Error).message || t('files.library.messages.copy_failed'))
  }
  finally {
    copySaving.value = false
  }
}

/** 副本变动后列表一并刷新：换主副本、校验都会改文件状态 */
async function afterStorageChange() {
  await loadStorages()
  reload()
}

/** 把一个副本设为主副本 */
async function setPrimary(storage: FileStorageRow) {
  const file = storageFile.value
  if (!file)
    return
  try {
    await filesApi.setPrimaryStorage({ id: file.id, storageId: storage.id })
    toast.success(t('files.library.messages.set_primary'))
    await afterStorageChange()
  }
  catch (error) {
    toast.danger((error as Error).message || t('files.library.messages.set_primary_failed'))
  }
}

/** 校验即时完成（读出内容按 SHA-256 比对）：按校验后的副本状态给结论 */
async function verifyStorage(storage: FileStorageRow) {
  const file = storageFile.value
  if (!file)
    return
  try {
    await filesApi.verifyStorage({ id: file.id, storageId: storage.id }, { timeoutMs: LONG_TIMEOUT_MS })
    await afterStorageChange()
    const verified = storageRows.value.find(row => row.id === storage.id)
    if (verified?.status === 'VerificationFailed')
      toast.warning(t('files.library.messages.verify_mismatch', { reason: storageReasonLabel(t, verified.remark) || '-' }))
    else
      toast.success(t('files.library.messages.verify_passed'))
  }
  catch (error) {
    toast.danger((error as Error).message || t('files.library.messages.verify_failed'))
  }
}

/** 启停钮的文字：目标是停用就写停用，否则写启用 */
function toggleLabel(target: 'Normal' | 'Unavailable'): string {
  return target === 'Unavailable'
    ? t('files.library.storage_list.tooltip.disable')
    : t('files.library.storage_list.tooltip.enable')
}

/** 启停一个副本，先弹确认框 */
function toggleStorage(storage: FileStorageRow) {
  const file = storageFile.value
  const target = storageToggleTarget(storage)
  // 主副本与校验失败的副本没有可切的状态
  if (!file || !target)
    return
  const action = toggleLabel(target)
  void dialog.confirm({
    badge: 'warning',
    title: action,
    content: t('files.library.storage_list.confirm_toggle', { action }),
    okText: action,
    cancelText: t('common.actions.cancel'),
    /** 确认后切到目标状态，再刷新副本与文件列表；失败只提示 */
    onOk: async () => {
      try {
        await filesApi.setStorageStatus({ id: file.id, storageId: storage.id, status: target })
        toast.success(t('files.library.messages.storage_status_updated'))
        await afterStorageChange()
      }
      catch (error) {
        toast.danger((error as Error).message || t('files.library.messages.storage_status_failed'))
      }
    },
  })
}

/** 设主钮的提示：已是主副本、可以设，或因停用、没校验过而不能设 */
function primaryHint(storage: FileStorageRow): string {
  if (storage.isPrimary)
    return t('files.library.storage_list.tooltip.is_primary')
  return canSetPrimary(storage)
    ? t('files.library.storage_list.tooltip.set_primary')
    : t('files.library.storage_list.tooltip.not_usable')
}

/** 启停钮：主副本不能停用、校验失败的要先重新校验，这两种钮置灰并说明原因 */
function toggleHint(storage: FileStorageRow): string {
  const target = storageToggleTarget(storage)
  if (target)
    return toggleLabel(target)
  return storage.isPrimary
    ? t('files.library.storage_list.tooltip.primary_locked')
    : t('files.library.storage_list.tooltip.verify_first')
}

/** 副本行的操作钮：看详情都有，设主、校验、启停要有修改文件的权限 */
function renderStorageActions(storage: FileStorageRow) {
  const target = storageToggleTarget(storage)
  return h('div', { class: 'inline-flex items-center gap-1' }, [
    h(XIconButton, {
      icon: 'lucide:eye',
      label: t('files.library.storage_list.tooltip.detail'),
      onClick: () => openStorageDetail(storage),
    }),
    canUpdateFile.value
      ? [
          h(XIconButton, {
            icon: 'lucide:star',
            label: primaryHint(storage),
            tone: 'brand',
            disabled: !canSetPrimary(storage),
            onClick: () => setPrimary(storage),
          }),
          h(XIconButton, {
            icon: 'lucide:shield-check',
            label: t('files.library.storage_list.tooltip.verify'),
            tone: 'info',
            onClick: () => verifyStorage(storage),
          }),
          h(XIconButton, {
            icon: target === 'Normal'
              ? 'lucide:circle-check'
              : 'lucide:ban',
            label: toggleHint(storage),
            tone: target === 'Normal'
              ? 'success'
              : 'warning',
            disabled: !target,
            onClick: () => toggleStorage(storage),
          }),
        ]
      : null,
  ])
}

/** 状态列：校验失败的在标签后跟上原因 */
function renderStorageStatus(storage: FileStorageRow) {
  const reason = storage.status === 'VerificationFailed'
    ? storageReasonLabel(t, storage.remark)
    : ''
  return h('span', { class: 'file-storage-status' }, [
    renderTag(storageStatusLabel(t, storage.status), storageStatusTone(storage.status)),
    reason
      ? h('span', { class: 'file-storage-status__reason' }, reason)
      : null,
  ])
}

const storageColumns = computed<XDataTableColumn<FileStorageRow>[]>(() => [
  {
    key: 'storageType',
    title: t('files.library.storage_list.columns.storage_type'),
    minWidth: 110,
    render: storage => storageTypeLabel(t, storage.storageType),
  },
  {
    key: 'storageConfig',
    title: t('files.library.storage_list.columns.storage_config'),
    minWidth: 150,
    ellipsis: true,
    render: storage => storage.storageConfigName || storage.storageConfigCode || '-',
  },
  {
    key: 'isPrimary',
    title: t('files.library.storage_list.columns.is_primary'),
    width: 80,
    render: storage => (storage.isPrimary
      ? renderTag(t('files.library.storage_list.primary_tag'), 'info')
      : '-'),
  },
  {
    key: 'verifiedAt',
    title: t('files.library.storage_list.columns.verified_at'),
    minWidth: 160,
    render: storage => formatDate(storage.verifiedAt),
  },
  {
    key: 'status',
    title: t('files.library.storage_list.columns.status'),
    minWidth: 120,
    render: renderStorageStatus,
  },
  {
    key: 'actions',
    title: t('component.schema_page.actions_column'),
    width: 150,
    fixed: 'right',
    render: renderStorageActions,
  },
])

// ── 预览 ────────────────────────────────────────────────────────
const previewVisible = ref(false)
const previewLoading = ref(false)
const previewKind = ref<PreviewKind | null>(null)
const previewName = ref('')
const previewUrl = ref('')
const previewText = ref('')
/** 预览的代码着色与 Markdown 解析（着色用组件库的 code-highlight，Markdown 一次给全、非流式） */
const highlighter = createHighlighter()
const markdown = createStreamRenderer({ idPrefix: 'file-preview-' })
const previewBlocks = computed(() => previewKind.value === 'markdown'
  ? markdown.render(previewText.value, { ended: true })
  : [])
onBeforeUnmount(() => markdown.dispose())
const previewLang = ref<string | undefined>(undefined)
const previewError = ref('')
const csvColumns = ref<XDataTableColumn<Record<string, string>>[]>([])
const csvRows = ref<Record<string, string>[]>([])
/** 连点两个文件时只认最后一次的结果 */
let previewSeq = 0

/** 打开预览：文本类把内容读进来，图片与音视频用签名地址直接显示 */
async function openPreview(row: FileRow) {
  const seq = ++previewSeq
  const kind = previewKindOf(row)
  // 弹窗立刻打开，先清掉上一个文件的内容
  previewKind.value = kind
  previewName.value = displayName(row)
  previewLang.value = textLangOf(row)
  previewUrl.value = ''
  previewText.value = ''
  previewError.value = ''
  csvColumns.value = []
  csvRows.value = []
  previewVisible.value = true
  previewLoading.value = true
  try {
    if (isTextPreview(kind)) {
      // 文本超过上限就不读，只说明原因
      if (Number(row.size) > PREVIEW_TEXT_MAX_BYTES) {
        previewError.value = t('files.library.preview.text_too_large')
        return
      }
      const text = await (await fetchFileBlob(row.id)).text()
      // 读取期间又点了别的文件，这次的结果作废
      if (seq !== previewSeq)
        return
      if (kind === 'csv')
        fillCsv(text)
      else
        previewText.value = text
    }
    else {
      // 图片与音视频直接用签名地址（按内容类型内联显示），不把内容读进内存
      const url = await fileLink(row.id)
      if (seq === previewSeq)
        previewUrl.value = url
    }
  }
  catch (error) {
    // 过期请求的失败也不提示
    if (seq !== previewSeq)
      return
    const reason = (error as Error).message || t('files.library.preview.load_failed')
    previewError.value = reason
    toast.danger(reason)
  }
  finally {
    if (seq === previewSeq)
      previewLoading.value = false
  }
}

/** 把 CSV 文本排成表格；没有列名的写「第几列」 */
function fillCsv(text: string) {
  const table = toCsvTable(text)
  csvColumns.value = table.header.map((title, index) => ({
    key: String(index),
    title: title || t('files.library.preview.csv_column', { index: index + 1 }),
    minWidth: 100,
    ellipsis: true,
  }))
  csvRows.value = table.rows
}

/** 把预览中的文本复制到剪贴板 */
async function copyPreviewText() {
  try {
    await navigator.clipboard.writeText(previewText.value)
    toast.success(t('files.library.preview.copied'))
  }
  catch (error) {
    toast.danger((error as Error).message || t('files.library.preview.copy_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <!-- 上传：拖拽区点选或拖入即上传（落在当前一侧的缺省存储配置上） -->
    <XhDialogRoot v-model:open="uploadVisible">
      <XhDialogContent class="max-w-xl">
        <XhDialogHeader>
          <XhDialogTitle>{{ t('files.library.upload.title') }}</XhDialogTitle>
        </XhDialogHeader>
        <XhDialogCloseTrigger />
        <XhDialogBody class="xh-overlay-body">
          <XhFileUploadRoot :upload="handleUploadRequest" :max-files="Infinity" :accept="uploadAcceptTypes" @file-reject="handleUploadReject">
            <XhFileUploadHiddenInput />
            <XhFileUploadDropzone>
              <div class="file-upload-dragger">
                <Icon width="38" height="38" icon="lucide:cloud-upload" />
                <div class="file-upload-dragger__text">
                  {{ t('files.library.upload.dragger_text') }}
                </div>
                <div class="file-upload-dragger__hint">
                  {{ t('files.library.upload.dragger_hint') }}
                </div>
              </div>
            </XhFileUploadDropzone>
          </XhFileUploadRoot>

          <!-- 上传参数：与新增 / 编辑弹窗同一套表单网格，字段名在上、控件在下 -->
          <div class="xh-edit-form-grid" data-testid="file-upload-form">
            <XhFieldRoot>
              <XhFieldLabel>{{ t('files.library.form.access_level') }}</XhFieldLabel>
              <XhFieldControl>
                <XSelect v-model:value="uploadForm.accessLevel" name="accessLevel" :options="accessLevelOptions" />
              </XhFieldControl>
            </XhFieldRoot>
            <XhFieldRoot>
              <XhFieldLabel>{{ t('files.library.form.temporary') }}</XhFieldLabel>
              <XhFieldControl>
                <XhSwitch :checked="uploadForm.isTemporary" name="isTemporary" @update:checked="value => changeTemporary(uploadForm, value)" />
              </XhFieldControl>
            </XhFieldRoot>
            <!-- 到期时间：只对临时文件生效 -->
            <XhFieldRoot v-if="uploadForm.isTemporary" class="xh-span-2">
              <XhFieldLabel>{{ t('files.library.form.expires_at') }}</XhFieldLabel>
              <XhFieldControl>
                <XDatePicker v-model:value="uploadForm.expiresAt" clearable show-time :placeholder="t('files.library.form.expires_placeholder')" />
              </XhFieldControl>
            </XhFieldRoot>
            <XhFieldRoot class="xh-span-2">
              <XhFieldLabel>{{ t('files.library.form.tags') }}</XhFieldLabel>
              <XhFieldControl>
                <XInput v-model:value="uploadForm.tags" name="tags" clearable :max-length="500" :placeholder="t('files.library.form.tags_placeholder')" />
              </XhFieldControl>
            </XhFieldRoot>
            <XhFieldRoot class="xh-span-2">
              <XhFieldLabel>{{ t('files.library.form.remark') }}</XhFieldLabel>
              <XhFieldControl>
                <XInput v-model:value="uploadForm.remark" name="remark" clearable type="textarea" :rows="2" :max-length="500" :placeholder="t('files.library.form.remark_placeholder')" />
              </XhFieldControl>
            </XhFieldRoot>
          </div>
        </XhDialogBody>
      </XhDialogContent>
    </XhDialogRoot>

    <!-- 编辑元数据：访问级别、临时与到期、标签与备注 -->
    <XhDrawerRoot v-model:open="metadataVisible" placement="right">
      <XhDrawerContent class="w-lg">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ t('files.library.metadata.title') }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body">
          <div class="xh-edit-form-grid" data-testid="file-metadata-form">
            <XhFieldRoot>
              <XhFieldLabel>{{ t('files.library.form.access_level') }}</XhFieldLabel>
              <XhFieldControl>
                <XSelect v-model:value="metadataForm.accessLevel" name="accessLevel" :options="accessLevelOptions" />
              </XhFieldControl>
            </XhFieldRoot>
            <XhFieldRoot>
              <XhFieldLabel>{{ t('files.library.form.temporary') }}</XhFieldLabel>
              <XhFieldControl>
                <XhSwitch :checked="metadataForm.isTemporary" name="isTemporary" @update:checked="value => changeTemporary(metadataForm, value)" />
              </XhFieldControl>
            </XhFieldRoot>
            <XhFieldRoot v-if="metadataForm.isTemporary" class="xh-span-2">
              <XhFieldLabel>{{ t('files.library.form.expires_at') }}</XhFieldLabel>
              <XhFieldControl>
                <XDatePicker v-model:value="metadataForm.expiresAt" clearable show-time :placeholder="t('files.library.form.expires_placeholder')" />
              </XhFieldControl>
            </XhFieldRoot>
            <XhFieldRoot class="xh-span-2">
              <XhFieldLabel>{{ t('files.library.form.tags') }}</XhFieldLabel>
              <XhFieldControl>
                <XInput v-model:value="metadataForm.tags" name="tags" clearable :max-length="500" :placeholder="t('files.library.form.tags_placeholder')" />
              </XhFieldControl>
            </XhFieldRoot>
            <XhFieldRoot class="xh-span-2">
              <XhFieldLabel>{{ t('files.library.form.remark') }}</XhFieldLabel>
              <XhFieldControl>
                <XInput v-model:value="metadataForm.remark" name="remark" clearable type="textarea" :rows="2" :max-length="500" :placeholder="t('files.library.form.remark_placeholder')" />
              </XhFieldControl>
            </XhFieldRoot>
          </div>
        </XhDrawerBody>
        <XhDrawerFooter>
          <XhButton variant="subtle" @click="metadataVisible = false">
            {{ t('common.actions.cancel') }}
          </XhButton>
          <XhButton variant="subtle" tone="brand" :loading="metadataSaving" @click="saveMetadata">
            <XhButtonIndicator />
            <XhButtonLabel>{{ t('files.library.metadata.save') }}</XhButtonLabel>
          </XhButton>
        </XhDrawerFooter>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 详情：文件与副本共用 -->
    <XhDrawerRoot v-model:open="detailVisible" placement="right">
      <XhDrawerContent class="w-3xl">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ detailTitle }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body">
          <p v-if="detailLoading" class="file-muted">
            {{ t('common.statuses.loading') }}
          </p>

          <XhDescriptionsRoot v-else-if="detailKind === 'file' && fileDetail" :columns="2" variant="outline" size="sm">
            <XhDescriptionsItem class="file-span-2">
              <XhDescriptionsLabel>{{ t('files.library.detail.original_name') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ fileDetail.originalName }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.kind') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ kindLabel(t, fileDetail.kind) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.size') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatFileSize(Number(fileDetail.size)) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.content_type') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ fileDetail.contentType || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.access_level') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ accessLevelLabel(t, fileDetail.accessLevel) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.status') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ fileStatusLabel(t, fileDetail.status) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.temporary') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ yesNo(fileDetail.isTemporary) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.download_count') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ fileDetail.downloadCount }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.last_downloaded_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(fileDetail.lastDownloadedAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.created_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(fileDetail.createdAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.modified_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(fileDetail.modifiedAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="fileDetail.isTemporary" class="file-span-2">
              <XhDescriptionsLabel>{{ t('files.library.detail.expires_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(fileDetail.expiresAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="fileDetail.tags" class="file-span-2">
              <XhDescriptionsLabel>{{ t('files.library.detail.tags') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ fileDetail.tags }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="fileDetail.remark" class="file-span-2">
              <XhDescriptionsLabel>{{ t('files.library.detail.remark') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <div class="file-detail-content">
                  {{ fileDetail.remark }}
                </div>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem class="file-span-2">
              <XhDescriptionsLabel>{{ t('files.library.detail.source') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ sourceLabel(t, fileDetail.source) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem class="file-span-2">
              <XhDescriptionsLabel>{{ t('files.library.detail.name') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ fileDetail.name }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem class="file-span-2">
              <XhDescriptionsLabel>{{ t('files.library.detail.hash') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <code class="file-detail-content">{{ fileDetail.hash || '-' }}</code>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem class="file-span-2">
              <XhDescriptionsLabel>{{ t('files.library.detail.id') }}</XhDescriptionsLabel>
              <XhDescriptionsValue><code>{{ fileDetail.id }}</code></XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>

          <XhDescriptionsRoot v-else-if="detailKind === 'storage' && storageDetail" :columns="1" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.storage_id') }}</XhDescriptionsLabel>
              <XhDescriptionsValue><code>{{ storageDetail.id }}</code></XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="storageFile">
              <XhDescriptionsLabel>{{ t('files.library.detail.file_id') }}</XhDescriptionsLabel>
              <XhDescriptionsValue><code>{{ storageFile.id }}</code></XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.storage_type') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ storageTypeLabel(t, storageDetail.storageType) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.storage_config') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ storageDetail.storageConfigName || '-' }} / {{ storageDetail.storageConfigCode || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.bucket') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ storageDetail.bucket || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.key') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <div class="file-detail-content">
                  {{ storageDetail.key || '-' }}
                </div>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.is_primary') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ yesNo(storageDetail.isPrimary) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.status') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ storageStatusLabel(t, storageDetail.status) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.failure_reason') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ storageReasonLabel(t, storageDetail.remark) || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.verified_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(storageDetail.verifiedAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('files.library.detail.created_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(storageDetail.createdAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>

          <p v-else class="file-muted">
            {{ t('files.library.detail.empty') }}
          </p>
        </XhDrawerBody>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 存储副本：列出这个文件的全部副本（主副本在前），可看详情、设主副本、校验、启停 -->
    <XhDrawerRoot v-model:open="storagesVisible" placement="right">
      <XhDrawerContent class="w-4xl">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ t('files.library.storage_list.title', { name: storageFile ? displayName(storageFile) : '' }) }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body">
          <div class="file-storages__head">
            <span class="file-muted">{{ t('files.library.storage_list.total', { count: storageRows.length }) }}</span>
            <div class="file-storages__actions">
              <XhButton v-if="canCopyStorage" variant="subtle" size="sm" tone="brand" :disabled="storagesLoading" @click="openCopy">
                <XhButtonIndicator>
                  <Icon icon="lucide:copy-plus" width="14" />
                </XhButtonIndicator>
                <XhButtonLabel>{{ t('files.library.storage_list.copy') }}</XhButtonLabel>
              </XhButton>
              <XhButton variant="subtle" size="sm" :loading="storagesLoading" @click="loadStorages">
                <XhButtonIndicator>
                  <Icon icon="lucide:refresh-cw" width="14" />
                </XhButtonIndicator>
                <XhButtonLabel>{{ t('common.actions.refresh') }}</XhButtonLabel>
              </XhButton>
            </div>
          </div>
          <XDataTable :columns="storageColumns" :data="storageRows" row-key="id" :loading="storagesLoading" />
        </XhDrawerBody>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 复制到其他存储：说明这一步做什么，选一条本侧启用、还没有这份副本的配置 -->
    <XhDialogRoot v-model:open="copyVisible">
      <XhDialogContent>
        <XhDialogHeader>
          <XhDialogTitle>{{ t('files.library.storage_list.copy_dialog.title', { name: storageFile ? displayName(storageFile) : '' }) }}</XhDialogTitle>
          <XhDialogDescription>{{ t('files.library.storage_list.copy_dialog.description') }}</XhDialogDescription>
        </XhDialogHeader>
        <XhDialogCloseTrigger />
        <XhDialogBody>
          <div class="file-copy">
            <XhFieldRoot required>
              <XhFieldLabel>{{ t('files.library.storage_list.copy_dialog.target') }}</XhFieldLabel>
              <XhFieldControl>
                <XSelect v-model:value="copyTarget" name="storageConfigId" :options="copyOptions" :loading="copyLoading" :placeholder="t('files.library.storage_list.copy_dialog.placeholder')" />
              </XhFieldControl>
            </XhFieldRoot>
            <p v-if="!copyLoading && copyOptions.length === 0" class="file-muted">
              {{ t('files.library.storage_list.copy_dialog.empty') }}
            </p>
          </div>
        </XhDialogBody>
        <XhDialogFooter>
          <XhButton variant="subtle" :disabled="copySaving" @click="copyVisible = false">
            {{ t('common.actions.cancel') }}
          </XhButton>
          <XhButton variant="subtle" tone="brand" :loading="copySaving" :disabled="!copyTarget" @click="saveCopy">
            <XhButtonIndicator />
            <XhButtonLabel>{{ t('files.library.storage_list.copy_dialog.confirm') }}</XhButtonLabel>
          </XhButton>
        </XhDialogFooter>
      </XhDialogContent>
    </XhDialogRoot>

    <!-- 预览：浏览器直接渲染得了的几类（图片、音视频、Markdown、文本与源码、CSV） -->
    <XhDialogRoot v-model:open="previewVisible">
      <XhDialogContent style="--xh-dialog-max-w: 80vw">
        <XhDialogHeader>
          <XhDialogTitle>{{ t('files.library.preview.title', { name: previewName }) }}</XhDialogTitle>
        </XhDialogHeader>
        <XhDialogCloseTrigger />
        <XhDialogBody>
          <div class="file-preview" :class="{ 'is-block': isTextPreview(previewKind) && !previewLoading && !previewError }">
            <p v-if="previewLoading" class="file-muted">
              {{ t('common.statuses.loading') }}
            </p>
            <p v-else-if="previewError" class="file-muted">
              {{ previewError }}
            </p>
            <div v-else-if="previewKind === 'markdown'" class="file-preview__markdown">
              <XhMarkdownStreamRoot :blocks="previewBlocks" :streaming="false" :caret="false">
                <XhMarkdownStreamContent />
              </XhMarkdownStreamRoot>
            </div>
            <div v-else-if="previewKind === 'text'" class="file-preview__code">
              <XhButton class="file-preview__copy" variant="subtle" size="sm" @click="copyPreviewText">
                <XhButtonIndicator>
                  <Icon icon="lucide:copy" width="14" />
                </XhButtonIndicator>
                <XhButtonLabel>{{ t('files.library.preview.copy_code') }}</XhButtonLabel>
              </XhButton>
              <div class="file-preview__code-scroll">
                <XhCodeViewRoot :code="previewText" :lang="previewLang" :highlighter="highlighter" complete>
                  <XhCodeViewPre>
                    <XhCodeViewCode />
                  </XhCodeViewPre>
                </XhCodeViewRoot>
              </div>
            </div>
            <XDataTable v-else-if="previewKind === 'csv'" class="file-preview__csv" :columns="csvColumns" :data="csvRows" row-key="_row" max-height="66vh" />
            <p v-else-if="!previewUrl" class="file-muted">
              {{ t('files.library.preview.cannot_preview') }}
            </p>
            <img v-else-if="previewKind === 'image'" :src="previewUrl" :alt="previewName" class="file-preview__media">
            <video v-else-if="previewKind === 'video'" :src="previewUrl" controls class="file-preview__media" />
            <audio v-else-if="previewKind === 'audio'" :src="previewUrl" controls class="file-preview__audio" />
          </div>
        </XhDialogBody>
      </XhDialogContent>
    </XhDialogRoot>
  </SchemaPage>
</template>

<style scoped>
.file-muted {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.file-detail-content {
  white-space: pre-wrap;
  word-break: break-word;
}

.file-span-2 {
  grid-column: span 2;
}

.file-upload-dragger {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
  align-items: center;
  padding-block: var(--xh-space-4);
}

.file-upload-dragger__text {
  color: var(--xh-fg-default);
  font-size: var(--xh-text-body-size);
  font-weight: var(--xh-font-weight-medium);
}

.file-upload-dragger__hint {
  color: var(--xh-fg-subtle);
  font-size: var(--xh-text-caption-size);
}

.file-storages__head {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-2);
  align-items: center;
  justify-content: space-between;
}

.file-storages__actions {
  display: flex;
  gap: var(--xh-space-2);
  align-items: center;
}

.file-copy {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

/* 副本表的状态列是列 render 出的节点，不带本页的 scope，样式要穿透 */
:deep(.file-storage-status) {
  display: inline-flex;
  flex-wrap: wrap;
  gap: var(--xh-space-1);
  align-items: center;
}

:deep(.file-storage-status__reason) {
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.file-preview {
  display: flex;
  align-items: center;
  justify-content: center;
  min-block-size: 60vh;
  max-block-size: 72vh;
  overflow: auto;
}

/* 文本、Markdown、代码与 CSV：块级流 + 滚动，免得居中布局把内容压塌 */
.file-preview.is-block {
  display: block;
  text-align: start;
}

.file-preview__media {
  max-inline-size: 100%;
  max-block-size: 70vh;
  object-fit: contain;
}

.file-preview__audio,
.file-preview__markdown,
.file-preview__csv {
  inline-size: 100%;
}

.file-preview__markdown {
  word-break: break-word;
}

.file-preview__code {
  position: relative;
  inline-size: 100%;
}

.file-preview__copy {
  position: absolute;
  inset-block-start: var(--xh-space-2);
  inset-inline-end: var(--xh-space-2);
  z-index: 1;
}

.file-preview__code-scroll {
  max-block-size: 70vh;
  overflow: auto;
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-inset);
}
</style>
