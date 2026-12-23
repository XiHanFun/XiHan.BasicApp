import { describe, expect, it } from 'vitest'
import { ipAllowListEntries, ipAllowListFromText, ipAllowListProblem, isIpAddress, isIpOrCidr } from '~/utils/ip-allow-list'

function t(key: string, values?: Record<string, unknown>) {
  return `${key}${values
    ? JSON.stringify(values)
    : ''}`
}

describe('isIpAddress', () => {
  it('认 IPv4 与 IPv6（含缩写与嵌入的 IPv4）', () => {
    for (const ip of [
      '10.0.0.1',
      '255.255.255.255',
      '2001:db8::1',
      '::1',
      '::',
      'fe80::1:2:3:4',
      '::ffff:192.0.2.1',
      '1:2:3:4:5:6:7:8',
    ])
      expect(isIpAddress(ip), ip).toBe(true)
  })

  it('不认越界、缺段、多余的写法', () => {
    for (const ip of [
      '10.0.0.300',
      '10.0.0',
      '10.0.0.1.2',
      'a.b.c.d',
      '2001:db8:::1',
      '1:2:3:4:5:6:7:8:9',
      '1::2::3',
      'gggg::1',
      '',
      'localhost',
      '12345',
    ])
      expect(isIpAddress(ip), ip).toBe(false)
  })
})

describe('isIpOrCidr', () => {
  it('网段的前缀在范围内且主机位为 0', () => {
    for (const cidr of [
      '10.0.0.0/8',
      '192.168.1.0/24',
      '203.0.113.7/32',
      '0.0.0.0/0',
      '2001:db8::/32',
      '::/0',
    ])
      expect(isIpOrCidr(cidr), cidr).toBe(true)
    for (const cidr of [
      '10.0.0.1/8',
      '10.0.0.0/33',
      '10.0.0.0/',
      '2001:db8::/129',
      '2001:db8::1/32',
      '10.0.0.0/a',
    ])
      expect(isIpOrCidr(cidr), cidr).toBe(false)
  })
})

describe('ipAllowListFromText', () => {
  it('一行一条，逗号与分号也断开，去掉空行与重复的', () => {
    expect(ipAllowListFromText(' 10.0.0.1 \r\n\n10.0.1.0/24, 2001:db8::1;10.0.0.1\n')).toEqual(['10.0.0.1', '10.0.1.0/24', '2001:db8::1'])
    expect(ipAllowListFromText(' \n ')).toEqual([])
  })
})

describe('ipAllowListProblem', () => {
  it('去空白与重复后逐条查，指出第几条哪一个写错', () => {
    expect(ipAllowListEntries([
      ' 10.0.0.1 ',
      '',
      '10.0.0.1',
      '10.0.1.0/24',
    ])).toEqual(['10.0.0.1', '10.0.1.0/24'])
    expect(ipAllowListProblem(t, ['10.0.0.1', '10.0.1.0/24'])).toBeNull()
    expect(ipAllowListProblem(t, ['10.0.0.1', '10.0.0.300'])).toBe('common.ip_allow_list.invalid_entry{"index":2,"value":"10.0.0.300"}')
  })

  it('给了上限才查条数', () => {
    const many = Array.from({ length: 3 }, (_, i) => `10.0.0.${i}`)
    expect(ipAllowListProblem(t, many)).toBeNull()
    expect(ipAllowListProblem(t, many, 2)).toBe('common.ip_allow_list.too_many{"max":2}')
  })
})
