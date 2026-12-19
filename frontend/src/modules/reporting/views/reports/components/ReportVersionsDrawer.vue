<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ReportVersion } from './models'
import type { XDataTableColumn } from '~/components'
import { XhDrawerBody, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerHeader, XhDrawerRoot, XhDrawerTitle } from '@xihan-ui/vue'
import { computed, h, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { renderRowActionMenu, renderTag, XDataTable } from '~/components'
import { toast } from '~/composables'
import { reports } from '~/contracts'
import { formatDate } from '~/utils'

/**
 * 报表版本记录抽屉：新的在前，标出最新发布的那个
 *
 * 由报表编辑器的菜单栏打开；任一版本可以恢复成草稿，恢复后再发布才生效
 */
defineOptions({ name: 'ReportVersionsDrawer' })

const props = defineProps<{
  reportId: null | string
  /** 能恢复：有修改权限且不是只读查看 */
  canRestore: boolean
  busy: boolean
}>()

const emit = defineEmits<{
  restore: [version: number]
}>()

const open = defineModel<boolean>('open', { required: true })
const { t } = useI18n()
const versions = shallowRef<ReportVersion[]>([])
const loading = ref(false)

// 每次打开都重取，期间可能又发布过
watch(open, (value) => {
  if (value)
    void load()
})

/** 取这张报表的全部版本，失败只提示 */
async function load(): Promise<void> {
  if (!props.reportId)
    return
  loading.value = true
  try {
    versions.value = [
      ...(await reports.listVersions({ id: props.reportId })).items,
    ]
  }
  catch (error) {
    toast.danger((error as Error).message || t('reporting.reports.versions_load_failed'))
  }
  finally {
    loading.value = false
  }
}

const columns = computed<XDataTableColumn<ReportVersion>[]>(() => [
  {
    key: 'version',
    title: t('reporting.reports.version'),
    width: 90,
    render: row => h('span', { class: 'report-version' }, [
      `v${row.version}`,
      row.isCurrent
        ? renderTag(t('reporting.reports.version_current'), 'success')
        : null,
    ]),
  },
  {
    key: 'note',
    title: t('reporting.reports.version_note'),
    minWidth: 200,
    render: row => row.note || '-',
  },
  {
    key: 'createdBy',
    title: t('reporting.reports.version_created_by'),
    width: 120,
    render: row => row.createdBy || '-',
  },
  {
    key: 'createdAt',
    title: t('reporting.reports.version_created_at'),
    minWidth: 160,
    render: row => formatDate(row.createdAt),
  },
  ...(props.canRestore
    ? [
        {
          key: 'actions',
          title: t('component.schema_page.actions_column'),
          width: 90,
          render: (row: ReportVersion) => renderRowActionMenu([
            {
              key: 'restore',
              title: t('reporting.reports.version_restore'),
              icon: 'lucide:history',
              disabled: props.busy,
            },
          ], t('component.schema_page.more'), () => emit('restore', row.version)),
        },
      ]
    : []),
])
</script>

<template>
  <XhDrawerRoot v-model:open="open" placement="right">
    <XhDrawerContent class="w-4xl">
      <XhDrawerHeader>
        <XhDrawerTitle>{{ t('reporting.reports.versions_title') }}</XhDrawerTitle>
      </XhDrawerHeader>
      <XhDrawerCloseTrigger />
      <XhDrawerBody class="xh-overlay-body">
        <XDataTable
          :columns="columns"
          :data="versions"
          row-key="id"
          :loading="loading"
          :empty-text="t('reporting.reports.versions_empty')"
        />
      </XhDrawerBody>
    </XhDrawerContent>
  </XhDrawerRoot>
</template>

<style scoped>
:deep(.report-version) {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-2);
}
</style>
