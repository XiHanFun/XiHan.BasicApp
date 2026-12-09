/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 发起中心的深链意图：要直接打开发起表单的流程
 *
 * 深链参数用完就从地址里去掉（`useTabs().consumeQuery`）；内容区按完整地址给页面做键，换了地址页面就重建，
 * 新实例读不到已经去掉的参数。要打开的流程先记在这里，由重建后的实例取走，只取一次
 */
let pending: string | null = null

/**
 * 记下要打开的流程，交给重建后的实例
 * @param name 流程编码
 */
export function stashLaunchIntent(name: string): void {
  pending = name
}

/**
 * 取走记下的流程（取过即清空）
 * @returns 流程编码，没有为 null
 */
export function takeLaunchIntent(): string | null {
  const name = pending
  pending = null
  return name
}
