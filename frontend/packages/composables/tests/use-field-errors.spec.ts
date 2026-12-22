/**
 * 表单字段错误（useFieldErrors）单元测试
 * 职责边界：提交时一次报出全部问题、报出过的字段改对即消失、没报出过的字段输入途中不报错、
 * 再改错的已报字段重新显示、收起后全部隐藏、报出后聚焦第一个出错的控件
 */
import { afterEach, describe, expect, it } from 'vitest'
import { nextTick, reactive } from 'vue'
import { useFieldErrors } from '~/composables/useFieldErrors'

function setup(root?: HTMLElement | string) {
  const form = reactive({ name: '', code: '', remark: '' })
  const errors = useFieldErrors({
    validate: () => ({
      name: !form.name && '请输入名称',
      code: !form.code && '请输入编码',
      remark: form.remark.length > 5 && '备注太长',
    }),
    root,
  })
  return { form, errors }
}

afterEach(() => {
  document.body.innerHTML = ''
})

describe('表单字段错误', () => {
  it('提交时一次报出全部问题，没有问题的字段不显示', () => {
    const { errors } = setup()

    expect(errors.check()).toBe(false)
    expect(errors.error('name')).toBe('请输入名称')
    expect(errors.error('code')).toBe('请输入编码')
    expect(errors.invalid('remark')).toBe(false)
  })

  it('报出前不显示任何错误', () => {
    const { errors } = setup()

    expect(errors.error('name')).toBeUndefined()
    expect(errors.invalid('code')).toBe(false)
  })

  it('报出过的字段改对即消失，其余照旧', () => {
    const { form, errors } = setup()
    errors.check()

    form.name = '默认'

    expect(errors.invalid('name')).toBe(false)
    expect(errors.error('code')).toBe('请输入编码')
  })

  it('报出过的字段再改错时重新显示', () => {
    const { form, errors } = setup()
    errors.check()
    form.name = '默认'

    form.name = ''

    expect(errors.error('name')).toBe('请输入名称')
  })

  it('没报出过的字段在输入途中出错也不显示，到下次提交才报', () => {
    const { form, errors } = setup()
    form.name = '默认'
    form.code = 'local'
    expect(errors.check()).toBe(true)

    form.remark = '超过五个字的备注'

    expect(errors.invalid('remark')).toBe(false)
    expect(errors.check()).toBe(false)
    expect(errors.error('remark')).toBe('备注太长')
  })

  it('收起后全部隐藏', () => {
    const { errors } = setup()
    errors.check()

    errors.clear()

    expect(errors.invalid('name')).toBe(false)
    expect(errors.invalid('code')).toBe(false)
  })

  it('报出后聚焦根元素里第一个出错的控件', async () => {
    document.body.innerHTML = `
      <form id="edit-form">
        <input id="name" aria-invalid="false">
        <input id="code" aria-invalid="true">
        <input id="remark" aria-invalid="true">
      </form>`
    const { errors } = setup('edit-form')

    errors.check()
    await nextTick()

    expect(document.activeElement?.id).toBe('code')
  })

  it('没有问题时不搬动焦点', async () => {
    document.body.innerHTML = '<form id="edit-form"><input id="code" aria-invalid="true"></form>'
    const { form, errors } = setup('edit-form')
    form.name = '默认'
    form.code = 'local'

    errors.check()
    await nextTick()

    expect(document.activeElement).toBe(document.body)
  })

  it('离开字段即报出这一个，之后随输入重查；离开时没问题的不记', async () => {
    const { form, errors } = setup()
    errors.reveal('name')
    errors.reveal('remark')
    expect(errors.error('name')).toBe('请输入名称')
    expect(errors.invalid('code')).toBe(false)

    form.name = 'n'
    await nextTick()
    expect(errors.invalid('name')).toBe(false)
    form.name = ''
    await nextTick()
    expect(errors.error('name')).toBe('请输入名称')

    form.remark = '太长的备注内容'
    await nextTick()
    expect(errors.invalid('remark')).toBe(false)
  })

  it('接在表单上时按离开的控件的 name 报出', () => {
    document.body.innerHTML = '<form><div name="name"><input id="inner"></div><input id="free"></form>'
    const { errors } = setup()
    errors.leave(new FocusEvent('focusout', { relatedTarget: null }))
    const inner = document.getElementById('inner')!
    errors.leave({
      target: document.getElementById('free'),
    } as unknown as FocusEvent)
    expect(errors.invalid('name')).toBe(false)
    errors.leave({ target: inner } as unknown as FocusEvent)
    expect(errors.error('name')).toBe('请输入名称')
    expect(errors.invalid('code')).toBe(false)
  })
})
