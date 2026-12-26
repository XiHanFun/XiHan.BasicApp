/**
 * 表单模板编辑器宿主命令（form-host-extension.ts）的单元测试
 *
 * 锁定：只有发布一条，进「文件」菜单与工具栏；可用与否现读编辑会话，执行时交给宿主；
 * 「选项来源」换成下拉，每选一次写一步可撤销的修改，清空即去掉这个属性
 */
import { describe, expect, it, vi } from 'vitest'
import { nextTick, shallowRef } from 'vue'
import { createFormHostExtension, FORM_HOST_COMMANDS } from '@/modules/forms/views/templates/components/form-host-extension'

const field = vi.hoisted(() => ({
  props: null as Record<string, unknown> | null,
}))
vi.mock('@/modules/forms/views/templates/components/OptionSourceField.vue', () => ({
  default: (props: Record<string, unknown>) => {
    field.props = props
    return null
  },
}))

function setup(canPublish = true) {
  const state = { canPublish }
  const publish = vi.fn()
  const optionSources = shallowRef<{ source: string, name: string }[] | null>(null)
  const extension = createFormHostExtension({
    appContext: null,
    optionSources: () => optionSources.value,
    t: key => key,
    canPublish: () => state.canPublish,
    publish,
  })
  const command = extension.commands?.find(item => item.id === FORM_HOST_COMMANDS.publish)
  if (!command)
    throw new Error('没有发布命令')
  return {
    state,
    publish,
    extension,
    command,
    optionSources,
  }
}

describe('发布命令', () => {
  it('只有发布一条，进文件菜单与工具栏，带图标与文案键', () => {
    const { extension, command } = setup()
    const label = typeof command.label === 'function'
      ? command.label({} as never)
      : command.label

    expect(extension.commands?.map(item => [item.id, item.placement])).toEqual([
      [
        FORM_HOST_COMMANDS.publish,
        ['menubar:file', 'toolbar'],
      ],
    ])
    expect(command.id.startsWith(`${extension.id}.`)).toBe(true)
    expect(command.icon).toBeDefined()
    expect(label).toBe('forms.templates.action_publish')
  })

  it('可用与否现读编辑会话，执行时交给宿主', () => {
    const { state, publish, command } = setup()

    expect(command.enabled?.({} as never)).toBe(true)
    state.canPublish = false
    expect(command.enabled?.({} as never)).toBe(false)
    command.run?.({} as never)
    expect(publish).toHaveBeenCalledTimes(1)
  })
})

describe('选项来源的下拉', () => {
  it('来源取回后跟着换；选了写入并成一步，清空去掉属性', async () => {
    const { extension, optionSources } = setup()
    const setValue = vi.fn()
    const commit = vi.fn()
    const editor = extension.editors?.byPath?.['data.optionSource']?.({
      value: 'users',
      descriptor: { label: '选项来源' },
      readonly: false,
      setValue,
      commit,
    } as never)
    expect(field.props).toMatchObject({ value: 'users', label: '选项来源', sources: null })

    optionSources.value = [
      { source: 'users', name: '用户' },
    ]
    await nextTick()
    expect(field.props?.sources).toEqual(optionSources.value)

    const change = field.props?.['onUpdate:value'] as (source: string | undefined) => void
    change('departments')
    change(undefined)
    expect(setValue.mock.calls).toEqual([
      ['departments'],
      [undefined],
    ])
    expect(commit).toHaveBeenCalledTimes(2)
    editor?.destroy?.()
  })
})
