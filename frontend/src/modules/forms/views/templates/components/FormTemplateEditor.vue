<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { FormTemplateDetail } from './form-template-model'
import type { ResponseOf } from '~/contracts'
import type { FormDesignerEventMap, XhFormDesigner } from '~/designers/form-designer'
import { XhDialogContent, XhDialogRoot, XhDialogTitle } from '@xihan-ui/vue'
import { computed, getCurrentInstance, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { dialog, toast } from '~/composables'
import { formTemplates } from '~/contracts'
import { DesignerMenubarTitle, DesignerStatusText } from '~/designers'
import { parseFormDocument } from '~/designers/form'
import { ensureFormDesigner } from '~/designers/form-designer'
import { createFormOptionLoader, loadRowOptions } from '~/designers/form-options'
import { useDesignerSettings } from '~/designers/settings'
import { useAccessStore } from '~/stores'
import { createFormHostExtension } from './form-host-extension'
import { toFormTemplateForm, toFormTemplateUpdateInput } from './form-template-model'

/**
 * 表单模板全屏编辑器：XiHan 表单设计器（<xh-form-designer>）编辑草稿，存好后再发布成流程可选的版本
 *
 * 保存走设计器内置的 save 命令（「文件」菜单与 Ctrl / ⌘ + S），发布经宿主扩展挂进「文件」菜单与工具栏（见 form-host-extension.ts）
 * 回列表用设计器自带的关闭钮；模板名称与编码放在菜单栏正中，已发布的版本与保存状态放在状态栏右端。名称、分类等在列表页的编辑弹窗里改
 */
defineOptions({ name: 'FormTemplateEditor' })

const props = defineProps<{
  detail: FormTemplateDetail | null
  show: boolean
}>()

const emit = defineEmits<{
  'saved': [detail: FormTemplateDetail]
  'update:show': [value: boolean]
}>()

const { t, locale } = useI18n()
const accessStore = useAccessStore()

ensureFormDesigner()

const designerRef = ref<XhFormDesigner | null>(null)
/** 编辑中的模板：保存、发布后换成后端返回的那份（新的并发戳） */
const current = shallowRef<FormTemplateDetail | null>(null)
const dirty = ref(false)
const saving = ref(false)
const publishing = ref(false)
const canUpdate = computed(() => accessStore.hasCode('forms.form-templates.update'))

/** 设计器设置（含面板布局与新手引导走过与否）随用户存进用户设置，与表单模板页的列设置同一条记录 */
const designerSettings = useDesignerSettings('forms.templates')
const { ready: settingsReady } = designerSettings

/** 字段能用的选项来源；还没取回时为 null */
const optionSources = shallowRef<ResponseOf<'form-templates.list-option-sources'>['items'] | null>(null)

const hostExtension = createFormHostExtension({
  appContext: getCurrentInstance()?.appContext ?? null,
  t: key => t(key),
  canPublish: () => canUpdate.value && !saving.value && !publishing.value && current.value !== null,
  publish: () => void publish(),
  optionSources: () => optionSources.value,
})

/** 预览里从来源取选项，与填表时同一条路 */
const loadOptions = createFormOptionLoader(
  () => designerRef.value?.schema,
  error => toast.danger((error as Error).message || t('forms.templates.options_failed')),
)

// 每次打开取一遍来源（期间可能新建、停用了字典），换语言后名称也要跟着换
watch([
  () => props.show,
  locale,
], ([show]) => {
  if (show)
    void loadOptionSources()
}, { immediate: true })

/** 取能用的选项来源；取不到只提示，模板照样能编辑，重新打开再取 */
async function loadOptionSources(): Promise<void> {
  try {
    optionSources.value = (await formTemplates.listOptionSources({})).items
  }
  catch (error) {
    toast.danger((error as Error).message || t('forms.templates.option_sources_failed'))
  }
}

// 打开或换了模板：从这份详情重新开始；设计器已经挂着就直接载入
watch(() => [props.show, props.detail] as const, ([show, detail]) => {
  if (show) {
    current.value = detail
    dirty.value = false
    if (designerRef.value)
      load(designerRef.value)
  }
}, { immediate: true })

/** 设计器等用户设置取回后才挂上；挂上时装扩展、设置与草稿 */
watch(designerRef, (designer) => {
  if (!designer)
    return
  designer.extensions = [hostExtension]
  designer.loadOptions = loadOptions
  designerSettings.attach(designer)
  load(designer)
}, { flush: 'post' })

// 编辑会话的状态变了设计器不知道：让它重算宿主命令的可用与随语言变的文字
watch([
  saving,
  publishing,
  current,
  canUpdate,
  locale,
], () => designerRef.value?.requestUpdate())

/** 把草稿解析后交给设计器；解析不了只提示，设计器里保持原样 */
function load(designer: XhFormDesigner): void {
  if (!current.value)
    return
  try {
    designer.schema = parseFormDocument(current.value.draftSchema)
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('forms.templates.err_parse'))
  }
}

/** 设计器报出有没有未保存的修改 */
function onDirtyChange(event: Event): void {
  dirty.value = (event as FormDesignerEventMap['dirty-change']).detail.dirty
}

/**
 * 存草稿：错误级的模板问题拦下保存，警告不拦；问题明细在设计器的问题列表里
 * @returns 存好了没有
 */
async function save(): Promise<boolean> {
  const designer = designerRef.value
  const detail = current.value
  // 正在保存，或设计器、模板还没就绪
  if (saving.value || !designer || !detail)
    return false
  const errors = designer.validate().filter(issue => issue.severity === 'error')
  if (errors.length > 0) {
    toast.warning(t('forms.templates.save_blocked', { count: errors.length }))
    return false
  }
  const draft = JSON.stringify(designer.schema)
  saving.value = true
  try {
    const saved = await formTemplates.update(toFormTemplateUpdateInput(detail, toFormTemplateForm(detail), draft))
    // 换成后端返回的那份，下次保存与发布才带着新的并发戳
    current.value = saved
    // 存进去的就是眼前这份才让设计器记为已保存、删掉本机草稿；请求途中又改过的照旧算未保存，草稿也留着
    if (JSON.stringify(designer.schema) === draft)
      designer.markSaved()
    toast.success(t('forms.templates.save_success'))
    emit('saved', saved)
    return true
  }
  catch (error) {
    toast.danger((error as Error).message || t('forms.templates.save_failed'))
    return false
  }
  finally {
    saving.value = false
  }
}

/** 有未保存的修改先存，再确认发布当前草稿；发布出的版本不再改动 */
async function publish(): Promise<void> {
  // 正在发布不重复点；有改动先存，没存成就停在这里
  if (publishing.value || (dirty.value && !(await save())))
    return
  const detail = current.value
  if (!detail)
    return
  const confirmed = await dialog.confirm({
    badge: 'info',
    title: t('forms.templates.publish_title'),
    content: t('forms.templates.publish_confirm', { name: detail.templateName, version: detail.publishedVersion + 1 }),
    okText: t('forms.templates.action_publish'),
    cancelText: t('common.actions.cancel'),
  })
  if (!confirmed)
    return
  publishing.value = true
  try {
    // 带着并发戳发布：期间被别人改过的由后端拒绝
    const published = await formTemplates.publish({ id: detail.id, concurrencyStamp: detail.concurrencyStamp })
    current.value = published
    toast.success(t('forms.templates.publish_success', { version: published.publishedVersion }))
    emit('saved', published)
  }
  catch (error) {
    toast.danger((error as Error).message || t('forms.templates.publish_failed'))
  }
  finally {
    publishing.value = false
  }
}

/** 返回是否允许丢弃未保存的修改，供关闭与路由离开守卫复用 */
function confirmDiscard(): Promise<boolean> {
  // 没打开或没有改动，不用问直接放行
  if (!props.show || !dirty.value)
    return Promise.resolve(true)
  return dialog.confirm({
    badge: 'warning',
    title: t('forms.templates.unsaved_title'),
    content: t('forms.templates.unsaved_content'),
    okText: t('forms.templates.discard'),
    cancelText: t('common.actions.cancel'),
  })
}

/** 弹窗开关的请求：打开直接放行，关闭要先确认丢弃未保存的修改 */
async function requestVisible(value: boolean): Promise<void> {
  if (value || await confirmDiscard())
    emit('update:show', value)
}

/** 设计器自带的关闭钮，与 Esc 同一条路；保存、发布进行中不理 */
function handleClose(): void {
  if (saving.value || publishing.value)
    return
  void requestVisible(false)
}

/** 浏览器刷新、关闭时用原生的未保存提示 */
function preventUnload(event: BeforeUnloadEvent): void {
  if (!props.show || !dirty.value)
    return
  event.preventDefault()
  event.returnValue = ''
}

onMounted(() => window.addEventListener('beforeunload', preventUnload))
onBeforeUnmount(() => window.removeEventListener('beforeunload', preventUnload))

const versionText = computed(() => current.value && current.value.publishedVersion > 0
  ? t('forms.templates.version_label', { version: current.value.publishedVersion })
  : t('forms.templates.unpublished'))

defineExpose({ confirmDiscard })
</script>

<template>
  <XhDialogRoot
    :open="show"
    :close-on-interact-outside="false"
    :close-on-escape="!saving && !publishing"
    @update:open="requestVisible"
  >
    <XhDialogContent class="form-template-editor-modal">
      <!-- 标题只给读屏作弹窗的名字；看得见的标题在设计器菜单栏正中 -->
      <XhDialogTitle class="sr-only">
        {{ t('forms.templates.design_title') }}
      </XhDialogTitle>
      <xh-form-designer
        v-if="settingsReady && current"
        ref="designerRef"
        :closable="true"
        class="form-template-editor-modal__designer"
        :draft-key="current.id"
        :readonly="!canUpdate"
        @dirty-change="onDirtyChange"
        @settings-change="designerSettings.onSettingsChange"
        @value-change="loadRowOptions"
        @save="save"
        @close="handleClose"
      >
        <DesignerMenubarTitle :name="current.templateName" :code="current.templateCode" />
        <DesignerStatusText :text="versionText" :title="t('forms.templates.published_version')" />
        <DesignerStatusText
          :text="dirty ? t('forms.templates.unsaved') : t('forms.templates.saved')"
          :tone="dirty ? 'warning' : undefined"
        />
      </xh-form-designer>
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style>
.form-template-editor-modal {
  /* 皮肤的宽度上限读这个公开槽，缺省 32rem 会把满屏弹窗夹成 512px */
  --xh-dialog-max-w: 100vw;

  display: flex;
  width: 100vw;
  height: 100vh;
  max-height: 100vh;
  flex-direction: column;
  margin: 0;
  overflow: hidden;
  border-radius: 0;
}

/* 满屏编辑器贴满视口：定位层缺省留一圈视口间距，它不收作者属性，只能从面板反查 */
[data-scope='dialog'][data-part='positioner']:has(> .form-template-editor-modal) {
  --xh-dialog-positioner-p: var(--xh-space-0);
}

/* 高度全给设计器 */
.form-template-editor-modal > .form-template-editor-modal__designer {
  flex: 1 1 0;
  min-height: 0;
}
</style>
