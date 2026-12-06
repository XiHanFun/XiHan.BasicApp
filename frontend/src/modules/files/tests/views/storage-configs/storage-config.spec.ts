import type { StorageConfigForm, StorageConfigRow } from '@/modules/files/views/storage-configs/storage-config'
import { describe, expect, it } from 'vitest'
import { emptyStorageConfigForm, STORAGE_CONFIG_QUERY, storageConfigProblems, toCreateBody, toStorageConfigForm, toUpdateBody } from '@/modules/files/views/storage-configs/storage-config'
import { toPageRequest } from '~/contracts'
import { QueryOperator } from '~/types/contracts'

function t(key: string, values?: Record<string, unknown>) {
  return `${key}${values
    ? JSON.stringify(values)
    : ''}`
}

/** 只留报了问题的字段 */
function problemsOf(form: StorageConfigForm, hasSecret: boolean) {
  return Object.fromEntries(Object.entries(storageConfigProblems(t, form, hasSecret)).filter(([, message]) => message))
}

function remoteForm(patch: Partial<StorageConfigForm> = {}): StorageConfigForm {
  return {
    ...emptyStorageConfigForm(),
    code: 'oss-main',
    name: '阿里云',
    type: 'Oss',
    bucket: 'my-bucket',
    endpoint: 'https://oss-cn-hangzhou.aliyuncs.com',
    accessKeyId: 'AK',
    secretAccessKey: 'SK',
    ...patch,
  }
}

describe('存储配置的列表筛选', () => {
  it('类型与状态多选合成 in，是否缺省按 true / false 精确匹配，关键字单独下发', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: {
        keyword: ' oss ',
        type: ['S3', 'MinIO'],
        status: ['Active'],
        isDefault: 'false',
      },
      conditionFilters: [
        {
          field: 'type',
          operator: QueryOperator.In,
          values: ['S3', 'MinIO'],
        },
        {
          field: 'status',
          operator: QueryOperator.In,
          values: ['Active'],
        },
      ],
      sorts: [
        { field: 'order', order: 'asc' },
      ],
    }, STORAGE_CONFIG_QUERY)
    expect(request.keyword).toBe('oss')
    expect(request.filters).toEqual([
      { field: 'type', operator: 'in', value: 'S3,MinIO' },
      { field: 'status', operator: 'in', value: 'Active' },
      { field: 'isDefault', operator: 'eq', value: 'false' },
    ])
    expect(request.sorts).toEqual([
      { field: 'order', descending: false },
    ])
  })
})

describe('存储配置的表单', () => {
  it('提交前查出全部问题：编码含空白、桶名不合规则、远程存储缺地址或密钥', () => {
    expect(problemsOf(remoteForm(), false)).toEqual({})
    expect(problemsOf(remoteForm({ code: 'oss main' }), false)).toEqual({ code: 'files.storage_configs.problems.code' })
    expect(problemsOf(remoteForm({ name: '  ' }), false)).toEqual({ name: 'files.storage_configs.problems.name' })
    expect(problemsOf(remoteForm({ bucket: 'My_Bucket' }), false)).toEqual({ bucket: 'files.storage_configs.problems.bucket' })
    expect(problemsOf(remoteForm({ bucket: '-ab' }), false)).toEqual({ bucket: 'files.storage_configs.problems.bucket' })
    expect(problemsOf(remoteForm({ endpoint: 'oss-cn-hangzhou.aliyuncs.com' }), false)).toEqual({ endpoint: 'files.storage_configs.problems.endpoint' })
    expect(problemsOf(remoteForm({ endpoint: 'ftp://host' }), false)).toEqual({ endpoint: 'files.storage_configs.problems.endpoint' })
    expect(problemsOf(remoteForm({ accessKeyId: '' }), false)).toEqual({ accessKeyId: 'files.storage_configs.problems.access_key_id' })
    expect(problemsOf(remoteForm({ secretAccessKey: '' }), false)).toEqual({ secretAccessKey: 'files.storage_configs.problems.secret' })
    expect(Object.keys(problemsOf(remoteForm({ name: '', bucket: '', endpoint: '' }), false))).toEqual(['name', 'bucket', 'endpoint'])
  })

  it('本地存储只看桶；编辑时编码不校验，已存了密钥的留空即保留', () => {
    expect(problemsOf({
      ...emptyStorageConfigForm(),
      code: 'local',
      name: '本地',
      bucket: 'files',
    }, false)).toEqual({})
    expect(problemsOf({
      ...emptyStorageConfigForm(),
      code: 'local',
      name: '本地',
      bucket: 'ab',
    }, false)).toEqual({ bucket: 'files.storage_configs.problems.bucket' })
    expect(problemsOf(remoteForm({ id: 'c1', code: '', secretAccessKey: '' }), true)).toEqual({})
    // 本地改成远程：原来没有密钥，仍要填
    expect(problemsOf(remoteForm({ id: 'c1', secretAccessKey: '' }), false)).toEqual({ secretAccessKey: 'files.storage_configs.problems.secret' })
  })

  it('本地存储的请求不带远程设置、条件写入恒为开，停用的配置不会设为缺省，空串写成 null', () => {
    const local = {
      ...emptyStorageConfigForm(),
      code: ' local ',
      name: '本地',
      bucket: ' files ',
      endpoint: 'https://x',
      accessKeyId: 'AK',
      conditionalWrites: false,
      isDefault: true,
      status: 'Disabled' as const,
      order: null,
      remark: ' ',
    }
    expect(toCreateBody(local)).toEqual({
      code: 'local',
      name: '本地',
      type: 'Local',
      bucket: 'files',
      endpoint: null,
      region: null,
      accessKeyId: null,
      secretAccessKey: null,
      conditionalWrites: true,
      isDefault: false,
      status: 'Disabled',
      order: 0,
      remark: null,
    })
    expect(toUpdateBody({
      ...remoteForm({ secretAccessKey: '  ', region: 'cn-hangzhou', conditionalWrites: false }),
      id: 'c1',
    })).toEqual({
      id: 'c1',
      name: '阿里云',
      type: 'Oss',
      bucket: 'my-bucket',
      endpoint: 'https://oss-cn-hangzhou.aliyuncs.com',
      region: 'cn-hangzhou',
      accessKeyId: 'AK',
      secretAccessKey: null,
      conditionalWrites: false,
      order: 100,
      remark: null,
    })
  })

  it('已保存的配置回填表单，访问密钥不回显', () => {
    const row: StorageConfigRow = {
      id: 'c1',
      code: 'oss',
      name: 'OSS',
      type: 'Oss',
      endpoint: 'https://e',
      region: null,
      bucket: 'b-1',
      accessKeyId: 'AK',
      hasSecretAccessKey: true,
      conditionalWrites: false,
      isDefault: true,
      status: 'Active',
      order: 5,
      remark: null,
      createdAt: '2026-10-01T00:00:00Z',
      modifiedAt: null,
    }
    expect(toStorageConfigForm(row)).toEqual({
      id: 'c1',
      code: 'oss',
      name: 'OSS',
      type: 'Oss',
      bucket: 'b-1',
      endpoint: 'https://e',
      region: '',
      accessKeyId: 'AK',
      secretAccessKey: '',
      conditionalWrites: false,
      isDefault: true,
      status: 'Active',
      order: 5,
      remark: '',
    })
  })
})
