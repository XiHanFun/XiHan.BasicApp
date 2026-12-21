/**
 * 关于页：页面人人可进，后端依赖清单要服务监控的读权限，没有权限不发请求、也不出那张卡片；
 * 上半部分先是一整行的标志、名称、版本与发布时间，下面四张产品卡片，类目与参数按语言取，组件库与应用的主版本取构建期的真实版本，
 * 每张带代码仓库与官方文档两个去处（设计器有四款，两个去处是下拉）；
 * 前端依赖来自构建期注入，关键词来自 package.json；有权限却加载失败才提示后端文案
 */
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { XDropdown } from '~/components'
import { toast } from '~/composables'
import { i18n } from '~/locales'
import { configureRequest } from '~/request'
import { useAuthStore, useSiteStore } from '~/stores'
import AboutPage from '~/views/_core/about/index.vue'

// 玻璃动图要下载并解码 AVIF，这里换成占位
vi.mock('~/components/glass-art', () => {
  const art = (name: string) => defineComponent({
    name,
    render: () => h('i', { 'class': 'glass-art-stub', 'data-art': name }),
  })
  return {
    XLayersArt: art('layers'),
    XPillarsArt: art('pillars'),
    XPanelsArt: art('panels'),
    XCubeArt: art('cube'),
  }
})

interface Call { method: string, url: string }

function record(respond: (call: Call) => Response): Call[] {
  const calls: Call[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      const call = {
        method: init?.method ?? 'GET',
        url: String(url),
      }
      calls.push(call)
      return respond(call)
    }) as unknown as typeof fetch,
  })
  return calls
}

function json(status: number, body: object, contentType = 'application/json'): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': contentType },
  })
}

async function render(permissions: string[]) {
  vi.spyOn(useAuthStore(), 'can').mockImplementation(code => permissions.includes(code))
  const wrapper = mount(AboutPage, {
    global: {
      plugins: [i18n],
    },
  })
  await flushPromises()
  return wrapper
}

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
})

describe('关于页', () => {
  it('有服务监控读权限：取后端依赖清单并列出', async () => {
    const calls = record(() => json(200, {
      items: [
        { packageName: 'SqlSugar', packageVersion: '5.1.4.0' },
        { packageName: 'Serilog', packageVersion: '4.3.0.0' },
      ],
    }))
    const wrapper = await render(['maintenance.server.read'])
    expect(calls).toEqual([
      { method: 'GET', url: '/api/server:packages' },
    ])
    const backend = wrapper.findAll('.ab-card').find(card => card.text().includes('后端生产环境依赖'))!
    expect(backend.findAll('.ab-pkg-item').map(item => [
      item.find('.ab-pkg-name').text(),
      item.find('.ab-pkg-ver').text(),
    ])).toEqual([
      ['SqlSugar', '5.1.4.0'],
      ['Serilog', '4.3.0.0'],
    ])
    expect(backend.find('.ab-pkg-count').text()).toBe('2')
  })

  it('没有权限不发请求、不出后端依赖卡片，其余照常；四张产品卡片照文案显示', async () => {
    const calls = record(() => json(200, { items: [] }))
    const wrapper = await render([])
    expect(calls).toEqual([])
    expect(wrapper.findAll('.ab-card').some(card => card.text().includes('后端生产环境依赖'))).toBe(false)
    expect(wrapper.find('.ab-banner-title').text()).toBe('关于项目')
    // 卡片上方一整行：标志、名称、构建期的具体版本与发布时间
    expect(wrapper.find('.ab-hero-logo').attributes('src')).toBe(useSiteStore().logo)
    expect(wrapper.find('.ab-hero-name').text()).toBe('XiHan.BasicApp')
    expect(wrapper.find('.ab-hero-version').text()).toBe(`v${__APP_VERSION__}`)
    expect(wrapper.find('.ab-hero-time').text()).toBe(__APP_BUILD_TIME__)
    const stacks = wrapper.findAll('.ab-stack')
    expect(stacks.map(stack => [
      stack.find('.ab-stack-category').text(),
      stack.find('.ab-stack-name').text(),
      stack.find('.glass-art-stub').attributes('data-art'),
    ])).toEqual([
      ['后端框架', 'XiHan.Framework v5', 'layers'],
      ['前端组件', `XiHan.UI v${__APP_DEPENDENCIES__['@xihan-ui/vue']!.split('.')[0]}`, 'pillars'],
      ['可视化设计器', 'XiHan 设计器 v1', 'panels'],
      ['基础应用', `XiHan.BasicApp v${__APP_VERSION__.split('.')[0]}`, 'cube'],
    ])
    // 下半部分是参数表：每项一个图标、一个标签，并列的几个值各占一段
    expect(stacks.every(stack => stack.findAll('.ab-stack-spec-icon').length === 4)).toBe(true)
    expect(stacks.map(stack => stack.findAll('.ab-stack-spec').map(spec => [
      spec.find('.ab-stack-spec-label').text(),
      spec.findAll('.ab-stack-spec-value > span').map(value => value.text()),
    ]))).toEqual([
      [
        [
          '架构',
          ['微内核 · 能力图谱'],
        ],
        [
          '执行管道',
          ['11 个阶段'],
        ],
        [
          '调用协议',
          ['HTTP', 'gRPC', 'MCP', 'CLI'],
        ],
        [
          '发布方式',
          ['Native AOT'],
        ],
      ],
      [
        [
          '适配框架',
          ['Vue', 'React', 'Web Components'],
        ],
        [
          '组件',
          ['近 150 个'],
        ],
        [
          '主题',
          ['8 个视觉轴 · 3 层令牌'],
        ],
        [
          '键盘与读屏',
          ['W3C APG'],
        ],
      ],
      [
        [
          '设计器',
          ['流程', '表单', '打印', '报表'],
        ],
        [
          '表单组件',
          ['40+'],
        ],
        [
          '打印排版',
          ['毫米级'],
        ],
        [
          '报表图表',
          ['7 类'],
        ],
      ],
      [
        [
          '授权模型',
          ['RBAC', 'ABAC'],
        ],
        [
          '租户数据',
          ['共享库', '独立库'],
        ],
        [
          '数据库',
          ['PostgreSQL', 'MySQL', 'SQL Server'],
        ],
        [
          '界面语言',
          ['10 种'],
        ],
      ],
    ])
    expect(stacks.map(stack => stack.findAll('.ab-stack-links a').map(link => [
      link.text(),
      link.attributes('href'),
      link.attributes('target'),
    ]))).toEqual([
      [
        ['代码仓库', 'https://github.com/XiHanFun/XiHan.Framework', '_blank'],
        ['官方文档', 'https://framework.docs.xihanfun.com', '_blank'],
      ],
      [
        ['代码仓库', 'https://github.com/XiHanFun/XiHan.UI', '_blank'],
        ['官方文档', 'https://ui.docs.xihanfun.com', '_blank'],
      ],
      [],
      [
        ['代码仓库', 'https://github.com/XiHanFun/XiHan.BasicApp', '_blank'],
        ['官方文档', 'https://basicapp.docs.xihanfun.com', '_blank'],
      ],
    ])
    expect(wrapper.findAll('.ab-keywords .ab-empty')).toHaveLength(0)
    expect(wrapper.find('.ab-keywords').text()).toContain('#1 XiHan')
    expect(wrapper.text()).not.toContain('component.about')
    expect(wrapper.text()).not.toContain('page.about')
  })

  it('设计器的代码仓库与官方文档是下拉：四款各一条，选中在新窗口打开', async () => {
    record(() => json(200, { items: [] }))
    const open = vi.spyOn(window, 'open').mockImplementation(() => null)
    const wrapper = await render([])
    const designers = wrapper.findAll('.ab-stack')[2]!
    expect(designers.findAll('.ab-stack-links button').map(button => button.text())).toEqual(['代码仓库', '官方文档'])
    const [repositories, docs] = designers.findAllComponents(XDropdown)
    expect(repositories!.props('options')).toEqual([
      { key: 'https://github.com/XiHanFun/XiHan.FlowDesigner', label: '流程设计器' },
      { key: 'https://github.com/XiHanFun/XiHan.FormDesigner', label: '表单设计器' },
      { key: 'https://github.com/XiHanFun/XiHan.PrintDesigner', label: '打印设计器' },
      { key: 'https://github.com/XiHanFun/XiHan.ReportDesigner', label: '报表设计器' },
    ])
    expect(docs!.props('options').map((option: { key: string }) => option.key)).toEqual([
      'https://flow.docs.xihanfun.com',
      'https://form.docs.xihanfun.com',
      'https://print.docs.xihanfun.com',
      'https://report.docs.xihanfun.com',
    ])
    docs!.vm.$emit('select', 'https://print.docs.xihanfun.com')
    expect(open).toHaveBeenCalledWith('https://print.docs.xihanfun.com', '_blank', 'noopener,noreferrer')
  })

  it('前端依赖是构建期解析的真实版本，不是 catalog: 协议串', async () => {
    record(() => json(200, { items: [] }))
    const wrapper = await render([])
    const frontend = wrapper.findAll('.ab-card').find(card => card.text().includes('前端生产环境依赖'))!
    const versions = new Map(frontend.findAll('.ab-pkg-item').map(item => [
      item.find('.ab-pkg-name').text(),
      item.find('.ab-pkg-ver').text(),
    ]))
    expect(versions.get('vue')).toMatch(/^\d+\.\d+\.\d+/)
    expect([
      ...versions.values(),
    ].some(version => version.includes('catalog:'))).toBe(false)
  })

  it('有权限却加载失败：提示后端文案', async () => {
    const danger = vi.spyOn(toast, 'danger').mockImplementation(() => '')
    record(() => json(503, {
      code: 'KERNEL_UNEXPECTED_001',
      status: 503,
      detail: '服务暂不可用',
      traceId: 'x',
    }, 'application/problem+json'))
    await render(['maintenance.server.read'])
    expect(danger).toHaveBeenCalledWith('服务暂不可用')
  })
})
