/**
 * 表单模板编辑器宿主命令（form-host-extension.ts）的单元测试
 *
 * 锁定：只有发布一条，进「文件」菜单与工具栏；可用与否现读编辑会话，执行时交给宿主
 */
import { describe, expect, it, vi } from 'vitest'
import { createFormHostExtension, FORM_HOST_COMMANDS } from '@/modules/forms/views/templates/components/form-host-extension'

function setup(canPublish = true) {
  const state = { canPublish }
  const publish = vi.fn()
  const extension = createFormHostExtension({
    t: key => key,
    canPublish: () => state.canPublish,
    publish,
  })
  const command = extension.commands?.find(item => item.id === FORM_HOST_COMMANDS.publish)
  if (!command)
    throw new Error('没有发布命令')
  return { state, publish, extension, command }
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
