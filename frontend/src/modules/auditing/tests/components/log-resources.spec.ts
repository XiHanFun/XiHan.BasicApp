import { describe, expect, it } from 'vitest'
import {
  ACCESS_LOG_QUERY,
  accessLogsResource,
  CONDITION_HIT_QUERY,
  conditionHitsResource,
  DIFF_LOG_QUERY,
  diffLogsResource,
  EXCEPTION_LOG_QUERY,
  exceptionLogsResource,
  LOGIN_LOG_QUERY,
  loginLogsResource,
  OPEN_API_LOG_QUERY,
  openApiLogsResource,
  OPERATION_LOG_QUERY,
  operationLogsResource,
  OUTBOUND_CALL_LOG_QUERY,
  outboundCallLogsResource,
  PERMISSION_CHANGE_LOG_QUERY,
  permissionChangeLogsResource,
} from '@/modules/auditing/components/log-resources'
import { toPageRequest } from '~/contracts'
import { QueryOperator } from '~/types/contracts'

describe('日志列表的后端筛选登记', () => {
  it('发生时间区间拆成 ge / le，访问结果多选合成 in，公共列精确匹配', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: {
        keyword: 'roles',
        clientIp: '127.0.0.1',
        traceId: 'abc',
        occurredAt: [1, 2],
        result: ['Success', 'Forbidden'],
      },
      conditionFilters: [
        {
          field: 'occurredAt',
          operator: QueryOperator.Between,
          values: ['2026-10-01T00:00:00.000Z', '2026-10-02T00:00:00.000Z'],
        },
        {
          field: 'result',
          operator: QueryOperator.In,
          values: ['Success', 'Forbidden'],
        },
      ],
      sorts: [
        { field: 'occurredAt', order: 'desc' },
      ],
    }, ACCESS_LOG_QUERY)

    expect(request.keyword).toBe('roles')
    expect(request.filters).toEqual([
      { field: 'occurredAt', operator: 'ge', value: '2026-10-01T00:00:00.000Z' },
      { field: 'occurredAt', operator: 'le', value: '2026-10-02T00:00:00.000Z' },
      { field: 'result', operator: 'in', value: 'Success,Forbidden' },
      { field: 'clientIp', operator: 'eq', value: '127.0.0.1' },
      { field: 'traceId', operator: 'eq', value: 'abc' },
    ])
    expect(request.sorts).toEqual([
      { field: 'occurredAt', descending: true },
    ])
  })

  it('登录日志的事件多选、成败按 true / false 精确匹配', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: {
        succeeded: 'false',
        event: ['Login'],
      },
      conditionFilters: [
        {
          field: 'event',
          operator: QueryOperator.In,
          values: ['Login'],
        },
      ],
    }, LOGIN_LOG_QUERY)

    expect(request.filters).toEqual([
      { field: 'event', operator: 'in', value: 'Login' },
      { field: 'succeeded', operator: 'eq', value: 'false' },
    ])
  })

  it('访问与开放接口日志的耗时上下限落到 durationMs 的 ge / le，导出的查询快照同样带上', () => {
    const params = {
      page: 1,
      pageSize: 20,
      filters: { minDurationMs: '100', maxDurationMs: '2000' },
      conditionFilters: [],
    }
    const bounds = [
      { field: 'durationMs', operator: 'ge', value: '100' },
      { field: 'durationMs', operator: 'le', value: '2000' },
    ]
    expect(toPageRequest(params, ACCESS_LOG_QUERY).filters).toEqual(bounds)
    expect(toPageRequest(params, OPEN_API_LOG_QUERY).filters).toEqual(bounds)
    expect(toPageRequest(params, OUTBOUND_CALL_LOG_QUERY).filters).toEqual(bounds)
    expect(accessLogsResource().export?.buildQuery?.(params)).toMatchObject({ filters: bounds })
    expect(openApiLogsResource().export?.buildQuery?.(params)).toMatchObject({ filters: bounds })
    expect(outboundCallLogsResource().export?.buildQuery?.(params)).toMatchObject({ filters: bounds })
  })

  it('异常日志按发生位置包含匹配', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: { location: ' UserService ' },
      conditionFilters: [],
    }, EXCEPTION_LOG_QUERY)
    expect(request.filters).toEqual([
      { field: 'location', operator: 'contains', value: 'UserService' },
    ])
  })

  it('六种日志提交到导出中心：业务类型是各自的列表操作，查询快照按列表同一份登记换算', () => {
    const params = {
      page: 2,
      pageSize: 50,
      filters: {
        keyword: 'x',
        traceId: 'abc',
        occurredAt: [1, 2],
      },
      conditionFilters: [
        {
          field: 'occurredAt',
          operator: QueryOperator.Between,
          values: ['2026-10-01T00:00:00.000Z', '2026-10-02T00:00:00.000Z'],
        },
      ],
      sorts: [
        { field: 'occurredAt', order: 'desc' as const },
      ],
    }
    const cases = [
      [
        operationLogsResource(),
        'operation-logs.list',
        OPERATION_LOG_QUERY,
      ],
      [
        accessLogsResource(),
        'access-logs.list',
        ACCESS_LOG_QUERY,
      ],
      [
        loginLogsResource(),
        'login-logs.list',
        LOGIN_LOG_QUERY,
      ],
      [
        exceptionLogsResource(),
        'exception-logs.list',
        EXCEPTION_LOG_QUERY,
      ],
      [
        diffLogsResource(),
        'diff-logs.list',
        DIFF_LOG_QUERY,
      ],
      [
        openApiLogsResource(),
        'open-api-logs.list',
        OPEN_API_LOG_QUERY,
      ],
      [
        outboundCallLogsResource(),
        'outbound-call-logs.list',
        OUTBOUND_CALL_LOG_QUERY,
      ],
      [
        permissionChangeLogsResource(),
        'permission-change-logs.list',
        PERMISSION_CHANGE_LOG_QUERY,
      ],
      [
        conditionHitsResource(),
        'condition-hits.list',
        CONDITION_HIT_QUERY,
      ],
    ] as const
    for (const [resource, businessType, query] of cases) {
      expect(resource.export?.businessType).toBe(businessType)
      expect(resource.export?.buildQuery?.(params)).toEqual(toPageRequest(params, query))
    }
    // 操作日志的客户端地址记在细节里，只显示、不能筛选：快照与列表一样拒绝没登记的筛选
    expect(() => operationLogsResource().export?.buildQuery?.({
      page: 1,
      pageSize: 20,
      filters: { clientIp: '127.0.0.1' },
    })).toThrow(/clientIp/)
  })

  it('操作日志的会话与地址不能筛选：这两项不在登记里，出现即报错', () => {
    expect(() => toPageRequest({
      page: 1,
      pageSize: 20,
      filters: { clientIp: '127.0.0.1' },
    }, OPERATION_LOG_QUERY)).toThrow(/clientIp/)
    expect(() => toPageRequest({
      page: 1,
      pageSize: 20,
      filters: { sessionId: 'x' },
    }, OPERATION_LOG_QUERY)).toThrow(/sessionId/)
  })
})
