<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { PluginFormValue, PluginRow, PluginSchemaField } from '../schema-view'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import { XhEmptyStateDescription, XhEmptyStateRoot, XhEmptyStateTitle, XhFieldControl, XhFieldErrorText, XhFieldRoot, XhFormRoot, XhSwitch } from '@xihan-ui/vue'
import { computed, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, SchemaPage, XEditModal, XFieldLabel, XInput, XNumberInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { findPluginPage, invokePlugin, pluginPermission } from '../runtime'
import { columnDataType, formRequest, initialForm, pageRows, parseSchemaView, rowKeyOf, schemaFormProblems } from '../schema-view'

/**
 * 插件声明式页面：按插件页面描述里的列、表单字段与绑定的操作生成的列表页
 *
 * 由插件视图来源按菜单的组件路径解析出来；新建、编辑、删除各调插件的一个操作，按钮权限取那个操作的权限码
 * 插件的列表操作一次返回全部行，关键字搜索与分页在浏览器里做
 */
defineOptions({ name: 'PluginSchemaView' })

const props = defineProps<{
  /** 菜单节点的组件路径：`plugins/<短名>/<页>/index` */
  component: string
}>()

const { t } = useI18n()

const found = computed(() => findPluginPage(props.component))
const view = computed(() => found.value?.page.viewJson
  ? parseSchemaView(found.value.page.viewJson)
  : null)
const rowKey = computed(() => view.value
  ? rowKeyOf(view.value)
  : 'id')
const formFields = computed<readonly PluginSchemaField[]>(() => view.value?.form ?? [])

const schemaPageRef = ref<SchemaPageInstance | null>(null)

/** 重新取列表，保存与删除成功后调用 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 行的显示名：第一列的值，用在删除确认里 */
function rowName(row: PluginRow): string {
  const first = view.value?.columns[0]?.key
  return first
    ? String(row[first] ?? '')
    : String(row[rowKey.value] ?? '')
}

/** 把插件的页面描述换成 SchemaPage 的定义：插件没绑的操作不出按钮，找不到页面为 null、显示空状态 */
const schema = computed<PageSchema | null>(() => {
  const current = found.value
  const description = view.value
  if (!current || !description)
    return null
  const { plugin, page } = current
  const fields: ListFieldSchema[] = [
    {
      key: 'keyword',
      title: t('plugins.page.search'),
      dataType: 'string',
      visible: false,
      searchable: true,
      searchPlaceholder: t('plugins.page.keyword_placeholder'),
      order: 0,
    },
    ...description.columns.map((column, index): ListFieldSchema => ({
      key: column.key,
      title: t(column.titleKey),
      dataType: columnDataType(column.type),
      minWidth: 120,
      order: index + 1,
    })),
  ]
  return {
    pageCode: `plugins.${page.code}`,
    pageName: page.titleKey,
    rowKey: rowKey.value,
    fields,
    resource: {
      page: async params => pageRows((await invokePlugin<{ items?: PluginRow[] }>(plugin, description.list, {})).items ?? [], description, params),
      remove: description.delete
        ? async (id) => {
          await invokePlugin(plugin, description.delete!, { [rowKey.value]: id })
        }
        : undefined,
    },
    actions: [
      ...(description.create
        ? [
            {
              key: 'create',
              title: t('plugins.page.create'),
              scope: 'page' as const,
              tone: 'brand' as const,
              icon: 'lucide:plus',
              permission: pluginPermission(plugin, description.create),
            },
          ]
        : []),
      ...(description.update
        ? [
            {
              key: 'edit',
              title: t('common.actions.edit'),
              scope: 'row' as const,
              icon: 'lucide:pencil',
              permission: pluginPermission(plugin, description.update),
            },
          ]
        : []),
      ...(description.delete
        ? [
            {
              key: 'delete',
              title: t('common.actions.delete'),
              scope: 'row' as const,
              icon: 'lucide:trash-2',
              tone: 'danger' as const,
              confirm: true,
              confirmText: (row: PluginRow) => deleteConfirmText(t, rowName(row)),
              permission: pluginPermission(plugin, description.delete),
            },
          ]
        : []),
    ],
  }
})

// ── 新建与编辑弹窗 ──
const editorOpen = ref(false)
const editing = ref<PluginRow | null>(null)
const form = reactive<Record<string, PluginFormValue>>({})
const submitting = ref(false)
const editFormId = useId()
/** 前端自己查出的问题显示在字段下方；插件与后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => schemaFormProblems(t, formFields.value, form),
  root: editFormId,
})

/** 打开弹窗：给了行是编辑，没给是新建 */
function openEditor(row?: PluginRow) {
  editing.value = row ?? null
  // 表单始终是同一个对象，先清掉上一次的键再填初值
  for (const key of Object.keys(form))
    delete form[key]
  Object.assign(form, initialForm(formFields.value, row))
  fieldErrors.clear()
  editorOpen.value = true
}

/** 取给文本框的值，不是文本当空 */
function textOf(key: string): string {
  const value = form[key]
  return typeof value === 'string'
    ? value
    : ''
}

/** 取给数字框的值，不是数字当没填 */
function numberOf(key: string): number | null {
  const value = form[key]
  return typeof value === 'number'
    ? value
    : null
}

/** 保存：编辑调插件的修改操作，新建调它的新建操作，成功才关弹窗 */
async function submit() {
  const current = found.value
  const description = view.value
  // 页面已经取不到，或前端查出问题，就停在这里
  if (!current || !description || !fieldErrors.check())
    return
  submitting.value = true
  try {
    const row = editing.value
    // 修改要带上行键，插件据此认出改的是哪一行
    if (row && description.update)
      await invokePlugin(current.plugin, description.update, formRequest(formFields.value, form, { name: rowKey.value, value: row[rowKey.value] }))
    else if (description.create)
      await invokePlugin(current.plugin, description.create, formRequest(formFields.value, form))
    editorOpen.value = false
    toast.success(t('common.messages.save_success'))
    reload()
  }
  catch (error) {
    // 被拒时弹窗不关，填好的内容还在，改完可以再提交
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
  finally {
    submitting.value = false
  }
}

/** 删除一行，调插件的删除操作 */
async function removeRow(row: PluginRow) {
  try {
    await schema.value?.resource.remove?.(row[rowKey.value] as string)
    toast.success(t('common.messages.delete_success'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.delete_failed'))
  }
}

/** 分发新建、编辑与删除；删除 SchemaPage 已先确认过 */
function onAction(payload: SchemaActionPayload) {
  const row = payload.row as PluginRow | undefined
  switch (payload.key) {
    case 'create':
      openEditor()
      break
    case 'edit':
      if (row)
        openEditor(row)
      break
    case 'delete':
      if (row)
        void removeRow(row)
      break
  }
}

const modalTitle = computed(() => editing.value
  ? t('plugins.page.edit_title')
  : t('plugins.page.create_title'))
</script>

<template>
  <SchemaPage
    v-if="schema"
    ref="schemaPageRef"
    :schema="schema"
    @action="onAction"
  >
    <XEditModal
      v-model:show="editorOpen"
      :title="modalTitle"
      :loading="submitting"
      :form-id="editFormId"
    >
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" novalidate @submit="submit">
        <XhFieldRoot
          v-for="field in formFields"
          :key="field.key"
          :class="{ 'xh-span-2': field.type === 'textarea' }"
          :invalid="fieldErrors.invalid(field.key)"
          :required="field.required"
        >
          <XFieldLabel :help="field.helpKey ? t(field.helpKey) : null">
            {{ t(field.labelKey) }}
          </XFieldLabel>
          <XhFieldControl>
            <XhSwitch
              v-if="field.type === 'switch'"
              :checked="form[field.key] === true"
              :name="field.key"
              @update:checked="(value: boolean) => (form[field.key] = value)"
            />
            <XNumberInput
              v-else-if="field.type === 'number'"
              :value="numberOf(field.key)"
              :name="field.key"
              @update:value="(value: number | null) => (form[field.key] = value)"
            />
            <XInput
              v-else
              :value="textOf(field.key)"
              :name="field.key"
              :type="field.type === 'textarea' ? 'textarea' : 'text'"
              :rows="field.type === 'textarea' ? 4 : undefined"
              clearable
              autocomplete="off"
              @update:value="(value: string) => (form[field.key] = value)"
            />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error(field.key) }}</XhFieldErrorText>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
  <XhEmptyStateRoot v-else>
    <XhEmptyStateTitle>{{ t('plugins.page.unavailable') }}</XhEmptyStateTitle>
    <XhEmptyStateDescription>{{ t('plugins.page.unavailable_hint') }}</XhEmptyStateDescription>
  </XhEmptyStateRoot>
</template>
