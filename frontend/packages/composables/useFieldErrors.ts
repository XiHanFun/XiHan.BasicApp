/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { MaybeRefOrGetter } from 'vue'
import { computed, nextTick, shallowRef, toValue } from 'vue'

/** 整张表单的问题：字段名 → 文案；没问题的字段省略或给空值 */
export type FieldProblems<K extends string> = Partial<Record<K, false | null | string | undefined>>

export interface FieldErrorsOptions<K extends string> {
  /** 查出整张表单的问题；读到的响应式值一变，已经报出的字段随之重查 */
  validate: () => FieldProblems<K>
  /** 表单根元素或它的 id：查出问题后聚焦里面第一个出错的控件 */
  root?: MaybeRefOrGetter<HTMLElement | null | string | undefined>
}

export interface FieldErrors<K extends string> {
  /** 提交前整表校验：报出全部问题并聚焦第一个，没有问题返回 true */
  check: () => boolean
  /** 收起已报出的错误：打开弹窗、换一条记录时调用 */
  clear: () => void
  /** 离开字段时报出它的问题（接字段的 focusout）；报出后随输入重查，没问题时不记，输入途中照旧不报 */
  reveal: (name: K) => void
  /** 接整张表单的 focusout：按离开的控件的 name 报出它的问题，同 reveal */
  leave: (event: FocusEvent) => void
  /** 字段当前显示的错误文案；没报出或已改对为空 */
  error: (name: K) => string | undefined
  /** 字段是否显示为出错，接 XhFieldRoot 的 invalid */
  invalid: (name: K) => boolean
}

/**
 * 表单里前端自己的校验，错误显示在字段下方
 * 提交时一次报出全部问题，离开字段时经 reveal 或 leave 报出这一个；报出过的字段跟着输入重查，改对即消失，没报出过的字段不在输入途中报错。
 * 后端返回的错误不经这里，由调用处用 toast 提示
 */
export function useFieldErrors<K extends string>(options: FieldErrorsOptions<K>): FieldErrors<K> {
  const revealed = shallowRef<ReadonlySet<K>>(new Set())
  const problems = computed(() => {
    const found: Partial<Record<K, string>> = {}
    for (const [name, message] of Object.entries(options.validate()) as [K, FieldProblems<K>[K]][]) {
      if (typeof message === 'string' && message)
        found[name] = message
    }
    return found
  })

  /** 字段要显示的错误文案；还没报出过的字段不显示 */
  function error(name: K): string | undefined {
    return revealed.value.has(name)
      ? problems.value[name]
      : undefined
  }

  /** 提交前整表校验：有问题的全部报出来并聚焦第一个，没有问题返回 true */
  function check(): boolean {
    const names = Object.keys(problems.value) as K[]
    revealed.value = new Set(names)
    // 等错误渲染出来、控件带上 aria-invalid 之后才找得到它
    if (names.length > 0)
      void nextTick(focusFirstInvalid)
    return names.length === 0
  }

  function clear() {
    revealed.value = new Set()
  }

  /** 没问题或已经报出的不用记 */
  function reveal(name: K) {
    if (revealed.value.has(name) || !problems.value[name])
      return
    revealed.value = new Set([...revealed.value, name])
  }

  /** 复合控件的 name 写在外层，从离开的元素往上找；没有 name 的不管 */
  function leave(event: FocusEvent) {
    const name = (event.target as Element | null)?.closest('[name]')?.getAttribute('name')
    if (name)
      reveal(name as K)
  }

  /** 字段出错时控件带 aria-invalid，按文档顺序取第一个 */
  function focusFirstInvalid() {
    const root = toValue(options.root)
    const element = typeof root === 'string'
      ? document.getElementById(root)
      : root
    element?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
  }

  return {
    check,
    clear,
    error,
    reveal,
    leave,
    invalid: name => error(name) !== undefined,
  }
}
