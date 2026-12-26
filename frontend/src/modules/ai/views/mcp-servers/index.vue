<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!--
  AI / MCP 服务
  接口取自后端契约（mcp-servers.*、mcp-tools.*）：登记助手能连接的外部 MCP 服务，工具在抽屉里拉取与放行
  密钥不回显、编辑时留空即保留；启停走行内操作
-->
<script setup lang="ts">
import type { McpServerRow, McpServerStatus } from './use-mcp-servers'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSwitch } from '@xihan-ui/vue'
import { computed, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, renderTag, SchemaPage, statusConfirmText, XEditModal, XFieldLabel, XInput, XNumberInput, XSelect } from '~/components'
import { notification, runWithToast, toast, useFieldErrors } from '~/composables'
import { mcpServers } from '~/contracts'
import { LONG_TIMEOUT_MS, throwOnFailed } from '~/request'
import { formatDate } from '~/utils'
import McpToolsDrawer from './components/McpToolsDrawer.vue'
import { AUTHENTICATIONS, mcpServerProblems, mcpServersResource, needsParameterName, useMcpServerEditor } from './use-mcp-servers'

defineOptions({ name: 'AiMcpServersPage' })

const { t } = useI18n()
const editor = useMcpServerEditor()
const resource = mcpServersResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => mcpServerProblems(t, editor.form, editor.editing.value),
  root: editFormId,
})
const schemaPageRef = ref<SchemaPageInstance | null>(null)
/** 正在测试连接的那一行；没有在测为 null */
const testingId = ref<null | string>(null)
const toolsOpen = ref(false)
/** 工具抽屉正在看的服务 */
const toolsOf = ref<McpServerRow | null>(null)

/** 重新加载列表当前页 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** SchemaPage 的行类型放宽过，回调里按本页的行类型取用 */
const asRow = (row: object) => row as McpServerRow

/** 启停状态的显示名 */
function statusLabel(status: McpServerStatus): string {
  return status === 'Active'
    ? t('common.statuses.enabled')
    : t('common.statuses.disabled')
}

const statusOptions = computed<SelectOption[]>(() => (['Active', 'Disabled'] as const).map(status => ({
  label: statusLabel(status),
  value: status,
})))
const authenticationOptions = computed<SelectOption[]>(() => AUTHENTICATIONS.map(item => ({
  label: t(item.labelKey),
  value: item.value,
})))

const fields = computed<ListFieldSchema[]>(() => [
  // 仅搜索（不作为列）
  {
    key: 'keyword',
    title: t('ai.mcp_servers.col_name'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('ai.mcp_servers.search_placeholder'),
    order: 0,
  },
  {
    key: 'name',
    title: t('ai.mcp_servers.col_name'),
    dataType: 'string',
    minWidth: 160,
    fixed: 'left',
    sortable: true,
    order: 1,
  },
  {
    key: 'code',
    title: t('ai.mcp_servers.col_code'),
    dataType: 'string',
    minWidth: 120,
    sortable: true,
    order: 2,
  },
  {
    key: 'endpoint',
    title: t('ai.mcp_servers.col_endpoint'),
    dataType: 'string',
    minWidth: 220,
    order: 3,
  },
  {
    key: 'toolCount',
    title: t('ai.mcp_servers.col_tool_count'),
    dataType: 'number',
    width: 90,
    order: 4,
  },
  {
    key: 'approvedToolCount',
    title: t('ai.mcp_servers.col_approved_tool_count'),
    dataType: 'number',
    width: 90,
    order: 5,
  },
  {
    key: 'allowTenants',
    title: t('ai.mcp_servers.col_allow_tenants'),
    dataType: 'boolean',
    width: 120,
    order: 6,
    render: row => asRow(row).allowTenants
      ? renderTag(t('common.statuses.yes'), 'info')
      : renderTag(t('common.statuses.no'), 'neutral'),
  },
  {
    key: 'status',
    title: t('ai.common.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    sortable: true,
    options: statusOptions.value,
    searchPlaceholder: t('ai.common.status'),
    width: 110,
    order: 7,
    render: row => renderTag(statusLabel(asRow(row).status), asRow(row).status === 'Active'
      ? 'success'
      : 'danger'),
  },
  {
    key: 'syncedAt',
    title: t('ai.mcp_servers.col_synced_at'),
    dataType: 'datetime',
    width: 170,
    sortable: true,
    order: 8,
    render: row => asRow(row).syncedAt
      ? formatDate(asRow(row).syncedAt!)
      : '-',
  },
  {
    key: 'order',
    title: t('ai.common.order'),
    dataType: 'number',
    width: 100,
    sortable: true,
    order: 9,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'ai.mcp-servers',
  batchRemovable: true,
  removePermission: 'ai.mcp-servers.delete',
  pageName: t('ai.mcp_servers.title'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('ai.mcp_servers.add'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'ai.mcp-servers.create',
    },
    {
      key: 'tools',
      title: t('ai.mcp_servers.action_tools'),
      scope: 'row',
      icon: 'lucide:wrench',
      permission: 'ai.mcp-tools.read',
    },
    {
      key: 'test',
      title: t('ai.mcp_servers.action_test'),
      scope: 'row',
      tone: 'info',
      icon: 'lucide:plug',
      permission: 'ai.mcp-servers.execute',
      disabled: row => testingId.value === asRow(row).id,
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'ai.mcp-servers.update',
    },
    {
      key: 'toggle',
      title: t('ai.common.toggle_status'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).status === 'Active', asRow(row).name),
      permission: 'ai.mcp-servers.update',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:trash-2',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).name),
      permission: 'ai.mcp-servers.delete',
    },
  ],
}))

/** 分发页面与行操作：新建、看工具、测试连接、编辑、启停、删除 */
function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      fieldErrors.clear()
      editor.startCreate()
      break
    case 'tools':
      if (row) {
        toolsOf.value = row
        toolsOpen.value = true
      }
      break
    case 'test':
      if (row)
        void handleTest(row)
      break
    case 'edit':
      if (row)
        void handleEdit(row)
      break
    case 'toggle':
      if (row)
        void handleToggle(row)
      break
    case 'delete':
      if (row)
        void handleDelete(row)
      break
  }
}

/** 测试一个服务的连接，结果用通知显示 */
async function handleTest(row: McpServerRow) {
  // 这一行进入测试中，同时出加载提示；要等对方应答，超时放长
  testingId.value = row.id
  const loading = toast.loading(t('ai.mcp_servers.testing'))
  try {
    const result = await mcpServers.test({ id: row.id }, { timeoutMs: LONG_TIMEOUT_MS })
    loading.destroy()
    // 成功 5 秒后自动关闭，失败常驻待看完
    if (result.success) {
      notification.success(t('ai.mcp_servers.test_success'), {
        // 对方不报名称时用登记的名称
        description: t('ai.mcp_servers.test_detail', {
          name: [result.serverName ?? row.name, result.serverVersion].filter(Boolean).join(' '),
          count: result.toolCount,
          ms: result.elapsedMilliseconds,
        }),
        duration: 5000,
      })
    }
    else {
      notification.danger(t('ai.mcp_servers.test_failed'), {
        description: result.message ?? '',
        duration: 0,
      })
    }
  }
  // 下面是请求本身没成（无权限、密钥解不开等），与「测了但连不上」分开提示
  catch (error) {
    loading.destroy()
    toast.danger((error as Error).message || t('ai.mcp_servers.test_error'))
  }
  finally {
    testingId.value = null
  }
}

/** 取详情打开编辑弹窗；取不到就不打开，只提示 */
async function handleEdit(row: McpServerRow) {
  try {
    fieldErrors.clear()
    await editor.startEdit(row.id)
  }
  catch (error) {
    toast.danger((error as Error).message || t('ai.common.load_detail_failed'))
  }
}

/** 启用与停用互换，成功后刷新列表 */
async function handleToggle(row: McpServerRow) {
  try {
    // 带上这一行的并发戳：列表加载之后别人改过的，后端拒绝并提示
    await mcpServers.setStatus({
      id: row.id,
      concurrencyStamp: row.concurrencyStamp,
      status: row.status === 'Active'
        ? 'Disabled'
        : 'Active',
    })
    toast.success(t('ai.common.status_updated'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('ai.common.status_update_failed'))
  }
}

/** 删除一个服务并刷新列表；批量接口里的逐项失败也抛出来提示 */
async function handleDelete(row: McpServerRow) {
  await runWithToast('delete', async () => {
    const result = await mcpServers.delete({
      ids: [row.id],
    })
    throwOnFailed(result)
  }, reload)
}

const modalTitle = computed(() => editor.isEdit.value
  ? t('ai.mcp_servers.modal_edit_title')
  : t('ai.mcp_servers.modal_add_title'))

/** 提交服务表单：前端查出问题就报在字段下方、不发请求；成功后提示并刷新列表，失败提示、弹窗留着 */
async function onSubmit() {
  if (!fieldErrors.check())
    return
  await runWithToast('save', () => editor.submit(), reload)
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <XEditModal
      v-model:show="editor.open.value"
      :title="modalTitle"
      :loading="editor.submitting.value"
      :form-id="editFormId"
    >
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" novalidate @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('code')" required>
          <XFieldLabel :help="t('ai.mcp_servers.form_code_hint')">
            {{ t('ai.mcp_servers.form_code') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.code" name="code" clearable :max-length="32" :disabled="editor.isEdit.value" :placeholder="t('ai.mcp_servers.form_code_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('ai.mcp_servers.form_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.name" name="name" clearable />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('endpoint')" required class="xh-span-2">
          <XFieldLabel :help="t('ai.mcp_servers.form_endpoint_hint')">
            {{ t('ai.mcp_servers.form_endpoint') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.endpoint" name="endpoint" clearable placeholder="https://mcp.example.com/mcp" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('endpoint') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('ai.mcp_servers.form_authentication') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="editor.form.authentication" name="authentication" :options="authenticationOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="needsParameterName(editor.form.authentication)" :invalid="fieldErrors.invalid('parameterName')" required>
          <XhFieldLabel>{{ t('ai.mcp_servers.form_parameter_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.parameterName" name="parameterName" clearable :max-length="100" :placeholder="editor.form.authentication === 'Query' ? 'key' : 'X-API-Key'" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('parameterName') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-if="editor.form.authentication !== 'None'" :invalid="fieldErrors.invalid('secret')" :required="!editor.editing.value?.hasSecret" :class="{ 'xh-span-2': needsParameterName(editor.form.authentication) }">
          <XhFieldLabel>{{ editor.editing.value?.hasSecret ? t('ai.mcp_servers.form_secret_edit') : t('ai.mcp_servers.form_secret') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.secret" name="secret" clearable type="password" autocomplete="new-password" :max-length="1000" :placeholder="t('ai.mcp_servers.form_secret_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('secret') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XFieldLabel :help="t('ai.mcp_servers.form_timeout_seconds_hint')">
            {{ t('ai.mcp_servers.form_timeout_seconds') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.timeoutSeconds" name="timeoutSeconds" :min="1" :max="300" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('ai.common.order') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.order" name="order" :min="0" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!editor.isEdit.value">
          <XhFieldLabel>{{ t('ai.common.status') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="editor.form.status" name="status" :options="statusOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XFieldLabel :help="t('ai.mcp_servers.form_allow_tenants_hint')">
            {{ t('ai.mcp_servers.form_allow_tenants') }}
          </XFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="editor.form.allowTenants" name="allowTenants" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('ai.common.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.remark" name="remark" clearable :rows="2" type="textarea" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
    <McpToolsDrawer v-model:open="toolsOpen" :server="toolsOf" @changed="reload" />
  </SchemaPage>
</template>
