import type { SmsConfigForm, SmsConfigRow } from '@/modules/notification/views/sms-configs/sms-config'
import { describe, expect, it } from 'vitest'
import { emptySmsConfigForm, isValidTemplateMap, SMS_CONFIG_QUERY, smsConfigProblems, smsConfigResource, toCreateBody, toSmsConfigForm, toUpdateBody } from '@/modules/notification/views/sms-configs/sms-config'
import { toPageRequest } from '~/contracts'
import { configureRequest } from '~/request'
import { QueryOperator } from '~/types/contracts'

const t = (key: string) => key

function json(status: number, body: object): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

function stub(...responses: object[]): { method: string, url: string, body: unknown }[] {
  const calls: { method: string, url: string, body: unknown }[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      calls.push({
        method: init?.method ?? 'GET',
        url: String(url),
        body: init?.body
          ? JSON.parse(String(init.body))
          : undefined,
      })
      return json(200, responses[calls.length - 1] ?? {})
    }) as unknown as typeof fetch,
  })
  return calls
}

function form(patch: Partial<SmsConfigForm> = {}): SmsConfigForm {
  return {
    ...emptySmsConfigForm(),
    code: 'sms-main',
    name: '阿里云短信',
    accessKeyId: 'AK',
    accessKeySecret: 'SK',
    signName: '曦寒',
    ...patch,
  }
}

/** 只留报了问题的字段 */
function problemsOf(value: SmsConfigForm, hasSecret: boolean) {
  return Object.fromEntries(Object.entries(smsConfigProblems(t, value, hasSecret)).filter(([, message]) => message))
}

const ROW: SmsConfigRow = {
  id: 's1',
  code: 'sms-tencent',
  name: '腾讯云短信',
  provider: 'Tencent',
  accessKeyId: 'SID',
  hasAccessKeySecret: true,
  sdkAppId: '1400000000',
  signName: '曦寒',
  region: null,
  templateMap: '{"auth-sms-login-code":"123456"}',
  isDefault: false,
  isEnabled: true,
  order: 0,
  remark: null,
  createdAt: '2026-10-29T00:00:00Z',
  modifiedAt: null,
}

describe('短信配置的列表筛选', () => {
  it('服务商多选合成 in，是否启用按 true / false 精确匹配', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: {
        provider: ['Aliyun', 'Tencent'],
        isEnabled: 'true',
      },
      conditionFilters: [
        {
          field: 'provider',
          operator: QueryOperator.In,
          values: ['Aliyun', 'Tencent'],
        },
      ],
      sorts: [
        { field: 'order', order: 'asc' },
      ],
    }, SMS_CONFIG_QUERY)
    expect(request.filters).toEqual([
      { field: 'provider', operator: 'in', value: 'Aliyun,Tencent' },
      { field: 'isEnabled', operator: 'eq', value: 'true' },
    ])
  })
})

describe('短信配置的模板映射', () => {
  it('空，或值都是字符串的 JSON 对象（与后端 Dictionary<string, string> 一致）', () => {
    expect(isValidTemplateMap('')).toBe(true)
    expect(isValidTemplateMap('  ')).toBe(true)
    expect(isValidTemplateMap('{}')).toBe(true)
    expect(isValidTemplateMap('{ "auth-sms-login-code": "SMS_123456789" }')).toBe(true)
    expect(isValidTemplateMap('[]')).toBe(false)
    expect(isValidTemplateMap('null')).toBe(false)
    expect(isValidTemplateMap('"SMS_1"')).toBe(false)
    // 嵌套写法不合法
    expect(isValidTemplateMap('{"auth-sms-login-code":{"templateCode":"SMS_1","paramOrder":["code"]}}')).toBe(false)
    expect(isValidTemplateMap('{"a": 1}')).toBe(false)
    expect(isValidTemplateMap('{a:1}')).toBe(false)
  })
})

describe('短信配置的表单', () => {
  it('提交前查出全部问题：新建或原先没有密钥时要填密钥，腾讯云要应用 ID，模板映射要合规', () => {
    expect(problemsOf(form(), false)).toEqual({})
    expect(problemsOf(form({ code: 'sms main' }), false)).toEqual({ code: 'notification.sms_configs.message.input_config_code' })
    expect(problemsOf(form({ accessKeyId: '' }), false)).toEqual({ accessKeyId: 'notification.sms_configs.message.input_access_key_id' })
    expect(problemsOf(form({ accessKeySecret: ' ' }), false)).toEqual({ accessKeySecret: 'notification.sms_configs.message.input_access_key_secret' })
    expect(problemsOf(form({ id: 's1', accessKeySecret: '' }), true)).toEqual({})
    expect(problemsOf(form({ id: 's1', accessKeySecret: '' }), false)).toEqual({ accessKeySecret: 'notification.sms_configs.message.input_access_key_secret' })
    expect(problemsOf(form({ signName: '' }), false)).toEqual({ signName: 'notification.sms_configs.message.input_sign_name' })
    expect(problemsOf(form({ provider: 'Tencent' }), false)).toEqual({ sdkAppId: 'notification.sms_configs.message.input_sdk_app_id' })
    expect(problemsOf(form({ provider: 'Tencent', sdkAppId: '1400000000' }), false)).toEqual({})
    expect(problemsOf(form({ templateMap: '{a:1}' }), false)).toEqual({ templateMap: 'common.input_problems.json' })
    expect(problemsOf(form({ templateMap: '[1]' }), false)).toEqual({ templateMap: 'common.input_problems.json_object' })
    expect(problemsOf(form({ templateMap: '{"a":1}' }), false)).toEqual({ templateMap: 'notification.sms_configs.message.template_map_invalid' })
    expect(Object.keys(problemsOf(form({
      name: '',
      signName: '',
      accessKeyId: '',
      templateMap: '[1]',
    }), false))).toEqual([
      'name',
      'signName',
      'accessKeyId',
      'templateMap',
    ])
  })

  it('阿里云不带应用 ID，空白写 null；编辑不带编码，密钥留空即保留', () => {
    expect(toCreateBody(form({ sdkAppId: '1400', region: ' ', templateMap: ' {"a":"b"} ' }))).toEqual({
      code: 'sms-main',
      name: '阿里云短信',
      provider: 'Aliyun',
      accessKeyId: 'AK',
      accessKeySecret: 'SK',
      sdkAppId: null,
      signName: '曦寒',
      region: null,
      templateMap: '{"a":"b"}',
      isEnabled: true,
      order: 100,
      remark: null,
    })
    const filled = toSmsConfigForm(ROW)
    expect(filled).toMatchObject({
      id: 's1',
      provider: 'Tencent',
      accessKeySecret: '',
      region: '',
      templateMap: '{"auth-sms-login-code":"123456"}',
    })
    const body = toUpdateBody({ ...filled, id: 's1' })
    expect(body).toMatchObject({ id: 's1', accessKeySecret: null, sdkAppId: '1400000000' })
    expect(body).not.toHaveProperty('code')
  })

  it('启停取最新一份再整体修改（不带密钥）；删除逐项拒绝时带着原因抛出', async () => {
    const calls = stub(ROW, ROW, {
      succeeded: [],
      failed: [
        { id: 's1', code: 'NOTIFICATION_NOTFOUND_005', message: 'NOTIFICATION_NOTFOUND_005 的原因' },
      ],
    })
    const resource = smsConfigResource()
    await resource.updateStatus!('s1', false)
    await expect(resource.remove!('s1')).rejects.toThrow('NOTIFICATION_NOTFOUND_005 的原因')
    expect(calls[0]).toMatchObject({ method: 'GET', url: '/api/sms-configs/s1' })
    expect(calls[1]).toMatchObject({
      method: 'PUT',
      url: '/api/sms-configs/s1',
      body: { isEnabled: false, accessKeySecret: null, provider: 'Tencent' },
    })
    expect(calls[2]).toMatchObject({ method: 'DELETE', url: '/api/sms-configs?ids=s1' })
  })
})
