/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ReportDetail } from './models'
/**
 * 报表编辑会话 Composable
 * 职责：集中管理已有报表的设计草稿、未保存守卫、保存与发布的并发锁、加减数据集与恢复版本；
 * 名称、编码、分类等元数据在列表页的新增、编辑弹窗里改，这里只沿用详情里的那份
 */
import type ReportDesignerCanvas from './ReportDesignerCanvas.vue'
import type { ReportDocument } from '~/reporting'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { dialog, toast } from '~/composables'
import { reports } from '~/contracts'
import { createReportDocument, loadReportDatasets, parseReportJson, planAddDatasets, planRemoveDatasets } from '~/reporting'
import { toReportForm, toReportUpdateInput } from './report-form'

/** 编辑器父组件传入的响应式属性 */
interface ReportEditorProps {
  detail: ReportDetail | null
  globalMode: boolean
  /** 只读查看：租户看开放的全局报表 */
  readonly: boolean
  show: boolean
}

/** 编辑器向父组件发出的事件 */
interface ReportEditorEmit {
  (event: 'saved', detail: ReportDetail): void
  (event: 'update:show', value: boolean): void
}

/**
 * 创建一个报表编辑会话
 * @param props 编辑器详情、作用域和显示状态；必须直接传入 defineProps 返回的响应式对象
 * @param emit 保存完成与可见性变更事件发送器
 * @throws 必须在 Vue setup 生命周期内调用
 */
export function useReportEditor(props: Readonly<ReportEditorProps>, emit: ReportEditorEmit) {
  const { t } = useI18n()
  const canvasRef = shallowRef<InstanceType<typeof ReportDesignerCanvas> | null>(null)
  const draftReport = shallowRef<ReportDocument>(createReportDocument({ id: 'report', title: '', bodyType: 'Dashboard' }))
  const currentDetail = ref<ReportDetail | null>(null)
  const designerKey = ref(0)
  /** 设计器判定的未保存：随它的 dirty-change 更新，改了又撤销回原样即复位 */
  const dirty = ref(false)
  const designerReady = ref(false)
  const saveLoading = ref(false)
  const publishLoading = ref(false)
  const datasetsVisible = ref(false)
  const publishVisible = ref(false)
  const versionsVisible = ref(false)

  const busy = computed(() => saveLoading.value || publishLoading.value)
  const title = computed(() => t('reporting.reports.design_title', { code: currentDetail.value?.reportCode ?? '' }))
  /** 设计器本机草稿的键：报表 id，不同报表的草稿不串 */
  const draftKey = computed(() => currentDetail.value?.id || undefined)
  /** 此刻报表里的数据集编码：加减数据集的弹窗据此勾选 */
  const datasetCodes = computed(() => draftReport.value.datasets.map(dataset => dataset.id))

  // 打开即重新装载；关掉时把它上面的弹窗一并收起
  watch(() => props.show, (show) => {
    if (show) {
      void resetEditor()
    }
    else {
      datasetsVisible.value = false
      publishVisible.value = false
      versionsVisible.value = false
    }
  })

  onMounted(() => window.addEventListener('beforeunload', preventUnload))
  onBeforeUnmount(() => window.removeEventListener('beforeunload', preventUnload))

  /** 按详情装载草稿并重建设计器；草稿不是当前格式时明确报错并关掉，不换成空白覆盖 */
  async function resetEditor(): Promise<void> {
    designerReady.value = false
    try {
      const detail = props.detail
      if (!detail)
        throw new Error(t('reporting.reports.not_found'))
      load(detail)
      await nextTick()
    }
    catch (error) {
      toast.danger((error as Error).message || t('reporting.reports.invalid_json'))
      emit('update:show', false)
    }
  }

  /** 换上一份草稿并重建设计器；不是当前格式时抛错 */
  function load(detail: ReportDetail): void {
    currentDetail.value = detail
    draftReport.value = parseReportJson(detail.draftJson, detail.reportCode)
    // 换一个键让设计器整个重建，撤销记录不带到下一份草稿
    designerKey.value += 1
    dirty.value = false
  }

  /** 设计器装好后才收它的变化，装载过程中的不当作编辑 */
  function onDesignerReady(): void {
    designerReady.value = true
  }

  /** 接收设计变化，更新草稿；未保存与否以设计器的 dirty-change 为准 */
  function onDesignerChanged(report: ReportDocument): void {
    if (designerReady.value)
      draftReport.value = report
  }

  /** 设计器判定的未保存变了 */
  function onDesignerDirtyChange(value: boolean): void {
    dirty.value = value
  }

  /** 接收 Vue 组件模板 ref，并把宽泛的运行时实例收窄为设计器公开句柄 */
  function setCanvasRef(instance: unknown): void {
    canvasRef.value = instance as InstanceType<typeof ReportDesignerCanvas> | null
  }

  /** 眼前这份报表的 JSON：以设计器里的为准，设计器还没装好时取草稿 */
  function currentJson(): string {
    return JSON.stringify(canvasRef.value?.getJson() ?? draftReport.value)
  }

  /**
   * 保存草稿，元数据沿用详情里的那份
   * 并发戳拒绝覆盖并行编辑；有错误级问题、重复提交或接口失败时返回 null
   */
  async function save(): Promise<ReportDetail | null> {
    const detail = currentDetail.value
    if (busy.value || !detail || props.readonly)
      return null
    // 只有错误级的问题拦下保存，警告不拦
    const errors = canvasRef.value?.validate().filter(issue => issue.severity === 'error').length ?? 0
    if (errors > 0) {
      toast.warning(t('reporting.reports.save_blocked_issues', { count: errors }))
      return null
    }
    const draftJson = currentJson()
    saveLoading.value = true
    try {
      const saved = await reports.update(toReportUpdateInput(detail, toReportForm(detail), draftJson, { globalMode: props.globalMode }))
      // 存进去的就是眼前这份才让设计器记为已保存、删掉本机草稿；请求途中又改过的照旧算未保存，草稿也留着
      if (currentJson() === draftJson)
        canvasRef.value?.markSaved()
      currentDetail.value = saved
      emit('saved', saved)
      toast.success(t('reporting.reports.save_success'))
      return saved
    }
    catch (error) {
      toast.danger((error as Error).message || t('reporting.reports.save_failed'))
      return null
    }
    finally {
      saveLoading.value = false
    }
  }

  /**
   * 发布：有未保存的修改先存，再把草稿冻成新的版本
   * @param note 版本说明
   */
  async function publish(note: string): Promise<void> {
    if (busy.value)
      return
    // 后端发布的是存好的草稿：有未保存的修改先存，存不成就不发布
    const detail = dirty.value
      ? await save()
      : currentDetail.value
    if (!detail)
      return
    publishLoading.value = true
    try {
      const published = await reports.publish({ id: detail.id, concurrencyStamp: detail.concurrencyStamp, note: note.trim() || null })
      currentDetail.value = published
      publishVisible.value = false
      emit('saved', published)
      toast.success(t('reporting.reports.publish_success', { version: published.publishedVersion }))
    }
    catch (error) {
      toast.danger((error as Error).message || t('reporting.reports.publish_failed'))
    }
    finally {
      publishLoading.value = false
    }
  }

  /**
   * 把一个版本恢复成草稿：有未保存的修改先确认丢弃，恢复后重新装载设计器
   * @param version 版本号
   */
  async function restore(version: number): Promise<void> {
    const detail = currentDetail.value
    if (busy.value || !detail || !(await confirmDiscard()))
      return
    saveLoading.value = true
    try {
      const restored = await reports.restoreVersion({ id: detail.id, concurrencyStamp: detail.concurrencyStamp, version })
      versionsVisible.value = false
      // 接下来要换上另一份草稿，装好之前不收设计器的变化
      designerReady.value = false
      load(restored)
      emit('saved', restored)
      toast.success(t('reporting.reports.restore_success', { version }))
    }
    catch (error) {
      toast.danger((error as Error).message || t('reporting.reports.restore_failed'))
    }
    finally {
      saveLoading.value = false
    }
  }

  /**
   * 按勾选加减数据集，记为设计器里的一步撤销；还有卡片或视图在用的数据集不移出并提示
   * @param codes 勾选的数据集编码
   */
  async function applyDatasets(codes: readonly string[]): Promise<void> {
    const canvas = canvasRef.value
    if (!canvas)
      return
    try {
      const current = canvas.getJson()
      const present = new Set(current.datasets.map(dataset => dataset.id))
      const wanted = new Set(codes)
      const catalog = await loadReportDatasets()
      // 勾上而报表里还没有的是要加的，报表里有而没勾的是要减的
      const added = catalog.filter(info => wanted.has(info.code) && !present.has(info.code))
      const removal = planRemoveDatasets(current, [...present].filter(code => !wanted.has(code)))
      canvas.execute([
        ...removal.operations,
        ...planAddDatasets(current, added),
      ])
      datasetsVisible.value = false
      if (removal.inUse.length > 0) {
        toast.warning(t('reporting.reports.datasets_in_use', {
          codes: removal.inUse.join(', '),
        }))
      }
    }
    catch (error) {
      toast.danger((error as Error).message || t('reporting.reports.datasets_apply_failed'))
    }
  }

  /** 拦截关闭并在存在未保存变更时请求确认 */
  async function requestVisible(value: boolean): Promise<void> {
    if (value || await confirmDiscard())
      emit('update:show', value)
  }

  /** 返回是否允许丢弃当前未保存更改，供路由离开守卫复用 */
  function confirmDiscard(): Promise<boolean> {
    if (!dirty.value)
      return Promise.resolve(true)
    return dialog.confirm({
      badge: 'warning',
      title: t('reporting.reports.unsaved_title'),
      content: t('reporting.reports.unsaved_content'),
      okText: t('reporting.reports.discard'),
      cancelText: t('common.actions.cancel'),
    })
  }

  /** 浏览器刷新、关闭时使用原生未保存提示 */
  function preventUnload(event: BeforeUnloadEvent): void {
    // 编辑器没开，或没有未保存的修改，直接放行
    if (!props.show || !dirty.value)
      return
    event.preventDefault()
    event.returnValue = ''
  }

  return {
    applyDatasets,
    busy,
    canvasRef,
    confirmDiscard,
    currentDetail,
    datasetCodes,
    datasetsVisible,
    designerKey,
    designerReady,
    dirty,
    draftKey,
    draftReport,
    onDesignerChanged,
    onDesignerDirtyChange,
    onDesignerReady,
    publish,
    publishLoading,
    publishVisible,
    requestVisible,
    restore,
    save,
    saveLoading,
    setCanvasRef,
    title,
    versionsVisible,
  }
}
