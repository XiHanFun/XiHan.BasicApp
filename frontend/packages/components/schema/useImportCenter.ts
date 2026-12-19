/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Ref } from 'vue'
import type { ListFieldSchema, SchemaImportCenter } from './types'
import type { ImportCenterColumn, ImportCenterTask, ImportValueType } from '~/types'
import { ref } from 'vue'
import { useAppContext } from '~/stores'
import { getDisplayTimeZone } from '~/utils'

/** 查进度的间隔 */
export const IMPORT_POLL_INTERVAL_MS = 1_000

/** 字段的取值形状：页面声明的优先，否则按 dataType 推断 */
function valueTypeOf(field: ListFieldSchema, declared?: Readonly<Record<string, ImportValueType>>): ImportValueType {
  const given = declared?.[field.key]
  if (given)
    return given
  switch (field.dataType) {
    case 'number':
    case 'money':
    case 'percent':
      return 'Number'
    case 'boolean':
      return 'Boolean'
    case 'date':
      return 'Date'
    case 'datetime':
      return 'DateTime'
    case 'json':
      return 'Json'
    default:
      return 'Text'
  }
}

/** 导入字段换成服务端导入的列（选项的值一律按文本交，后端再按取值形状换算） */
export function toImportColumns(fields: ListFieldSchema[], declared?: Readonly<Record<string, ImportValueType>>): ImportCenterColumn[] {
  return fields.map(field => ({
    key: field.key,
    title: field.title,
    type: valueTypeOf(field, declared),
    required: !!field.required,
    ...(field.options?.length
      ? {
          options: field.options.map(option => ({
            label: option.label,
            value: String(option.value),
          })),
        }
      : {}),
  }))
}

export interface UseImportCenterOptions {
  center: () => SchemaImportCenter
  /** 导入字段（已按权限过滤、字典选项已注入） */
  fields: () => ListFieldSchema[]
  pageCode: () => string
}

export interface UseImportCenter {
  /** 阶段：idle 待选文件 / ready 已选文件（整个任务失败后也回到这里） / importing 上传与执行中 / done 导入完成 */
  phase: Ref<'done' | 'idle' | 'importing' | 'ready'>
  /** 选中的源文件 */
  file: Ref<File | null>
  /** 任务的最新状态 */
  task: Ref<ImportCenterTask | null>
  /** 上传或提交被拒的原因 */
  error: Ref<string>
  select: (file: File) => void
  run: () => Promise<ImportCenterTask | null>
  downloadResult: () => Promise<void>
  reset: () => void
}

/**
 * 服务端导入：上传源文件、提交 import-tasks.submit，按间隔查进度直到结束
 * 日期按当前的显示时区换算；关掉对话框（reset）即不再查进度，任务照常在后台执行
 */
export function useImportCenter(options: UseImportCenterOptions): UseImportCenter {
  const api = useAppContext().apis.importTaskApi
  const phase = ref<'done' | 'idle' | 'importing' | 'ready'>('idle')
  const file = ref<File | null>(null)
  const task = ref<ImportCenterTask | null>(null)
  const error = ref('')
  let generation = 0

  /** 回到待选文件；序号加一，在途的那一轮据此停下 */
  function reset(): void {
    generation += 1
    phase.value = 'idle'
    file.value = null
    task.value = null
    error.value = ''
  }

  /** 记下选中的文件，等用户点开始导入 */
  function select(chosen: File): void {
    reset()
    file.value = chosen
    phase.value = 'ready'
  }

  /**
   * 上传源文件、提交任务，再隔一段时间查一次进度到结束；中途被重置或请求失败返回 null
   * 每次等到结果都先核对序号：对话框可能已经关掉又重开、选了别的文件，这一轮的状态不能再写进去
   */
  async function run(): Promise<ImportCenterTask | null> {
    const source = file.value
    if (!source)
      return null
    // 领一个新序号：之后重置或重跑，这一轮就不再查下去
    const current = ++generation
    phase.value = 'importing'
    error.value = ''
    try {
      const center = options.center()
      const fileId = await api.upload(source)
      let latest = await api.submit({
        businessType: center.businessType,
        pageCode: options.pageCode(),
        fileId,
        columns: toImportColumns(options.fields(), center.valueTypes),
        timeZone: getDisplayTimeZone(),
        ...(center.parameters
          ? {
              parameters: center.parameters(),
            }
          : {}),
      })
      // 上传、提交途中关掉了对话框：任务已经交给后台，这里不再跟
      if (current !== generation)
        return null
      task.value = latest
      // 还没结束就接着查；对话框关掉后不再查，任务照常在后台跑
      while (latest.status === 'Pending' || latest.status === 'Processing') {
        await new Promise(resolve => setTimeout(resolve, IMPORT_POLL_INTERVAL_MS))
        if (current !== generation)
          return null
        latest = await api.get(latest.id)
        if (current !== generation)
          return null
        task.value = latest
      }
      // 整个任务失败（文件读不了、缺列、中断）回到已选文件，原因留在任务上，可另选文件重来
      phase.value = latest.status === 'Success'
        ? 'done'
        : 'ready'
      return latest
    }
    catch (failure) {
      if (current !== generation)
        return null
      error.value = failure instanceof Error
        ? failure.message
        : String(failure)
      phase.value = 'ready'
      return null
    }
  }

  /** 下载任务的结果文件（失败行与原因）；没有就不动 */
  async function downloadResult(): Promise<void> {
    const id = task.value?.resultFileId
    if (id)
      await api.downloadResult(id)
  }

  return {
    phase,
    file,
    task,
    error,
    select,
    run,
    downloadResult,
    reset,
  }
}
