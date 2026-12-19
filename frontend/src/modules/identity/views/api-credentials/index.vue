<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ApiCredentialRateLimitMode, ApiCredentialRow } from './use-api-credentials'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import { XhFieldControl, XhFieldErrorText, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { computed, h, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { renderTag, SchemaPage, statusConfirmText, XEditModal, XFieldLabel, XNumberInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { apiCredentialsResource, firstFailure, MAX_PERIOD_SECONDS, MAX_PERMITS, modeLabel, quotaText, RATE_LIMIT_MODES, rateLimitProblems, setRateLimit, setStatus } from './use-api-credentials'

defineOptions({ name: 'IdentityApiCredentialsView' })

const { t } = useI18n()
const resource = apiCredentialsResource()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
/** 列配置与动作给的行不带类型，转成本页的行类型 */
const asRow = (row: object) => row as ApiCredentialRow

/** 按当前查询条件重新取列表 */
function reload() {
  void schemaPageRef.value?.reload()
}

const statusOptions = computed(() => [
  {
    label: t('identity.api_credentials.status_enabled'),
    value: 'true',
  },
  {
    label: t('identity.api_credentials.status_disabled'),
    value: 'false',
  },
])

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('identity.api_credentials.col_keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('identity.api_credentials.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'name',
    title: t('identity.api_credentials.col_name'),
    dataType: 'string',
    minWidth: 140,
    order: 10,
  },
  {
    key: 'appKey',
    title: t('identity.api_credentials.col_app_key'),
    dataType: 'string',
    minWidth: 220,
    order: 11,
  },
  {
    key: 'userName',
    title: t('identity.api_credentials.col_owner'),
    dataType: 'string',
    minWidth: 140,
    order: 12,
    render: (row) => {
      const r = asRow(row)
      return h('div', { class: 'ac-owner' }, [
        h('span', { class: 'ac-owner__name' }, r.displayName || r.userName),
        r.displayName && r.userName
          ? h('span', { class: 'ac-owner__login' }, `@${r.userName}`)
          : null,
      ])
    },
  },
  {
    key: 'isEnabled',
    title: t('identity.api_credentials.col_status'),
    dataType: 'enum',
    searchable: true,
    options: statusOptions.value,
    width: 100,
    order: 13,
    render: row => renderTag(asRow(row).isEnabled
      ? t('identity.api_credentials.status_enabled')
      : t('identity.api_credentials.status_disabled'), asRow(row).isEnabled
      ? 'success'
      : 'neutral'),
  },
  {
    key: 'rateLimitMode',
    title: t('identity.api_credentials.col_rate_limit'),
    dataType: 'string',
    minWidth: 150,
    order: 14,
    render: (row) => {
      const r = asRow(row)
      return renderTag(quotaText(r, t), r.rateLimitMode === 'Custom'
        ? 'info'
        : r.rateLimitMode === 'Unlimited'
          ? 'warning'
          : 'neutral')
    },
  },
  {
    key: 'lastUsedAt',
    title: t('identity.api_credentials.col_last_used'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 15,
  },
  {
    key: 'createdAt',
    title: t('identity.api_credentials.col_created'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 16,
  },
  {
    key: 'userId',
    title: t('identity.api_credentials.col_user_id'),
    dataType: 'string',
    visible: false,
    advancedSearch: true,
    order: 30,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'identity.api-credentials',
  pageName: t('identity.api_credentials.title'),
  exportPermission: 'identity.api-credentials.read',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'rate-limit',
      title: t('identity.api_credentials.action_set_rate_limit'),
      scope: 'row',
      icon: 'lucide:gauge',
      permission: 'identity.api-credentials.update',
    },
    {
      key: 'disable',
      title: t('identity.api_credentials.action_disable'),
      scope: 'row',
      icon: 'lucide:circle-pause',
      tone: 'danger',
      confirm: true,
      confirmText: row => statusConfirmText(t, true, asRow(row).name),
      permission: 'identity.api-credentials.update',
      visible: row => asRow(row).isEnabled,
    },
    {
      key: 'enable',
      title: t('identity.api_credentials.action_enable'),
      scope: 'row',
      icon: 'lucide:circle-play',
      confirm: true,
      confirmText: row => statusConfirmText(t, false, asRow(row).name),
      permission: 'identity.api-credentials.update',
      visible: row => !asRow(row).isEnabled,
    },
    {
      key: 'rate-limit',
      title: t('identity.api_credentials.action_set_rate_limit'),
      scope: 'batch',
      icon: 'lucide:gauge',
      permission: 'identity.api-credentials.update',
    },
    {
      key: 'disable',
      title: t('identity.api_credentials.action_disable'),
      scope: 'batch',
      icon: 'lucide:circle-pause',
      tone: 'danger',
      confirm: true,
      permission: 'identity.api-credentials.update',
    },
    {
      key: 'enable',
      title: t('identity.api_credentials.action_enable'),
      scope: 'batch',
      icon: 'lucide:circle-play',
      confirm: true,
      permission: 'identity.api-credentials.update',
    },
  ],
}))

/** 动作的对象：行操作是那一行，批量操作是勾选的全部 */
function targetsOf(payload: SchemaActionPayload): ApiCredentialRow[] {
  if (payload.row) {
    return [
      asRow(payload.row),
    ]
  }

  return (payload.rows ?? []).map(asRow)
}

/** 行与批量操作的分发；没有对象就不处理 */
function onAction(payload: SchemaActionPayload) {
  const targets = targetsOf(payload)
  if (targets.length === 0) {
    return
  }

  switch (payload.key) {
    case 'rate-limit':
      openRateLimit(targets)
      break
    case 'disable':
    case 'enable':
      void changeStatus(targets, payload.key === 'enable')
      break
  }
}

// ── 启停 ─────────────────────────────────────────────────────────
/** 启停一批凭证 */
async function changeStatus(targets: ApiCredentialRow[], enable: boolean) {
  try {
    const failure = firstFailure(await setStatus(targets.map(r => r.id), enable))
    // 批量接口逐个给结果：有被拒的报第一个原因，其余照样生效，所以都刷新列表
    if (failure) {
      toast.warning(failure)
    }
    else {
      toast.success(t('identity.api_credentials.msg_status_changed'))
    }

    reload()
  }
  catch (e) {
    toast.danger((e as Error).message || t('common.messages.status_failed'))
  }
}

// ── 额度 ─────────────────────────────────────────────────────────
const rateLimitFormId = useId()
const rateLimitOpen = ref(false)
const saving = ref(false)
const rateLimit = reactive<{ ids: string[], mode: ApiCredentialRateLimitMode, permits: null | number, periodSeconds: null | number }>({
  ids: [],
  mode: 'Default',
  permits: null,
  periodSeconds: 60,
})
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const rateLimitErrors = useFieldErrors({
  validate: () => rateLimitProblems(t, rateLimit),
  root: rateLimitFormId,
})

const modeOptions = computed(() => RATE_LIMIT_MODES.map(mode => ({
  label: modeLabel(mode, t),
  value: mode,
})))
const rateLimitTitle = computed(() => rateLimit.ids.length > 1
  ? t('identity.api_credentials.rate_limit_title_many', { count: rateLimit.ids.length })
  : t('identity.api_credentials.rate_limit_title'))

/** 打开额度弹窗：只选了一个就填它现在的额度，选了多个从缺省开始 */
function openRateLimit(targets: ApiCredentialRow[]) {
  const first = targets[0]!
  rateLimit.ids = targets.map(r => r.id)
  rateLimit.mode = targets.length === 1
    ? first.rateLimitMode
    : 'Default'
  rateLimit.permits = targets.length === 1
    ? first.rateLimitPermits ?? null
    : null
  rateLimit.periodSeconds = targets.length === 1
    ? first.rateLimitPeriodSeconds ?? 60
    : 60
  rateLimitErrors.clear()
  rateLimitOpen.value = true
}

/** 提交额度弹窗，把同一份额度设给选中的全部凭证 */
async function onSubmitRateLimit() {
  // 没填对的报在字段下方，不发请求
  if (!rateLimitErrors.check())
    return

  saving.value = true
  try {
    const failure = firstFailure(await setRateLimit(rateLimit.ids, rateLimit.mode, rateLimit.permits, rateLimit.periodSeconds))
    // 有被拒的报第一个原因，其余已经设好，弹窗照常关闭
    if (failure) {
      toast.warning(failure)
    }
    else {
      toast.success(t('identity.api_credentials.msg_saved'))
    }

    rateLimitOpen.value = false
    reload()
  }
  catch (e) {
    toast.danger((e as Error).message || t('common.messages.save_failed'))
  }
  finally {
    saving.value = false
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <XEditModal
      v-model:show="rateLimitOpen"
      :title="rateLimitTitle"
      :loading="saving"
      :form-id="rateLimitFormId"
    >
      <XhFormRoot :id="rateLimitFormId" class="xh-edit-form-grid" data-testid="api-credential-rate-limit-form" @submit.prevent="onSubmitRateLimit">
        <XhFieldRoot required>
          <XFieldLabel :help="t('identity.api_credentials.help_mode')">
            {{ t('identity.api_credentials.field_mode') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="rateLimit.mode" name="mode" :options="modeOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <template v-if="rateLimit.mode === 'Custom'">
          <XhFieldRoot :invalid="rateLimitErrors.invalid('permits')" required>
            <XFieldLabel :help="t('identity.api_credentials.help_permits')">
              {{ t('identity.api_credentials.field_permits') }}
            </XFieldLabel>
            <XhFieldControl>
              <XNumberInput v-model:value="rateLimit.permits" name="permits" :min="1" :max="MAX_PERMITS" />
            </XhFieldControl>
            <XhFieldErrorText>{{ rateLimitErrors.error('permits') }}</XhFieldErrorText>
          </XhFieldRoot>
          <XhFieldRoot :invalid="rateLimitErrors.invalid('periodSeconds')" required>
            <XFieldLabel :help="t('identity.api_credentials.help_period')">
              {{ t('identity.api_credentials.field_period') }}
            </XFieldLabel>
            <XhFieldControl>
              <XNumberInput v-model:value="rateLimit.periodSeconds" name="periodSeconds" :min="1" :max="MAX_PERIOD_SECONDS" />
            </XhFieldControl>
            <XhFieldErrorText>{{ rateLimitErrors.error('periodSeconds') }}</XhFieldErrorText>
          </XhFieldRoot>
        </template>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>

<style scoped>
/* 列 render 的 h() 节点不带页面 scope：样式写 :deep() */
:deep(.ac-owner) {
  display: flex;
  flex-direction: column;
  line-height: 1.35;
}

:deep(.ac-owner__name) {
  font-weight: var(--xh-font-weight-medium);
}

:deep(.ac-owner__login) {
  font-size: var(--xh-text-secondary-size);
  color: var(--xh-fg-muted);
}
</style>
