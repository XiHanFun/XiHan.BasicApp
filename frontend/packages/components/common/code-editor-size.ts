/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/** 代码编辑器一行的高度（像素） */
export const CODE_LINE_HEIGHT = 20

/** 当表单字段用时，内容上下各留的空（像素） */
export const INLINE_PADDING = 6

/** 上下描边合计（像素） */
const BORDERS = 2

/** 随内容定高的行数区间，写法同多行输入框的 autosize */
export interface CodeEditorAutosize {
  minRows: number
  maxRows: number
}

/**
 * 当表单字段用时编辑器的高度，在行数区间内随内容走
 * @param autosize 行数区间
 * @param contentHeight 内容的高度（含上下留空）；编辑器还没加载出来时不传，按最少行数算
 */
export function inlineEditorHeight(autosize: CodeEditorAutosize, contentHeight = 0): string {
  const heightOf = (rows: number) => rows * CODE_LINE_HEIGHT + INLINE_PADDING * 2
  const height = Math.min(Math.max(contentHeight, heightOf(autosize.minRows)), heightOf(autosize.maxRows))
  return `${height + BORDERS}px`
}
