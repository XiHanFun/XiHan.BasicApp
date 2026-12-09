/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { defineFormDesigner } from '@xihan-form/designer'
import { registerXhElementsLocale } from './elements-config'
import { formLocale } from './form'
import '@xihan-ui/designer-shell/style.css'
import '@xihan-form/designer/style.css'

/**
 * 表单设计器（@xihan-form/designer）的注册与样式：设计器零件与设计器本身的样式随本模块引入
 * 类型与渲染器也用的接口仍从 ./form 取；只有设计器才用的从这里取
 */

export type { FormDesignerEventMap, FormDesignerExtension, XhFormDesigner } from '@xihan-form/designer'

/** 注册 <xh-form-designer>（连同画布与预览共用的渲染器、零件与 UI 元素）并跟随应用语言；可重复调用 */
export function ensureFormDesigner(): void {
  defineFormDesigner()
  registerXhElementsLocale(formLocale)
}
