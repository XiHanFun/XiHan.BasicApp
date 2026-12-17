/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { parseRichTextHtml, richTextPlainText } from '@xihan-ui/core/rich-text'

/**
 * HTML 正文的纯文字
 *
 * 摘要与字数按读者看到的文字算，不把标签算进去；解析不碰 DOM，图片、脚本这类不成文字的内容直接略过
 */
export function htmlPlainText(html: string): string {
  return richTextPlainText(parseRichTextHtml(html).document)
}
