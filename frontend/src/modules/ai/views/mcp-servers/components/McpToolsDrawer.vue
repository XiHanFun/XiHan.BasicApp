<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { McpServerRow } from '../use-mcp-servers'
import type { McpSyncResult, McpToolRow } from '../use-mcp-tools'
import type { XDataTableColumn, XDataTablePagination } from '~/components'
import { watchDebounced } from '@vueuse/core'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhButtonPrefix, XhDialogBody, XhDialogCloseTrigger, XhDialogContent, XhDialogHeader, XhDialogRoot, XhDialogTitle, XhDrawerBody, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerHeader, XhDrawerRoot, XhDrawerTitle } from '@xihan-ui/vue'
import { computed, h, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { dialogWidthStyle, Icon, renderRowActionMenu, renderTag, XDataTable, XInput, XJsonBlock } from '~/components'
import { confirmDanger, notification, toast } from '~/composables'
import { useAuthStore } from '~/stores'
import { errorText, formatDate } from '~/utils'
import { pickApprovals, useMcpTools } from '../use-mcp-tools'

/**
 * 一个服务的外部工具抽屉：拉取，查看说明与参数，放行与收回
 *
 * 没声明只读的工具放行时逐个确认；改动后发 changed，让列表刷新工具数
 */
defineOptions({ name: 'McpToolsDrawer' })

const props = defineProps<{
  server: McpServerRow | null
}>()

const emit = defineEmits<{
  changed: []
}>()

const open = defineModel<boolean>('open', { required: true })

const { t } = useI18n()
const auth = useAuthStore()
const state = useMcpTools()
const { server: current, tools, total, page, pageSize, keyword, checked, loading, working } = state

const canSync = computed(() => auth.can('ai.mcp-servers.execute'))
const canApprove = computed(() => auth.can('ai.mcp-tools.update'))
/** 勾选里还没放行的，批量放行只动它们 */
const pending = computed(() => tools.value.filter(tool => checked.value.includes(tool.id) && !tool.isApproved))
/** 正在看参数的工具；关着为 null */
const inspecting = ref<McpToolRow | null>(null)

/** 取数失败只提示，表格留着上一次的内容 */
function notifyLoadFailed(error: unknown) {
  toast.danger(errorText(error) || t('ai.mcp_tools.load_failed'))
}

/** 上一次取数用的关键字 */
let searched = ''

// 每次打开都重取，关着的时候别处可能拉取或放行过
watch(open, (value) => {
  if (!value || !props.server)
    return
  // 关键字随打开清空，这次就是按空的取的
  searched = ''
  state.show(props.server).catch(notifyLoadFailed)
})

// 停下输入再搜；关键字与上次取数的一样就不再取（打开时清空也会走到这里）
watchDebounced(keyword, (value) => {
  if (!open.value || value.trim() === searched)
    return
  searched = value.trim()
  state.restart().catch(notifyLoadFailed)
}, { debounce: 300 })

/** 拉取结果的说明，一行一件事 */
function syncText(result: McpSyncResult): string {
  return [
    t('ai.mcp_tools.sync_detail', { added: result.added, changed: result.changed, removed: result.removed }),
    // 变了的已经退回未放行，提醒重新看过
    result.changed > 0
      ? t('ai.mcp_tools.sync_changed_hint')
      : '',
    result.skipped > 0
      ? t('ai.mcp_tools.sync_skipped', { count: result.skipped })
      : '',
  ].filter(Boolean).join('\n')
}

/** 拉取工具，结果用通知显示；对方不通时库里的工具不动 */
async function handleSync() {
  try {
    const result = await state.sync()
    if (!result)
      return
    if (result.success) {
      notification.success(t('ai.mcp_tools.sync_success'), {
        description: syncText(result),
        duration: 5000,
      })
      emit('changed')
    }
    else {
      notification.danger(t('ai.mcp_tools.sync_failed'), {
        description: result.message ?? '',
        duration: 0,
      })
    }
  }
  // 请求本身没成（无权限、密钥解不开等）
  catch (error) {
    toast.danger(errorText(error) || t('ai.mcp_tools.sync_failed'))
  }
}

/** 放行一个可能会改数据的工具之前再问一次，点了确认为真 */
function confirmModifying(tool: McpToolRow): Promise<boolean> {
  return confirmDanger({
    title: t('ai.mcp_tools.confirm_approve_title'),
    // 工具名是一长串没有空格的字，放不下时从中间折
    content: () => h('span', { class: 'wrap-anywhere' }, t('ai.mcp_tools.confirm_approve', { name: tool.remoteName })),
    okText: t('ai.mcp_tools.action_approve'),
    cancelText: t('common.actions.cancel'),
  })
}

/** 放行几个工具：可能会改数据的逐个确认，一个都没确认就不发请求 */
async function handleApprove(rows: readonly McpToolRow[]) {
  const picked = await pickApprovals(rows, confirmModifying)
  if (picked.length > 0)
    await setApproval(picked, true)
}

/** 放行或收回，成功后提示并让列表刷新工具数 */
async function setApproval(rows: readonly McpToolRow[], approved: boolean) {
  try {
    await state.setApproval(rows, approved)
    toast.success(approved
      ? t('ai.mcp_tools.approved_success', { count: rows.length })
      : t('ai.mcp_tools.withdrawn_success'))
  }
  catch (error) {
    toast.danger(errorText(error) || t('ai.mcp_tools.approval_failed'))
  }
  // 批量里可能成了一部分，工具数照样要刷新
  finally {
    emit('changed')
  }
}

/** 分发行操作：看参数、放行、收回 */
function onRowAction(key: string, tool: McpToolRow) {
  switch (key) {
    case 'schema':
      inspecting.value = tool
      break
    case 'approve':
      void handleApprove([tool])
      break
    case 'withdraw':
      void setApproval([tool], false)
      break
  }
}

/** 一行的「更多」菜单：参数人人能看，放行与收回要权限，按现在的状态二选一 */
function rowActions(tool: McpToolRow) {
  return [
    {
      key: 'schema',
      title: t('ai.mcp_tools.action_schema'),
      icon: 'lucide:braces',
    },
    ...(canApprove.value
      ? [
          tool.isApproved
            ? {
                key: 'withdraw',
                title: t('ai.mcp_tools.action_withdraw'),
                icon: 'lucide:ban',
                tone: 'danger' as const,
                disabled: working.value,
              }
            : {
                key: 'approve',
                title: t('ai.mcp_tools.action_approve'),
                icon: 'lucide:check',
                disabled: working.value,
              },
        ]
      : []),
  ]
}

const columns = computed<XDataTableColumn<McpToolRow>[]>(() => [
  {
    key: 'remoteName',
    title: t('ai.mcp_tools.col_name'),
    width: 200,
    render: tool => h('code', { class: 'mcp-tools__name' }, tool.remoteName),
  },
  {
    key: 'description',
    title: t('ai.mcp_tools.col_description'),
    minWidth: 280,
    // 说明会原样交给模型，全文都要看得到
    render: tool => h('span', { class: 'mcp-tools__description' }, tool.description || '-'),
  },
  {
    key: 'isReadOnly',
    title: t('ai.mcp_tools.col_effect'),
    width: 140,
    render: tool => tool.isReadOnly
      ? renderTag(t('ai.mcp_tools.read_only'), 'neutral')
      : renderTag(t('ai.mcp_tools.may_modify'), 'warning'),
  },
  {
    key: 'isApproved',
    title: t('ai.mcp_tools.col_approval'),
    width: 100,
    render: tool => tool.isApproved
      ? renderTag(t('ai.mcp_tools.approved'), 'success')
      : renderTag(t('ai.mcp_tools.not_approved'), 'neutral'),
  },
  {
    key: 'actions',
    title: t('component.schema_page.actions_column'),
    width: 90,
    render: tool => renderRowActionMenu(rowActions(tool), t('component.schema_page.more'), key => onRowAction(key, tool)),
  },
])

const pagination = computed<XDataTablePagination>(() => ({
  page: page.value,
  pageSize: pageSize.value,
  itemCount: total.value,
  compact: true,
  onUpdatePage: next => void state.goTo(next).catch(notifyLoadFailed),
  onUpdatePageSize: (size) => {
    pageSize.value = size
    state.restart().catch(notifyLoadFailed)
  },
}))
</script>

<template>
  <XhDrawerRoot v-model:open="open" placement="right">
    <XhDrawerContent class="w-6xl">
      <XhDrawerHeader>
        <XhDrawerTitle>{{ t('ai.mcp_tools.title', { name: current?.name ?? '' }) }}</XhDrawerTitle>
      </XhDrawerHeader>
      <XhDrawerCloseTrigger />
      <XhDrawerBody class="xh-overlay-body" data-testid="mcp-tools-drawer">
        <p class="mcp-tools__tip">
          {{ t('ai.mcp_tools.tip') }}
        </p>
        <div class="mcp-tools__bar">
          <XhButton v-if="canSync" variant="solid" tone="brand" size="sm" :loading="working" @click="handleSync">
            <XhButtonIndicator />
            <XhButtonPrefix><Icon icon="lucide:refresh-cw" /></XhButtonPrefix>
            <XhButtonLabel>{{ t('ai.mcp_tools.action_sync') }}</XhButtonLabel>
          </XhButton>
          <XhButton v-if="canApprove" variant="outline" size="sm" :disabled="working || pending.length === 0" @click="handleApprove(pending)">
            <XhButtonPrefix><Icon icon="lucide:check" /></XhButtonPrefix>
            <XhButtonLabel>{{ t('ai.mcp_tools.approve_selected', { count: pending.length }) }}</XhButtonLabel>
          </XhButton>
          <span class="mcp-tools__synced">
            {{ current?.syncedAt ? t('ai.mcp_tools.synced_at', { time: formatDate(current.syncedAt) }) : t('ai.mcp_tools.never_synced') }}
          </span>
          <XInput v-model:value="keyword" class="mcp-tools__search" size="sm" clearable :placeholder="t('ai.mcp_tools.search_placeholder')" :aria-label="t('ai.mcp_tools.search_placeholder')" />
        </div>
        <XDataTable
          v-model:checked-row-keys="checked"
          class="mcp-tools__table"
          :columns="columns"
          :data="tools"
          row-key="id"
          :loading="loading"
          :selectable="canApprove"
          :pagination="pagination"
          max-height="none"
          :empty-text="keyword.trim() ? t('ai.mcp_tools.no_match') : t('ai.mcp_tools.empty')"
        />
      </XhDrawerBody>
    </XhDrawerContent>
  </XhDrawerRoot>
  <XhDialogRoot :open="inspecting !== null" @update:open="(value: boolean) => { if (!value) inspecting = null }">
    <XhDialogContent :style="dialogWidthStyle(720)">
      <XhDialogHeader>
        <XhDialogTitle>{{ t('ai.mcp_tools.schema_title', { name: inspecting?.remoteName ?? '' }) }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger />
      <XhDialogBody>
        <XJsonBlock :raw="inspecting?.inputSchema" :default-expanded-depth="3" max-height="28rem" />
      </XhDialogBody>
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style scoped>
.mcp-tools__tip {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.mcp-tools__bar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--xh-space-2);
}

.mcp-tools__synced {
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.mcp-tools__search {
  inline-size: 16rem;
  max-inline-size: 100%;
  margin-inline-start: auto;
}

:deep(.mcp-tools__name) {
  white-space: normal;
  overflow-wrap: anywhere;
}

:deep(.mcp-tools__description) {
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}
</style>
