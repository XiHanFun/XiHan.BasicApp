/**
 * SchemaPage 的服务端导入：导入字段换成导入列，上传、提交后按间隔查进度直到结束
 */
import type { ListFieldSchema } from '~/components/schema/types'
import type { ImportCenterTask } from '~/types'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { IMPORT_POLL_INTERVAL_MS, toImportColumns, useImportCenter } from '~/components/schema/useImportCenter'
import { registerAppContext } from '~/stores/app-context'
import { setDisplayTimeZone } from '~/utils'

const fields: ListFieldSchema[] = [
  {
    key: 'userName',
    title: '登录名',
    dataType: 'string',
    required: true,
  },
  { key: 'age', title: '年龄', dataType: 'number' },
  { key: 'birthday', title: '生日', dataType: 'date' },
  {
    key: 'enabled',
    title: '启用',
    dataType: 'boolean',
    options: [
      { label: '是', value: 1 },
      { label: '否', value: 0 },
    ],
  },
  { key: 'roleCodes', title: '角色', dataType: 'string' },
]

function task(status: ImportCenterTask['status'], progress: number, extra: Partial<ImportCenterTask> = {}): ImportCenterTask {
  return {
    id: 't-1',
    status,
    progress,
    totalCount: 2,
    successCount: 0,
    failCount: 0,
    resultFileId: null,
    rowErrors: [],
    errorMessage: null,
    ...extra,
  }
}

describe('toImportColumns', () => {
  it('取值形状按 dataType 推断、页面声明的优先；选项的值按文本交', () => {
    expect(toImportColumns(fields, { roleCodes: 'List' })).toEqual([
      {
        key: 'userName',
        title: '登录名',
        type: 'Text',
        required: true,
      },
      {
        key: 'age',
        title: '年龄',
        type: 'Number',
        required: false,
      },
      {
        key: 'birthday',
        title: '生日',
        type: 'Date',
        required: false,
      },
      {
        key: 'enabled',
        title: '启用',
        type: 'Boolean',
        required: false,
        options: [
          { label: '是', value: '1' },
          { label: '否', value: '0' },
        ],
      },
      {
        key: 'roleCodes',
        title: '角色',
        type: 'List',
        required: false,
      },
    ])
  })
})

describe('useImportCenter', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    setDisplayTimeZone('Asia/Shanghai')
  })

  afterEach(() => {
    vi.useRealTimers()
    setDisplayTimeZone('')
  })

  function setup(get: () => Promise<ImportCenterTask>) {
    const api = {
      upload: vi.fn(async () => 'f-1'),
      submit: vi.fn(async () => task('Pending', 0)),
      get: vi.fn(get),
      downloadResult: vi.fn(async () => undefined),
    }
    registerAppContext({
      apis: { importTaskApi: api } as never,
    })
    const center = useImportCenter({
      center: () => ({
        businessType: 'users.import',
        parameters: () => ({ password: 'Init@2026' }),
        valueTypes: { roleCodes: 'List' },
      }),
      fields: () => fields,
      pageCode: () => 'identity.users',
    })
    return { api, center }
  }

  it('上传源文件、带上列与显示时区和其余字段提交，按间隔查到结束；有结果文件才下载', async () => {
    const states = [
      task('Processing', 50),
      task('Success', 100, {
        successCount: 1,
        failCount: 1,
        resultFileId: 'r-1',
        rowErrors: [
          { row: 2, field: '登录名', message: '必填项为空' },
        ],
      }),
    ]
    const { api, center } = setup(async () => states.shift()!)
    const source = new File(['x'], 'users.xlsx')
    center.select(source)
    expect(center.phase.value).toBe('ready')

    const running = center.run()
    await vi.advanceTimersByTimeAsync(IMPORT_POLL_INTERVAL_MS * 2)
    const done = await running
    expect(api.upload).toHaveBeenCalledWith(source)
    expect(api.submit).toHaveBeenCalledWith({
      businessType: 'users.import',
      pageCode: 'identity.users',
      fileId: 'f-1',
      columns: toImportColumns(fields, { roleCodes: 'List' }),
      timeZone: 'Asia/Shanghai',
      parameters: { password: 'Init@2026' },
    })
    expect(api.get).toHaveBeenCalledTimes(2)
    expect(done?.status).toBe('Success')
    expect(center.phase.value).toBe('done')

    await center.downloadResult()
    expect(api.downloadResult).toHaveBeenCalledWith('r-1')
  })

  it('上传或提交被拒：留在待导入，记下原因', async () => {
    const { api, center } = setup(async () => task('Success', 100))
    api.submit.mockRejectedValueOnce(new Error('不是可以导入的批量导入操作'))
    center.select(new File(['x'], 'users.csv'))
    expect(await center.run()).toBeNull()
    expect(center.phase.value).toBe('ready')
    expect(center.error.value).toBe('不是可以导入的批量导入操作')
  })

  it('整个任务失败（如缺必填列）：回到已选文件，原因留在任务上', async () => {
    const { center } = setup(async () => task('Failed', 0, { errorMessage: '缺少必填列：登录名' }))
    center.select(new File(['x'], 'users.csv'))
    const running = center.run()
    await vi.advanceTimersByTimeAsync(IMPORT_POLL_INTERVAL_MS)
    expect((await running)?.status).toBe('Failed')
    expect(center.phase.value).toBe('ready')
    expect(center.task.value?.errorMessage).toBe('缺少必填列：登录名')
  })

  it('关掉对话框（reset）即不再查进度', async () => {
    const { api, center } = setup(async () => task('Processing', 10))
    center.select(new File(['x'], 'users.csv'))
    const running = center.run()
    await vi.advanceTimersByTimeAsync(IMPORT_POLL_INTERVAL_MS)
    center.reset()
    await vi.advanceTimersByTimeAsync(IMPORT_POLL_INTERVAL_MS * 3)
    expect(await running).toBeNull()
    expect(api.get).toHaveBeenCalledTimes(1)
    expect(center.phase.value).toBe('idle')
  })
})
