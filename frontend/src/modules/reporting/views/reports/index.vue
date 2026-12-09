<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!--
  报表 / 报表设计页面
  职责：按租户或平台作用域管理报表定义：新增与编辑元数据、在设计器里改草稿、发布成版本、启停与删除；租户另能只读查看开放的全局报表
  接口取自后端契约（reports.*）：租户的「可用全局报表」是列表加作用域筛选 Global；写入的一侧由登录上下文决定
-->
<script setup lang="ts">
import type { ReportDetail, ReportListScope, ReportRow } from './components/models'
import type ReportEditor from './components/ReportEditor.vue'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaResource } from '~/components'
import type { PageQueryMapping } from '~/contracts'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { onBeforeRouteLeave } from 'vue-router'
import { renderTag, SchemaPage, statusConfirmText, XIconButton } from '~/components'
import { dialog, toast, useDictOptions } from '~/composables'
import { ReportBodyType, reports, toPageRequest, toSchemaPageResult } from '~/contracts'
import { useAccessStore, useUserStore } from '~/stores'
import { REPORT_CATEGORY_DICT, REPORT_PAGE_CODE } from './components/models'
import Editor from './components/ReportEditor.vue'
import MetadataModal from './components/ReportMetadataModal.vue'

defineOptions({ name: 'ReportingReportsView' })

const { t } = useI18n()
const userStore = useUserStore()
const accessStore = useAccessStore()
const schemaPageRef = ref<InstanceType<typeof SchemaPage> | null>(null)
const editorRef = ref<InstanceType<typeof ReportEditor> | null>(null)
const editorVisible = ref(false)
const editorDetail = ref<ReportDetail | null>(null)
const metadataVisible = ref(false)
/** 编辑弹窗里的报表详情；null 是新增 */
const metadataDetail = ref<ReportDetail | null>(null)
const actionLoading = ref(false)
const categories = useDictOptions(REPORT_CATEGORY_DICT)
/** 当前是否在平台：取用户信息（守卫每次整页加载都会重取，切换上下文会整页重载） */
const isPlatform = computed(() => userStore.userInfo?.isPlatform ?? false)
const activeScope = ref<ReportListScope>(isPlatform.value ? 'Global' : 'Tenant')

/** 能维护这一侧：租户维护自己的；平台维护全局报表要有全局管理权限。租户看全局报表只读 */
const canMaintain = computed(() => activeScope.value === 'Tenant'
  || (isPlatform.value && accessStore.hasCode('reporting.reports.global-manage')))
const viewingGlobal = computed(() => !isPlatform.value && activeScope.value === 'Global')
const currentScopeLabel = computed(() => activeScope.value === 'Tenant'
  ? t('reporting.reports.tenant_reports')
  : t('reporting.reports.available_global_reports'))
const targetScopeLabel = computed(() => activeScope.value === 'Tenant'
  ? t('reporting.reports.available_global_reports')
  : t('reporting.reports.tenant_reports'))
const scopeSwitchLabel = computed(() => t('reporting.reports.switch_scope_tip', {
  current: currentScopeLabel.value,
  target: targetScopeLabel.value,
}))

watch(isPlatform, platform => activeScope.value = platform ? 'Global' : 'Tenant')

onBeforeRouteLeave(async () => !editorVisible.value || (await editorRef.value?.confirmDiscard()) !== false)

function switchScope(): void {
  if (isPlatform.value)
    return
  activeScope.value = activeScope.value === 'Tenant'
    ? 'Global'
    : 'Tenant'
}

const asRow = (row: object) => row as ReportRow
const bodyTypeLabel = (value: string): string => t(`reporting.body_types.${value.toLowerCase()}`)
function categoryLabel(code: null | string | undefined): string {
  return code
    ? categories.value.find(option => option.value === code)?.label ?? code
    : '-'
}
const categoryOptions = computed(() => categories.value.map(option => ({ label: option.label, value: option.value })))
const bodyTypeOptions = computed(() => ReportBodyType.map(value => ({
  label: bodyTypeLabel(value),
  value,
})))
const statusOptions = computed(() => [
  {
    label: t('common.statuses.enabled'),
    value: 'Active',
  },
  {
    label: t('common.statuses.disabled'),
    value: 'Disabled',
  },
])

/** 发布列：没发布过、最新版本、有未发布的改动 */
function publishedText(row: ReportRow): string {
  if (row.publishedVersion === 0)
    return t('reporting.reports.never_published')
  return row.draftDirty
    ? t('reporting.reports.draft_changed', { version: row.publishedVersion })
    : t('reporting.reports.published_as', { version: row.publishedVersion })
}

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('reporting.reports.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('reporting.reports.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'reportCode',
    title: t('reporting.reports.report_code'),
    dataType: 'string',
    sortable: true,
    minWidth: 170,
    order: 1,
  },
  {
    key: 'reportName',
    title: t('reporting.reports.report_name'),
    dataType: 'string',
    sortable: true,
    minWidth: 170,
    order: 2,
  },
  {
    key: 'categoryCode',
    title: t('reporting.reports.category'),
    dataType: 'enum',
    searchable: true,
    sortable: true,
    options: categoryOptions.value,
    width: 120,
    order: 3,
    render: row => categoryLabel(asRow(row).categoryCode),
  },
  {
    key: 'bodyType',
    title: t('reporting.reports.body_type'),
    dataType: 'enum',
    searchable: true,
    sortable: true,
    options: bodyTypeOptions.value,
    width: 110,
    order: 4,
    render: row => renderTag(bodyTypeLabel(asRow(row).bodyType), 'neutral'),
  },
  {
    key: 'publishedVersion',
    title: t('reporting.reports.publish_state'),
    dataType: 'number',
    sortable: true,
    minWidth: 150,
    order: 5,
    render: row => renderTag(publishedText(asRow(row)), asRow(row).publishedVersion === 0
      ? 'neutral'
      : asRow(row).draftDirty
        ? 'warning'
        : 'success'),
  },
  {
    key: 'refreshSeconds',
    title: t('reporting.reports.refresh_seconds'),
    dataType: 'number',
    width: 120,
    order: 6,
    render: row => asRow(row).refreshSeconds
      ? t('reporting.reports.refresh_every', { seconds: asRow(row).refreshSeconds })
      : '-',
  },
  {
    key: 'allowTenantUse',
    title: t('reporting.reports.allow_tenant_use'),
    dataType: 'boolean',
    width: 110,
    order: 7,
    visible: activeScope.value === 'Global',
    render: row => renderTag(asRow(row).allowTenantUse
      ? t('common.statuses.yes')
      : t('common.statuses.no'), asRow(row).allowTenantUse
      ? 'success'
      : 'neutral'),
  },
  {
    key: 'status',
    title: t('reporting.reports.status'),
    dataType: 'enum',
    searchable: true,
    sortable: true,
    options: statusOptions.value,
    width: 90,
    order: 8,
    render: row => renderTag(asRow(row).status === 'Active'
      ? t('common.statuses.enabled')
      : t('common.statuses.disabled'), asRow(row).status === 'Active'
      ? 'success'
      : 'danger'),
  },
  {
    key: 'order',
    title: t('reporting.reports.order'),
    dataType: 'number',
    width: 80,
    sortable: true,
    order: 9,
  },
  {
    key: 'remark',
    title: t('reporting.reports.remark'),
    dataType: 'string',
    minWidth: 180,
    order: 10,
  },
])

/** 只登记后端 ReportQueries 认的筛选字段 */
const REPORT_QUERY: PageQueryMapping = {
  filters: {
    categoryCode: 'eq',
    bodyType: 'eq',
    status: 'eq',
  },
}

/** 分页：租户的「可用全局报表」加作用域筛选 Global（只有启用、发布过且开放的）；平台缺省就是全局报表 */
const resource: SchemaResource<ReportRow> = {
  page: async (params) => {
    const request = toPageRequest(params, REPORT_QUERY)
    const filters = viewingGlobal.value
      ? [
          ...request.filters,
          { field: 'scope', operator: 'eq', value: 'Global' },
        ]
      : request.filters
    return toSchemaPageResult(await reports.list({ ...request, filters }), params)
  },
}

const schema = computed<PageSchema>(() => ({
  pageCode: REPORT_PAGE_CODE,
  pageName: t('reporting.reports.page_name'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    ...(canMaintain.value
      ? [
          {
            key: 'create',
            title: t('reporting.reports.action_create'),
            scope: 'page' as const,
            tone: 'brand' as const,
            icon: 'lucide:plus',
            permission: 'reporting.reports.create',
          },
        ]
      : []),
    {
      key: 'design',
      title: t('reporting.reports.action_design'),
      scope: 'row',
      icon: 'lucide:pen-tool',
      permission: 'reporting.reports.update',
      visible: () => canMaintain.value,
    },
    {
      key: 'view',
      title: t('reporting.reports.action_view'),
      scope: 'row',
      icon: 'lucide:scan-eye',
      permission: 'reporting.reports.read',
      visible: () => viewingGlobal.value,
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'reporting.reports.update',
      visible: () => canMaintain.value,
    },
    {
      key: 'toggle',
      title: t('reporting.reports.action_toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).status === 'Active', asRow(row).reportName),
      permission: 'reporting.reports.status',
      visible: () => canMaintain.value,
    },
    {
      key: 'delete',
      title: t('reporting.reports.action_delete'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:trash-2',
      permission: 'reporting.reports.delete',
      visible: () => canMaintain.value,
      disabled: row => asRow(row).status !== 'Disabled',
    },
  ],
}))

function onAction(payload: SchemaActionPayload): void {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  if (payload.key === 'create') {
    metadataDetail.value = null
    metadataVisible.value = true
    return
  }
  if (!row)
    return
  if (payload.key === 'edit')
    void openMetadata(row)
  else if (payload.key === 'design' || payload.key === 'view')
    void openEditor(row)
  else if (payload.key === 'toggle')
    void toggleStatus(row)
  else if (payload.key === 'delete')
    remove(row)
}

/** 加载最新详情（并发戳）后打开编辑弹窗 */
async function openMetadata(row: ReportRow): Promise<void> {
  try {
    metadataDetail.value = await reports.get({ id: row.id })
    metadataVisible.value = true
  }
  catch (error) {
    toast.danger((error as Error).message || t('reporting.reports.not_found'))
  }
}

/** 元数据存好后刷新列表；新建的报表接着打开设计器 */
function onMetadataSaved(detail: ReportDetail, created: boolean): void {
  void schemaPageRef.value?.reload()
  if (!created)
    return
  editorDetail.value = detail
  editorVisible.value = true
}

/** 加载草稿后打开全屏设计器 */
async function openEditor(row: ReportRow): Promise<void> {
  try {
    editorDetail.value = await reports.get({ id: row.id })
    editorVisible.value = true
  }
  catch (error) {
    toast.danger((error as Error).message || t('reporting.reports.not_found'))
  }
}

/** 使用列表返回的并发戳执行启停，防止覆盖并行编辑 */
async function toggleStatus(row: ReportRow): Promise<void> {
  if (actionLoading.value)
    return
  actionLoading.value = true
  try {
    await reports.setStatus({
      id: row.id,
      concurrencyStamp: row.concurrencyStamp,
      status: row.status === 'Active'
        ? 'Disabled'
        : 'Active',
    })
    toast.success(t('reporting.reports.status_success'))
    void schemaPageRef.value?.reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('reporting.reports.status_failed'))
  }
  finally {
    actionLoading.value = false
  }
}

/** 确认并删除已停用的报表 */
function remove(row: ReportRow): void {
  void dialog.confirm({
    badge: 'warning',
    tone: 'danger',
    title: t('reporting.reports.delete_title'),
    content: t('reporting.reports.delete_confirm', { code: row.reportCode }),
    okText: t('common.actions.delete'),
    cancelText: t('common.actions.cancel'),
    onOk: async () => {
      if (actionLoading.value)
        return false
      actionLoading.value = true
      try {
        // 删除是批量形态：逐项结果里没有成功即报失败（启用中的报表后端逐项拒绝）
        const result = await reports.delete({
          ids: [row.id],
        })
        if (result.failed.length > 0)
          throw new Error(result.failed[0]?.message || t('reporting.reports.delete_failed'))
        toast.success(t('reporting.reports.delete_success'))
        void schemaPageRef.value?.reload()
        return true
      }
      catch (error) {
        toast.danger((error as Error).message || t('reporting.reports.delete_failed'))
        return false
      }
      finally {
        actionLoading.value = false
      }
    },
  })
}
</script>

<template>
  <div class="flex h-full min-h-0 flex-col gap-3">
    <SchemaPage ref="schemaPageRef" :key="activeScope" class="min-h-0 flex-1" :schema="schema" @action="onAction">
      <!-- 作用域切换钮与同排的刷新、导出等一样是 XIconButton：同一套尺寸、悬停与按下 -->
      <template v-if="!isPlatform" #toolbar>
        <XIconButton
          :icon="activeScope === 'Tenant' ? 'lucide:globe-2' : 'lucide:building-2'"
          :label="scopeSwitchLabel"
          @click="switchScope"
        />
      </template>
    </SchemaPage>

    <Editor
      ref="editorRef"
      v-model:show="editorVisible"
      :detail="editorDetail"
      :global-mode="activeScope === 'Global'"
      :readonly="viewingGlobal"
      @saved="schemaPageRef?.reload()"
    />

    <MetadataModal
      v-model:show="metadataVisible"
      :detail="metadataDetail"
      :global-mode="activeScope === 'Global'"
      @saved="onMetadataSaved"
    />
  </div>
</template>
