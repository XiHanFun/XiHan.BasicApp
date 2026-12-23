<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { ConfigDataType, ConfigRow, ConfigStatus } from './use-configs'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhButton, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDialogBody, XhDialogCloseTrigger, XhDialogContent, XhDialogFooter, XhDialogHeader, XhDialogRoot, XhDialogTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSwitch } from '@xihan-ui/vue'
import { computed, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, Icon, renderTag, SchemaPage, statusConfirmText, XEditModal, XInput, XNumberInput, XSelect, yesNoText } from '~/components'
import { runWithToast, useFieldErrors } from '~/composables'
import { useAuthStore } from '~/stores'
import { formatDate, orDash } from '~/utils'
import ConfigValueInput from './components/ConfigValueInput.vue'
import { CONFIG_DATA_TYPES, configProblems, configsResource, useConfigEditor } from './use-configs'

defineOptions({ name: 'SettingsConfigsView' })

const { t } = useI18n()
const auth = useAuthStore()
/** 调用方是否在平台一侧 */
const isPlatformCaller = () => auth.tenantId === null
const editor = useConfigEditor(isPlatformCaller)
const resource = configsResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => configProblems(t, editor.form, editor.mode.value),
  root: editFormId,
})
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 让列表重新取数 */
function reload() {
  void schemaPageRef.value?.reload()
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对
function dataTypeLabel(type: ConfigDataType): string {
  switch (type) {
    case 'Number': return t('settings.configs.data_types.number')
    case 'Boolean': return t('settings.configs.data_types.boolean')
    case 'Json': return t('settings.configs.data_types.json')
    case 'Array': return t('settings.configs.data_types.array')
    default: return t('settings.configs.data_types.text')
  }
}

/** 启停状态的显示名 */
function statusLabel(status: ConfigStatus): string {
  return status === 'Disabled'
    ? t('settings.configs.status.disabled')
    : t('settings.configs.status.active')
}

/** 参数属于平台还是租户 */
function ownerLabel(row: ConfigRow): string {
  return row.isPlatform
    ? t('settings.configs.owner.platform')
    : t('settings.configs.owner.tenant')
}

/** 列表与详情里显示的参数值 */
function valueText(row: ConfigRow, value: null | string | undefined): string {
  // 加密参数后端不给值，配过的写「已加密」，没配过留空
  if (row.isEncrypted) {
    return row.hasValue
      ? t('settings.configs.encrypted_value')
      : ''
  }
  return value ?? ''
}

const dataTypeOptions = computed<SelectOption[]>(() => CONFIG_DATA_TYPES.map(type => ({
  label: dataTypeLabel(type),
  value: type,
})))
const statusOptions = computed<SelectOption[]>(() => (['Active', 'Disabled'] as const).map(status => ({
  label: statusLabel(status),
  value: status,
})))
const ownerOptions = computed(() => [
  {
    label: t('settings.configs.owner.platform'),
    value: 'platform',
  },
  {
    label: t('settings.configs.owner.tenant'),
    value: 'tenant',
  },
])
const yesNoOptions = computed(() => [
  {
    label: t('common.statuses.yes'),
    value: 'true',
  },
  {
    label: t('common.statuses.no'),
    value: 'false',
  },
])

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；order 控顺序；可排序的只放后端白名单里的） ──
// SchemaPage 的行类型在框架边界放宽（Record）：回调里按本页的行类型取用
const asRow = (row: object) => row as ConfigRow

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('settings.configs.search'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('settings.configs.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'name',
    title: t('settings.configs.fields.name'),
    dataType: 'string',
    sortable: true,
    importable: true,
    required: true,
    exportable: true,
    minWidth: 160,
    order: 1,
  },
  {
    key: 'key',
    title: t('settings.configs.fields.key'),
    dataType: 'string',
    sortable: true,
    importable: true,
    required: true,
    exportable: true,
    minWidth: 180,
    order: 2,
  },
  {
    key: 'group',
    title: t('settings.configs.fields.group'),
    dataType: 'string',
    sortable: true,
    advancedSearch: true,
    importable: true,
    exportable: true,
    minWidth: 100,
    order: 3,
  },
  {
    key: 'dataType',
    title: t('settings.configs.fields.data_type'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    importable: true,
    exportable: true,
    options: dataTypeOptions.value,
    width: 110,
    order: 4,
  },
  {
    key: 'value',
    title: t('settings.configs.fields.value'),
    dataType: 'text',
    importable: true,
    render: row => valueText(asRow(row), asRow(row).value),
    ellipsis: true,
    minWidth: 160,
    order: 5,
  },
  {
    key: 'defaultValue',
    title: t('settings.configs.fields.default_value'),
    dataType: 'text',
    visible: false,
    importable: true,
    order: 5.5,
  },
  {
    key: 'owner',
    title: t('settings.configs.fields.owner'),
    dataType: 'enum',
    searchable: true,
    options: ownerOptions.value,
    render: row => ownerLabel(asRow(row)),
    width: 90,
    order: 6,
  },
  {
    key: 'isEncrypted',
    title: t('settings.configs.fields.encrypted'),
    dataType: 'boolean',
    advancedSearch: true,
    options: yesNoOptions.value,
    width: 90,
    order: 7,
  },
  {
    key: 'isBuiltIn',
    title: t('settings.configs.built_in'),
    dataType: 'boolean',
    width: 80,
    order: 8,
  },
  {
    key: 'allowTenantOverride',
    title: t('settings.configs.fields.allow_tenant_override'),
    dataType: 'boolean',
    width: 120,
    order: 9,
  },
  {
    key: 'status',
    title: t('settings.configs.fields.status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    render: row => renderTag(statusLabel(asRow(row).status), asRow(row).status === 'Active'
      ? 'success'
      : 'danger'),
    width: 90,
    order: 10,
  },
  {
    key: 'order',
    title: t('settings.configs.fields.order'),
    dataType: 'number',
    sortable: true,
    importable: true,
    exportable: true,
    width: 80,
    order: 11,
  },
  {
    key: 'description',
    title: t('settings.configs.fields.description'),
    dataType: 'text',
    visible: false,
    importable: true,
    order: 11.5,
  },
  {
    key: 'createdAt',
    title: t('settings.configs.fields.created_at'),
    dataType: 'datetime',
    sortable: true,
    exportable: true,
    minWidth: 170,
    order: 12,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'settings.configs',
  pageName: t('settings.configs.title'),
  exportPermission: 'settings.configs.read',
  importPermission: 'settings.configs.create',
  batchRemovable: true,
  removePermission: 'settings.configs.delete',
  statusPermission: 'settings.configs.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('settings.configs.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'settings.configs.create',
    },
    {
      key: 'view',
      title: t('common.actions.view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    // 另一侧的参数只读：平台看得见租户参数、租户看得见平台参数，都改不了
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      visible: row => editor.isOwn(asRow(row)),
      permission: 'settings.configs.update',
    },
    // 租户覆盖平台参数：同键新建一条本租户的参数
    {
      key: 'override',
      title: t('settings.configs.actions.override'),
      scope: 'row',
      icon: 'lucide:copy-plus',
      visible: row => editor.canOverride(asRow(row)),
      permission: 'settings.configs.create',
    },
    {
      key: 'toggle',
      title: t('settings.configs.actions.toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).status === 'Active', asRow(row).name),
      visible: row => editor.isOwn(asRow(row)),
      permission: 'settings.configs.update',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).name),
      visible: row => editor.isOwn(asRow(row)) && !asRow(row).isBuiltIn,
      permission: 'settings.configs.delete',
    },
  ],
}))

// ── 行 / 页面操作分发 ──
function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  // 新建是页面级操作，没有行；其余都对着点中的那一行。开弹窗前先收起上次报出的字段错误
  switch (payload.key) {
    case 'create':
      fieldErrors.clear()
      editor.startCreate()
      break
    case 'view':
      if (row)
        openDetail(row)
      break
    case 'edit':
      if (row) {
        fieldErrors.clear()
        editor.startEdit(row)
      }
      break
    case 'override':
      if (row) {
        fieldErrors.clear()
        editor.startOverride(row)
      }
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

const modalTitle = computed(() => {
  switch (editor.mode.value) {
    case 'edit': return t('settings.configs.edit_title')
    case 'override': return t('settings.configs.override_title')
    default: return t('settings.configs.create_title')
  }
})

/** 数字与布尔的控件只占一列，值与缺省值并排；文本与 JSON 各占整行 */
const isWideValue = computed(() => editor.form.dataType !== 'Number' && editor.form.dataType !== 'Boolean')

/** 编辑加密参数时拿不到原值，值留空即保留它 */
const keepsValue = computed(() => editor.isEdit.value && editor.form.isEncrypted)

/** 换数据类型：填过的内容留着，与新类型不符的当场报在字段下方 */
function changeDataType(type: ConfigDataType) {
  editor.form.dataType = type
  fieldErrors.reveal('value')
  fieldErrors.reveal('defaultValue')
}

/** 保存编辑弹窗 */
async function onSubmit() {
  // 必填或类型没过就停在弹窗里，错误已显示在字段下方
  if (!fieldErrors.check())
    return
  // 后端拒绝：弹窗留着，改好可再存
  await runWithToast('save', () => editor.submit(), reload)
}

/** 删除一条参数，确认框由 SchemaPage 出 */
async function removeRow(row: ConfigRow) {
  // 内建参数等删不了的，提示后端给的原因
  await runWithToast('delete', () => resource.remove?.(row.id), reload)
}

/** 启用与停用互换，确认框由 SchemaPage 出 */
async function toggleStatus(row: ConfigRow) {
  await runWithToast('status', () => resource.updateStatus?.(row.id, row.status !== 'Active'), reload)
}

// ── 查看详情 ──
const detailOpen = ref(false)
const detail = ref<ConfigRow | null>(null)

/** 打开详情弹窗，直接用列表行上的数据 */
function openDetail(row: ConfigRow) {
  detail.value = row
  detailOpen.value = true
}
</script>

<template>
  <SchemaPage
    ref="schemaPageRef"
    :schema="schema"
    @action="onAction"
  >
    <XhDialogRoot v-model:open="detailOpen">
      <XhDialogContent class="xh-mgmt-detail-modal max-w-3xl">
        <XhDialogHeader>
          <XhDialogTitle>
            <div v-if="detail" class="det-hd-entity">
              <div class="det-hd-ico">
                <Icon icon="lucide:sliders-horizontal" width="22" height="22" />
              </div>
              <div class="min-w-0">
                <div class="det-hd-name">
                  {{ detail.name }}
                </div>
                <div class="det-hd-sub">
                  {{ detail.key }}
                </div>
              </div>
            </div>
          </XhDialogTitle>
        </XhDialogHeader>
        <XhDialogCloseTrigger />
        <XhDialogBody class="xh-overlay-body">
          <XhDescriptionsRoot v-if="detail" :columns="2" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('settings.configs.fields.group') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ orDash(detail.group) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('settings.configs.fields.data_type') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ dataTypeLabel(detail.dataType) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('settings.configs.fields.owner') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ ownerLabel(detail) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('settings.configs.fields.status') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ statusLabel(detail.status) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('settings.configs.fields.encrypted') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ yesNoText(detail.isEncrypted) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('settings.configs.built_in') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ yesNoText(detail.isBuiltIn) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('settings.configs.fields.allow_tenant_override') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ yesNoText(detail.allowTenantOverride) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('settings.configs.fields.order') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.order }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('settings.configs.fields.created_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(detail.createdAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('settings.configs.fields.modified_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.modifiedAt ? formatDate(detail.modifiedAt) : '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <!-- 跨列项排在末尾：边框按子节点奇偶画竖线，跨列项之后的项奇偶会与实际列位错开 -->
            <XhDescriptionsItem style="grid-column: span 2">
              <XhDescriptionsLabel>{{ t('settings.configs.fields.value') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <span v-if="detail.isEncrypted" class="text-caption text-fg-muted">{{ t('settings.configs.encrypted_hint') }}</span>
                <pre v-else class="config-value-block">{{ orDash(detail.value) }}</pre>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem style="grid-column: span 2">
              <XhDescriptionsLabel>{{ t('settings.configs.fields.default_value') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <pre class="config-value-block">{{ orDash(detail.defaultValue) }}</pre>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem style="grid-column: span 2">
              <XhDescriptionsLabel>{{ t('settings.configs.fields.description') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ orDash(detail.description) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
        </XhDialogBody>
        <XhDialogFooter>
          <XhButton variant="subtle" size="sm" @click="detailOpen = false">
            {{ t('common.actions.close') }}
          </XhButton>
        </XhDialogFooter>
      </XhDialogContent>
    </XhDialogRoot>

    <XEditModal
      v-model:show="editor.open.value"
      :title="modalTitle"
      :loading="editor.submitting.value"
      :form-id="editFormId"
    >
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="config-form" @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('settings.configs.fields.name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.name" name="name" clearable />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('key')" :required="!editor.isEdit.value">
          <XhFieldLabel>{{ t('settings.configs.fields.key') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.key" name="key" clearable autocomplete="off" :disabled="editor.mode.value !== 'create'" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('key') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('settings.configs.fields.group') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.group" name="group" clearable />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('settings.configs.fields.data_type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect
              :value="editor.form.dataType"
              name="dataType"
              :options="dataTypeOptions"
              @update:value="type => changeDataType(type as ConfigDataType)"
            />
          </XhFieldControl>
        </XhFieldRoot>
        <!-- 值与缺省值的控件随数据类型换；离开字段时就报出与类型不符的内容 -->
        <XhFieldRoot :class="{ 'xh-span-2': isWideValue }" :invalid="fieldErrors.invalid('value')" @focusout="fieldErrors.reveal('value')">
          <XhFieldLabel>{{ t('settings.configs.fields.value') }}</XhFieldLabel>
          <XhFieldControl :as-child="false">
            <ConfigValueInput
              v-model:value="editor.form.value"
              name="value"
              :data-type="editor.form.dataType"
              :rows="4"
              :keeps-value="keepsValue"
            />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('value') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :class="{ 'xh-span-2': isWideValue }" :invalid="fieldErrors.invalid('defaultValue')" @focusout="fieldErrors.reveal('defaultValue')">
          <XhFieldLabel>{{ t('settings.configs.fields.default_value') }}</XhFieldLabel>
          <XhFieldControl :as-child="false">
            <ConfigValueInput
              v-model:value="editor.form.defaultValue"
              name="defaultValue"
              :data-type="editor.form.dataType"
              :rows="3"
            />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('defaultValue') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('settings.configs.fields.encrypted') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="editor.form.isEncrypted" name="isEncrypted" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="isPlatformCaller()">
          <XhFieldLabel>{{ t('settings.configs.fields.allow_tenant_override') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="editor.form.allowTenantOverride" name="allowTenantOverride" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('settings.configs.fields.order') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.order" name="order" :min="0" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="editor.isEdit.value">
          <XhFieldLabel>{{ t('settings.configs.fields.status') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="editor.form.status" name="status" :options="statusOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('settings.configs.fields.description') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.description" name="description" type="textarea" :rows="2" clearable />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>

<style scoped>
.config-value-block {
  margin: 0;
  max-height: calc(var(--xh-space-8) * 7);
  overflow: auto;
  padding: var(--xh-space-2) var(--xh-space-3);
  border-radius: var(--xh-shape-inset);
  background: var(--xh-bg-subtle);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-text-caption-size);
  line-height: 1.5;
  white-space: pre-wrap;
  word-break: break-all;
}
</style>
