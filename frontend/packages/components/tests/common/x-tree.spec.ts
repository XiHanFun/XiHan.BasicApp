/**
 * XTree 的交互契约：点行只管选中，展开只归箭头；可勾选时勾选与选中分开
 *
 * 钉住：点文字不动展开集合，点箭头不动选中集合，每一行（含分支）都有指示位；
 * checkable 下点行框只改勾选集合、点行只改选中集合
 */
import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import XTree from '~/components/common/XTree.vue'

const data = [
  {
    value: 'east',
    label: '华东',
    children: [
      { value: 'sh', label: '上海' },
      { value: 'hz', label: '杭州' },
    ],
  },
  { value: 'bj', label: '北京' },
]

function branchControl(wrapper: ReturnType<typeof mount>, label: string) {
  const control = wrapper
    .findAll('[data-part="branch-control"]')
    .find(node => node.find('[data-part="branch-text"]').text() === label)
  if (!control) {
    throw new Error(`找不到分支「${label}」`)
  }
  return control
}

describe('xTree 选中与展开各管各的', () => {
  it('分支行与叶子行都在行尾放指示位，不再渲染勾选框部件', () => {
    const wrapper = mount(XTree, {
      props: {
        data,
        multiple: true,
        expandedKeys: ['east'],
      },
    })
    const rows = wrapper.findAll('[data-part="branch-control"], [data-part="item"]')
    expect(rows).toHaveLength(4)
    for (const row of rows) {
      const parts = row.findAll(':scope > [data-part]').map(node => node.attributes('data-part'))
      expect(parts.at(-1)).toBe('item-indicator')
    }
    expect(wrapper.find('[data-part$="checkbox"]').exists()).toBe(false)
  })

  it('点分支文字只选中，不展开', async () => {
    const wrapper = mount(XTree, {
      props: { data },
    })
    await branchControl(wrapper, '华东').find('[data-part="branch-text"]').trigger('click')

    expect(wrapper.emitted('update:selectedKeys')?.at(-1)).toEqual([
      ['east'],
    ])
    expect(wrapper.emitted('update:expandedKeys')).toBeUndefined()
  })

  it('点箭头只展开，不选中', async () => {
    const wrapper = mount(XTree, {
      props: { data },
    })
    await branchControl(wrapper, '华东').find('[data-part="branch-trigger"]').trigger('click')

    expect(wrapper.emitted('update:expandedKeys')?.at(-1)).toEqual([
      ['east'],
    ])
    expect(wrapper.emitted('update:selectedKeys')).toBeUndefined()
  })

  it('多选级联：勾目录连同整枝，部分勾中时目录报半选', async () => {
    const wrapper = mount(XTree, {
      props: {
        data,
        multiple: true,
        cascade: true,
        selectedKeys: ['sh'],
        expandedKeys: ['east'],
      },
    })
    const east = branchControl(wrapper, '华东')
    expect(east.element.closest('[role="treeitem"]')?.getAttribute('aria-checked')).toBe('mixed')

    await east.find('[data-part="branch-text"]').trigger('click')
    const selected = wrapper.emitted<[string[]]>('update:selectedKeys')?.at(-1)?.[0] ?? []
    expect([...selected].sort()).toEqual(['hz', 'sh'])
    expect(wrapper.emitted('update:expandedKeys')).toBeUndefined()
  })
})

describe('xTree 可勾选：勾选与选中分开', () => {
  function mountCheckable() {
    return mount(XTree, {
      props: {
        data,
        checkable: true,
        cascade: true,
        checkedStrategy: 'child',
        expandedKeys: ['east'],
      },
    })
  }

  it('点行只选中这一项，不动勾选集合', async () => {
    const wrapper = mountCheckable()
    await wrapper.find('[data-part="item"][data-value="bj"]').find('[data-part="item-text"]').trigger('click')

    expect(wrapper.emitted('update:selectedKeys')?.at(-1)).toEqual([
      ['bj'],
    ])
    expect(wrapper.emitted('update:checkedKeys')).toBeUndefined()
  })

  it('点行首勾选框只改勾选集合，不动选中', async () => {
    const wrapper = mountCheckable()
    await wrapper.find('[data-part="item"][data-value="bj"]').find('[data-part="item-indicator"]').trigger('click')

    expect(wrapper.emitted('update:checkedKeys')?.at(-1)).toEqual([
      ['bj'],
    ])
    expect(wrapper.emitted('update:selectedKeys')).toBeUndefined()
  })

  it('勾目录的方框连同整枝勾上，只回传叶子', async () => {
    const wrapper = mountCheckable()
    await branchControl(wrapper, '华东').find('[data-part="item-indicator"]').trigger('click')

    const checked = wrapper.emitted<[string[]]>('update:checkedKeys')?.at(-1)?.[0] ?? []
    expect([...checked].sort()).toEqual(['hz', 'sh'])
    expect(wrapper.emitted('update:selectedKeys')).toBeUndefined()
  })
})
