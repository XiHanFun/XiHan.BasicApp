<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { EditionRow, EditionStatus } from './use-editions'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhDrawerBody, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerFooter, XhDrawerHeader, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSwitch, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, h, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, Icon, renderTag, SchemaPage, XEditModal, XFieldLabel, XInput, XNumberInput, XPermissionTransfer, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { useAuthStore } from '~/stores'
import { formatPrice } from '../subscription/subscription'
import { editionFormProblems, editionsResource, setDefaultEdition, toWhitelistItems, useEditionEditor, useEditionPermissions } from './use-editions'

defineOptions({ name: 'TenancyEditionsView' })

const { t } = useI18n()
const auth = useAuthStore()
const resource = editionsResource()
const editor = useEditionEditor()
const whitelist = useEditionPermissions()

/** 白名单只读还是可改：改要 tenancy.editions.update，看只要能进本页 */
const canEditWhitelist = computed(() => auth.can('tenancy.editions.update'))

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const editionErrors = useFieldErrors({
  validate: () => editionFormProblems(t, editor.form, editor.isEdit.value),
  root: editFormId,
})
const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 让列表重新取数 */
function reload() {
  void schemaPageRef.value?.reload()
}

// ── 字段单一事实源（列；editions.list 不收筛选与排序，故不登记搜索与可排序字段） ──
// SchemaPage 的行类型在框架边界放宽（Record）：回调里按本页的行类型取用
const asRow = (row: object) => row as EditionRow

/** 名称下带一行说明；渲染函数节点不带页面 scope，用全局工具类 */
function renderName(row: EditionRow) {
  return h('div', { class: 'flex min-w-0 flex-col' }, [
    h('span', { class: 'font-medium' }, row.name),
    row.description
      ? h('span', { class: 'truncate text-caption text-fg-muted' }, row.description)
      : null,
  ])
}

/** 价格：免费出标签，没标价为 -，其余带人民币符号与两位小数 */
function renderPrice(row: EditionRow) {
  if (row.isFree)
    return renderTag(t('tenancy.editions.free'), 'success')
  return row.price === null || row.price === undefined
    ? '-'
    : formatPrice(row.price)
}

/** 计费周期，没标周期为 - */
function billingPeriodText(row: EditionRow): string {
  return row.billingPeriodMonths === null || row.billingPeriodMonths === undefined
    ? '-'
    : t('tenancy.editions.billing_period_months', { count: row.billingPeriodMonths })
}

/** 上限为空即不限 */
function userLimitText(row: EditionRow): string {
  return row.userLimit === null || row.userLimit === undefined
    ? t('tenancy.editions.unlimited')
    : String(row.userLimit)
}

/** 存储上限，为空即不限 */
function storageLimitText(row: EditionRow): string {
  return row.storageLimitMb === null || row.storageLimitMb === undefined
    ? t('tenancy.editions.unlimited')
    : t('tenancy.editions.storage_mb', { size: row.storageLimitMb })
}

// 状态值是契约字面量，文案键静态写出以便 i18n 门禁核对
function statusLabel(status: EditionStatus): string {
  return status === 'Disabled'
    ? t('tenancy.editions.status_disabled')
    : t('tenancy.editions.status_active')
}

const statusOptions = computed<SelectOption[]>(() => (['Active', 'Disabled'] as const).map(status => ({
  label: statusLabel(status),
  value: status,
})))

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'code',
    title: t('tenancy.editions.fields.code'),
    dataType: 'string',
    exportable: true,
    minWidth: 140,
    order: 1,
  },
  {
    key: 'name',
    title: t('tenancy.editions.fields.name'),
    dataType: 'string',
    exportable: true,
    render: row => renderName(asRow(row)),
    minWidth: 180,
    order: 2,
  },
  {
    key: 'price',
    title: t('tenancy.editions.fields.price'),
    dataType: 'money',
    exportable: true,
    render: row => renderPrice(asRow(row)),
    width: 110,
    order: 3,
  },
  {
    key: 'billingPeriodMonths',
    title: t('tenancy.editions.fields.billing_period'),
    dataType: 'number',
    exportable: true,
    render: row => billingPeriodText(asRow(row)),
    width: 100,
    order: 4,
  },
  {
    key: 'userLimit',
    title: t('tenancy.editions.fields.user_limit'),
    dataType: 'number',
    exportable: true,
    render: row => userLimitText(asRow(row)),
    width: 100,
    order: 5,
  },
  {
    key: 'storageLimitMb',
    title: t('tenancy.editions.fields.storage_limit'),
    dataType: 'number',
    exportable: true,
    render: row => storageLimitText(asRow(row)),
    width: 120,
    order: 6,
  },
  {
    key: 'isFree',
    title: t('tenancy.editions.fields.is_free'),
    dataType: 'boolean',
    exportable: true,
    render: row => renderTag(asRow(row).isFree
      ? t('common.statuses.yes')
      : t('common.statuses.no'), asRow(row).isFree
      ? 'success'
      : 'neutral'),
    width: 86,
    order: 7,
  },
  {
    key: 'isDefault',
    title: t('tenancy.editions.fields.is_default'),
    dataType: 'boolean',
    exportable: true,
    render: row => (asRow(row).isDefault
      ? renderTag(t('tenancy.editions.default_badge'), 'warning')
      : '-'),
    width: 100,
    order: 8,
  },
  {
    key: 'status',
    title: t('tenancy.editions.fields.status'),
    dataType: 'enum',
    options: statusOptions.value,
    exportable: true,
    render: row => renderTag(statusLabel(asRow(row).status), asRow(row).status === 'Active'
      ? 'success'
      : 'danger'),
    width: 90,
    order: 8.5,
  },
  {
    key: 'permissionCount',
    title: t('tenancy.editions.fields.permissions'),
    dataType: 'number',
    exportable: true,
    width: 100,
    order: 9,
  },
  {
    key: 'tenantCount',
    title: t('tenancy.editions.fields.tenants'),
    dataType: 'number',
    exportable: true,
    width: 100,
    order: 10,
  },
  {
    key: 'order',
    title: t('tenancy.editions.fields.order'),
    dataType: 'number',
    exportable: true,
    width: 80,
    order: 11,
  },
  {
    key: 'description',
    title: t('tenancy.editions.fields.description'),
    dataType: 'text',
    visible: false,
    exportable: true,
    order: 11.5,
  },
  {
    key: 'createdAt',
    title: t('tenancy.editions.fields.created_at'),
    dataType: 'datetime',
    exportable: true,
    minWidth: 170,
    order: 12,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'tenancy.editions',
  pageName: t('tenancy.editions.title'),
  exportPermission: 'tenancy.editions.read',
  batchRemovable: true,
  removePermission: 'tenancy.editions.delete',
  statusPermission: 'tenancy.editions.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('tenancy.editions.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'tenancy.editions.create',
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'tenancy.editions.update',
    },
    {
      key: 'enable',
      title: t('tenancy.editions.actions.enable'),
      scope: 'row',
      tone: 'success',
      icon: 'lucide:play',
      confirm: true,
      confirmText: row => t('tenancy.editions.enable_confirm', { name: asRow(row).name }),
      visible: row => asRow(row).status === 'Disabled',
      permission: 'tenancy.editions.update',
    },
    {
      key: 'disable',
      title: t('tenancy.editions.actions.disable'),
      scope: 'row',
      tone: 'warning',
      icon: 'lucide:pause',
      confirm: true,
      confirmText: row => t('tenancy.editions.disable_confirm', { name: asRow(row).name }),
      visible: row => asRow(row).status === 'Active',
      permission: 'tenancy.editions.update',
    },
    {
      key: 'set-default',
      title: t('tenancy.editions.actions.set_default'),
      scope: 'row',
      icon: 'lucide:star',
      confirm: true,
      confirmText: row => t('tenancy.editions.set_default_confirm', { name: asRow(row).name }),
      visible: row => !asRow(row).isDefault,
      permission: 'tenancy.editions.update',
    },
    {
      key: 'permissions',
      title: t('tenancy.editions.actions.permissions'),
      scope: 'row',
      icon: 'lucide:shield-check',
      permission: 'tenancy.editions.read',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).name),
      permission: 'tenancy.editions.delete',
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
      editionErrors.clear()
      editor.startCreate()
      break
    case 'edit':
      if (row) {
        editionErrors.clear()
        editor.startEdit(row)
      }
      break
    case 'enable':
      if (row)
        void toggleStatus(row, true)
      break
    case 'disable':
      if (row)
        void toggleStatus(row, false)
      break
    case 'set-default':
      if (row)
        void setDefault(row)
      break
    case 'permissions':
      if (row)
        void whitelist.start(row)
      break
    case 'delete':
      if (row)
        void removeRow(row)
      break
  }
}

/** 保存编辑弹窗；新建的接着打开白名单抽屉 */
async function onSubmit() {
  // 必填没过或免费套餐标了价，错误已显示在字段下方
  if (!editionErrors.check())
    return
  // 先记下是不是新建，保存之后还要用
  const creating = !editor.isEdit.value
  let saved: EditionRow
  try {
    saved = await editor.submit()
  }
  catch (error) {
    // 后端拒绝：弹窗留着，改好可再存
    toast.danger((error as Error).message || t('common.messages.save_failed'))
    return
  }
  toast.success(t('common.messages.save_success'))
  reload()
  // 新套餐的白名单是空的（什么都不放行）：建好接着勾选
  if (creating && canEditWhitelist.value)
    void whitelist.start(saved)
}

/** 启用或停用套餐，确认框由 SchemaPage 出 */
async function toggleStatus(row: EditionRow, enabled: boolean) {
  try {
    await resource.updateStatus?.(row.id, enabled)
    toast.success(enabled
      ? t('tenancy.editions.enabled')
      : t('tenancy.editions.disabled'))
    reload()
  }
  catch (error) {
    // 缺省套餐不能停用，提示后端给的原因
    toast.danger((error as Error).message || t('common.messages.status_failed'))
  }
}

/** 把这个套餐设为缺省，之后开通租户没选套餐就用它 */
async function setDefault(row: EditionRow) {
  try {
    await setDefaultEdition(row.id)
    toast.success(t('tenancy.editions.set_default_success'))
    reload()
  }
  catch (error) {
    // 停用的套餐不能设为缺省，提示后端给的原因
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}

/** 删除一个套餐，确认框由 SchemaPage 出 */
async function removeRow(row: EditionRow) {
  try {
    await resource.remove?.(row.id)
    toast.success(t('common.messages.delete_success'))
    reload()
  }
  catch (error) {
    // 还有租户绑着的套餐删不了，提示后端给的原因
    toast.danger((error as Error).message || t('common.messages.delete_failed'))
  }
}

// ── 白名单抽屉 ──
const whitelistItems = computed(() => toWhitelistItems(whitelist.catalog.value, whitelist.whitelist.value, t('tenancy.editions.permissions_outside')))
/** 目录里没有的码，界面上另作标记 */
const outsideCodes = computed(() => new Set(whitelistItems.value.filter(item => item.outside).map(item => item.basicId)))

/** 保存白名单勾选 */
async function saveWhitelist() {
  // 存成后刷新列表；没存成而有原因的提示原因，没原因即条件不够、根本没发请求
  if (await whitelist.save()) {
    toast.success(t('tenancy.editions.permissions_saved'))
    reload()
  }
  else if (whitelist.saveError.value) {
    toast.danger(whitelist.saveError.value)
  }
}
</script>

<template>
  <SchemaPage
    ref="schemaPageRef"
    :schema="schema"
    @action="onAction"
  >
    <XEditModal
      v-model:show="editor.open.value"
      :title="editor.isEdit.value ? t('tenancy.editions.edit_title') : t('tenancy.editions.create_title')"
      :loading="editor.submitting.value"
      :form-id="editFormId"
    >
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="edition-form" @submit="onSubmit">
        <XhFieldRoot :invalid="editionErrors.invalid('code')" :required="!editor.isEdit.value">
          <XhFieldLabel>{{ t('tenancy.editions.fields.code') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.code" name="code" clearable autocomplete="off" :disabled="editor.isEdit.value" :placeholder="t('tenancy.editions.code_placeholder')">
              <!-- 随机生成只在新建时出现；type="button" 防止把整表提交掉 -->
              <template v-if="!editor.isEdit.value" #suffix>
                <XhButton
                  variant="ghost"
                  size="sm"
                  icon-only
                  class="edition-code-random"
                  :aria-label="t('tenancy.editions.code_random')"
                  :title="t('tenancy.editions.code_random')"
                  @click="editor.generateCode()"
                >
                  <Icon icon="lucide:dices" />
                </XhButton>
              </template>
            </XInput>
          </XhFieldControl>
          <XhFieldErrorText>{{ editionErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="editionErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('tenancy.editions.fields.name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.name" name="name" clearable />
          </XhFieldControl>
          <XhFieldErrorText>{{ editionErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <!-- 免费套餐不能标价：打开免费即清空价格、价格框禁用 -->
        <XhFieldRoot :invalid="editionErrors.invalid('price')">
          <XFieldLabel :help="editor.form.isFree ? t('tenancy.editions.price_free_hint') : undefined">
            {{ t('tenancy.editions.fields.price') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.price" name="price" :min="0" :max="99999999" :precision="2" :disabled="editor.form.isFree" :placeholder="t('tenancy.editions.price_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ editionErrors.error('price') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('tenancy.editions.billing_period_form') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.billingPeriodMonths" name="billingPeriodMonths" :min="1" :max="120" :precision="0" :placeholder="t('tenancy.editions.billing_period_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('tenancy.editions.fields.user_limit') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.userLimit" name="userLimit" :min="0" :max="10000000" :precision="0" :placeholder="t('tenancy.editions.limit_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('tenancy.editions.storage_limit_form') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.storageLimitMb" name="storageLimitMb" :min="0" :max="1000000000" :precision="0" :placeholder="t('tenancy.editions.limit_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('tenancy.editions.fields.is_free') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch :checked="editor.form.isFree" name="isFree" @update:checked="editor.setFree" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('tenancy.editions.fields.is_default') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="editor.form.isDefault" name="isDefault" />
          </XhFieldControl>
        </XhFieldRoot>
        <!-- 状态只在新建时选，之后走行操作的启用 / 停用 -->
        <XhFieldRoot v-if="!editor.isEdit.value">
          <XhFieldLabel>{{ t('tenancy.editions.fields.status') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="editor.form.status" name="status" :options="statusOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('tenancy.editions.fields.order') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.order" name="order" :min="0" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('tenancy.editions.fields.description') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.description" name="description" type="textarea" :rows="2" clearable />
          </XhFieldControl>
        </XhFieldRoot>
        <p v-if="!editor.isEdit.value" class="xh-span-2 m-0 text-caption text-fg-muted">
          {{ t('tenancy.editions.create_hint') }}
        </p>
      </XhFormRoot>
    </XEditModal>

    <XhDrawerRoot v-model:open="whitelist.open.value" placement="right">
      <XhDrawerContent class="w-6xl">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ t('tenancy.editions.permissions_title', { name: whitelist.edition.value?.name ?? '' }) }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body" data-testid="edition-permissions">
          <p class="drawer-tip">
            {{ t('tenancy.editions.permissions_hint') }}
          </p>
          <p v-if="whitelist.loadError.value" class="drawer-tip text-fg-danger" role="alert">
            {{ t('tenancy.editions.permissions_load_failed', { reason: whitelist.loadError.value }) }}
          </p>
          <p v-if="outsideCodes.size > 0" class="drawer-tip">
            {{ t('tenancy.editions.permissions_outside_tip') }}
          </p>
          <XPermissionTransfer
            :items="whitelistItems"
            :value="whitelist.checked.value"
            :loading="whitelist.loading.value"
            :disabled="whitelist.loading.value || whitelist.saving.value || !!whitelist.loadError.value || !canEditWhitelist"
            :source-title="t('tenancy.editions.permissions_available')"
            :target-title="t('tenancy.editions.permissions_granted')"
            :search-placeholder="t('tenancy.editions.permissions_search')"
            :other-group-label="t('tenancy.editions.permissions_outside')"
            @update:value="whitelist.setChecked"
          >
            <template #suffix="{ item }">
              <!-- 目录外的码（权限已下线或改了作用侧）：后端不再接受，移到左栏保存即去掉 -->
              <XhTagRoot v-if="outsideCodes.has(item.basicId)" variant="subtle" size="sm" tone="warning">
                <XhTagLabel>{{ t('tenancy.editions.permissions_outside') }}</XhTagLabel>
              </XhTagRoot>
            </template>
          </XPermissionTransfer>
        </XhDrawerBody>
        <XhDrawerFooter>
          <XhButton variant="subtle" @click="whitelist.open.value = false">
            {{ t('common.actions.close') }}
          </XhButton>
          <XhButton
            v-if="canEditWhitelist"
            variant="subtle"
            tone="brand"
            :loading="whitelist.saving.value"
            :disabled="!whitelist.dirty.value || whitelist.loading.value || !!whitelist.loadError.value"
            @click="saveWhitelist"
          >
            <XhButtonIndicator />
            <XhButtonLabel>{{ t('common.actions.save') }}</XhButtonLabel>
          </XhButton>
        </XhDrawerFooter>
      </XhDrawerContent>
    </XhDrawerRoot>
  </SchemaPage>
</template>

<style scoped>
.drawer-tip {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.drawer-tip.text-fg-danger {
  color: var(--xh-fg-danger);
}

/* 编码随机生成触发器：排在输入框盒内，与清除钮同段；焦点环交给浏览器默认样式 */

/* 输入框尾部的随机生成：组件库纯图标钮压到 lg 字形档，不把输入框撑高 */
.edition-code-random {
  --xh-button-h: var(--xh-glyph-size-lg);
  --xh-button-icon-size: var(--xh-glyph-size-sm);

  flex: none;
}
</style>
