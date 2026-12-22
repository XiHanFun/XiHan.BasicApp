<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { FormNodeAccess, FormSettings } from './form-settings'
import type { XDataTableColumn } from '~/components'
import type { FormFieldAccess, ResponseOf } from '~/contracts'
import type { WorkflowJsonDefinition } from '~/designers/flow'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot, XhFieldControl, XhFieldLabel, XhFieldRoot } from '@xihan-ui/vue'
import { computed, h, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, XCombobox, XDataTable, XEditModal, XFieldLabel, XHelpTip, XSelect } from '~/components'
import { toast } from '~/composables'
import { workflowDefinitions } from '~/contracts'
import { loadOrganizationDirectory } from '../../../components/workflow-directory'
import WorkflowUserPicker from '../../../components/WorkflowUserPicker.vue'
import { accessOf, keepFields, readFormSettings, withAccess } from './form-settings'

/**
 * 流程定义的表单设置弹窗：绑定哪张表单模板、谁能发起，以及开始节点与各人工任务对每个字段可写、只读还是隐藏
 *
 * 由设计器菜单栏打开，读写设计器此刻的定义文档（见 form-settings.ts），应用后整份换进设计器、能撤销
 * 绑定总取模板最新的已发布版本：字段权限表按这一版的字段列，存进文档的也是这一版
 * 绑定、字段与可发起范围由后端在保存与发布时复核
 */
defineOptions({ name: 'FormSettingsModal' })

const props = defineProps<{
  show: boolean
  /** 打开时设计器里的定义文档 */
  definition: WorkflowJsonDefinition | null
}>()

const emit = defineEmits<{
  'apply': [settings: FormSettings]
  'update:show': [value: boolean]
}>()

type TemplateSummary = ResponseOf<'workflow-definitions.list-form-templates'>['items'][number]
type FieldRow = TemplateSummary['fields'][number]
type DirectoryOption = Awaited<ReturnType<typeof loadOrganizationDirectory>>['roles'][number]

const { t } = useI18n()
const loading = ref(false)
const enabled = ref(true)
const templates = shallowRef<TemplateSummary[]>([])
const roleOptions = shallowRef<DirectoryOption[]>([])
const departmentOptions = shallowRef<DirectoryOption[]>([])
const directoryFailed = ref(false)
const settings = ref<FormSettings>({
  binding: null,
  starters: { roles: [], departments: [], users: [] },
  nodes: [],
})
/** 打开时绑定的版本：与模板最新版不同时提示应用后会换成最新版 */
const boundVersion = ref(0)

/** 绑定的模板；列表里取不到为 undefined */
const selected = computed(() => templates.value.find(item => item.code === settings.value.binding?.template))
/** 绑定的模板已停用、删除或没有已发布的版本：列表里取不到 */
const missing = computed(() => settings.value.binding !== null && !loading.value && !selected.value)

const accessOptions = computed<{ label: string, value: FormFieldAccess }[]>(() => [
  {
    label: t('workflow.designer.form.access_write'),
    value: 'Write',
  },
  {
    label: t('workflow.designer.form.access_read'),
    value: 'Read',
  },
  {
    label: t('workflow.designer.form.access_hidden'),
    value: 'Hidden',
  },
])

/** 模板下拉：绑定的模板取不到时补一项占位，让人看得出原来绑的是谁 */
const templateOptions = computed(() => {
  const options = templates.value.map(item => ({
    label: `${item.name}（${item.code}）`,
    value: item.code,
  }))
  const binding = settings.value.binding
  return binding && !selected.value
    ? [
        {
          label: t('workflow.designer.form.template_missing_option', { code: binding.template }),
          value: binding.template,
        },
        ...options,
      ]
    : options
})

watch(() => props.show, (show) => {
  if (show)
    void open()
})

/** 读出此刻的表单设置，再取可选的模板与角色、部门 */
async function open(): Promise<void> {
  // 每次打开都从定义重读，上次没应用的修改不留
  settings.value = props.definition
    ? readFormSettings(props.definition)
    : {
        binding: null,
        starters: { roles: [], departments: [], users: [] },
        nodes: [],
      }
  // 记下原来绑的版本，供提示应用后会换版本
  boundVersion.value = settings.value.binding?.version ?? 0
  loading.value = true
  directoryFailed.value = false
  try {
    // 两边一起取；组织清单取不到只影响可发起范围的下拉，不连累模板
    const [list] = await Promise.all([
      workflowDefinitions.listFormTemplates({}),
      loadOrganizationDirectory()
        .then((directory) => {
          roleOptions.value = directory.roles
          departmentOptions.value = directory.departments
        })
        .catch(() => { directoryFailed.value = true }),
    ])
    enabled.value = list.enabled
    templates.value = list.items
  }
  catch (error) {
    toast.danger((error as Error).message || t('workflow.designer.form.load_failed'))
  }
  finally {
    loading.value = false
  }
}

/** 换模板：取它最新的已发布版本，去掉新模板里没有的字段权限；清空即不绑定 */
function selectTemplate(value: string | number | (string | number)[] | null): void {
  const code = typeof value === 'string'
    ? value
    : null
  const template = templates.value.find(item => item.code === code)
  // 清空，或选的是取不到的占位项：不绑定
  if (!code || !template) {
    settings.value = { ...settings.value, binding: null }
    return
  }
  settings.value = {
    ...settings.value,
    binding: { template: template.code, version: template.version },
    nodes: keepFields(settings.value.nodes, new Set(template.fields.map(field => field.key))),
  }
}

/** 改某个节点对一个字段的权限 */
function setAccess(node: FormNodeAccess, key: string, value: string | number | (string | number)[] | null): void {
  // 下拉清空交回的空值不算一种权限
  if (value !== 'Write' && value !== 'Read' && value !== 'Hidden')
    return
  settings.value = {
    ...settings.value,
    nodes: settings.value.nodes.map(item => item.id === node.id
      ? withAccess(item, key, value)
      : item),
  }
}

/** 改可发起范围里的角色、部门或用户，三项都空即所有人 */
function setStarters(key: 'roles' | 'departments' | 'users', value: string | number | (string | number)[] | null): void {
  const values = Array.isArray(value)
    ? value.map(String)
    : value === null || value === ''
      ? []
      : [
          String(value),
        ]
  settings.value = {
    ...settings.value,
    starters: { ...settings.value.starters, [key]: values },
  }
}

const columns = computed<XDataTableColumn<FieldRow>[]>(() => [
  {
    key: 'label',
    title: t('workflow.designer.form.field'),
    minWidth: 160,
    fixed: 'left',
    render: row => h('div', { class: 'flex flex-col' }, [
      h('span', row.label || row.key),
      h('span', { class: 'text-xs text-muted-foreground' }, row.key),
    ]),
  },
  ...settings.value.nodes.map(node => ({
    key: `node:${node.id}`,
    title: node.name,
    minWidth: 120,
    render: (row: FieldRow) => h(XSelect, {
      'size': 'sm',
      'value': accessOf(node, row.key),
      'options': accessOptions.value,
      'aria-label': t('workflow.designer.form.access_label', { node: node.name, field: row.label || row.key }),
      'onUpdate:value': (value: string | number | (string | number)[] | null) => setAccess(node, row.key, value),
    }),
  })),
])

/** 交给设计器整份换进去；表单模块关掉时不能新绑，已有的绑定可以去掉 */
function apply(): void {
  emit('apply', settings.value)
}
</script>

<template>
  <XEditModal
    :show="show"
    :title="t('workflow.designer.form.title')"
    :width="960"
    :loading="loading"
    :save-text="t('workflow.designer.form.apply')"
    @update:show="emit('update:show', $event)"
    @save="apply"
  >
    <div class="flex flex-col gap-4">
      <XhAlertRoot v-if="!enabled" tone="warning" variant="subtle">
        <XhAlertIndicator>
          <Icon icon="lucide:triangle-alert" width="16" />
        </XhAlertIndicator>
        <XhAlertContent>
          <XhAlertDescription>{{ t('workflow.designer.form.disabled') }}</XhAlertDescription>
        </XhAlertContent>
      </XhAlertRoot>

      <XhFieldRoot>
        <XFieldLabel :help="t('workflow.designer.form.template_help')">
          {{ t('workflow.designer.form.template') }}
        </XFieldLabel>
        <XhFieldControl>
          <XSelect
            clearable
            :value="settings.binding?.template ?? null"
            :options="templateOptions"
            :disabled="!enabled && !settings.binding"
            :loading="loading"
            :invalid="missing"
            :placeholder="t('workflow.designer.form.template_placeholder')"
            @update:value="selectTemplate"
          />
        </XhFieldControl>
      </XhFieldRoot>
      <XhAlertRoot v-if="missing" tone="danger" variant="subtle">
        <XhAlertIndicator>
          <Icon icon="lucide:circle-alert" width="16" />
        </XhAlertIndicator>
        <XhAlertContent>
          <XhAlertDescription>{{ t('workflow.designer.form.template_missing', { code: settings.binding?.template }) }}</XhAlertDescription>
        </XhAlertContent>
      </XhAlertRoot>
      <p v-else-if="selected" class="m-0 text-sm text-muted-foreground">
        {{ boundVersion > 0 && boundVersion !== selected.version
          ? t('workflow.designer.form.version_upgrade', { from: boundVersion, to: selected.version })
          : t('workflow.designer.form.version_bound', { version: selected.version }) }}
      </p>

      <template v-if="settings.binding">
        <div class="grid grid-cols-1 gap-3 md:grid-cols-3">
          <XhFieldRoot>
            <XFieldLabel :help="t('workflow.designer.form.starters_help')">
              {{ t('workflow.designer.form.starter_roles') }}
            </XFieldLabel>
            <XhFieldControl>
              <XCombobox
                multiple
                clearable
                :value="settings.starters.roles"
                :options="roleOptions"
                :empty="directoryFailed ? t('workflow.designer.rule.directory_failed') : undefined"
                :placeholder="t('workflow.designer.form.starters_everyone')"
                @update:value="(value: string | number | (string | number)[] | null) => setStarters('roles', value)"
              />
            </XhFieldControl>
          </XhFieldRoot>
          <XhFieldRoot>
            <XhFieldLabel>{{ t('workflow.designer.form.starter_departments') }}</XhFieldLabel>
            <XhFieldControl>
              <XCombobox
                multiple
                clearable
                :value="settings.starters.departments"
                :options="departmentOptions"
                :empty="directoryFailed ? t('workflow.designer.rule.directory_failed') : undefined"
                :placeholder="t('workflow.designer.form.starters_everyone')"
                @update:value="(value: string | number | (string | number)[] | null) => setStarters('departments', value)"
              />
            </XhFieldControl>
          </XhFieldRoot>
          <XhFieldRoot>
            <XhFieldLabel>{{ t('workflow.designer.form.starter_users') }}</XhFieldLabel>
            <XhFieldControl>
              <WorkflowUserPicker
                multiple
                :value="settings.starters.users"
                :placeholder="t('workflow.designer.form.starters_everyone')"
                @update:value="(value: string | string[] | null) => setStarters('users', value)"
              />
            </XhFieldControl>
          </XhFieldRoot>
        </div>

        <section class="flex flex-col gap-2" :aria-label="t('workflow.designer.form.fields')">
          <div class="flex items-center gap-1 text-sm font-medium">
            {{ t('workflow.designer.form.fields') }}
            <XHelpTip :content="t('workflow.designer.form.fields_help')" />
          </div>
          <XDataTable
            :columns="columns"
            :data="selected?.fields ?? []"
            row-key="key"
            size="sm"
            max-height="24rem"
            :empty-text="t('workflow.designer.form.fields_empty')"
          />
        </section>
      </template>
    </div>
  </XEditModal>
</template>
