/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/** 聊天展示辅助：时间与文件大小格式化、报错文案（纯函数，i18n 由调用方注入） */

import type {
  ChatMessageAttachment,
} from '../types'
import type { ChatConversationType, ChatMessageType } from '~/contracts'
import { $t } from '~/locales'
import { ApiError } from '~/request'
import { formatDateTime, getDisplayTimeZone } from '~/utils'
import { callRecordLabel } from '../call/call-helpers'

type Translate = (key: string, named?: Record<string, unknown>) => string

/**
 * 报错文案：问题详情取正文（已本地化），其余取消息
 * 都没有时为空串，由调用点补兜底文案
 * 请求层不弹统一提示，用户操作的失败由聊天界面自己提示
 */
export function chatErrorText(error: unknown): string {
  if (error instanceof ApiError)
    return error.detail
  return error instanceof Error
    ? error.message
    : ''
}

/** 是否显示已读回执：助手不读消息，助手会话显示了会永远「未读」 */
export function hasReadReceipt(conversationType: ChatConversationType | undefined): boolean {
  return conversationType !== 'Assistant'
}

/**
 * 助手回复渲染前把图片语法降成链接
 * 回复受知识库片段与工具结果影响，自动加载的图片地址能把对话内容带到外部
 */
export function assistantMarkdownSource(text: string): string {
  return text.replace(/!\[/g, '[')
}

/** 会话列表与消息提醒的一行预览：助手回复去掉 Markdown 标记，别的会话照原文 */
export function previewText(conversationType: ChatConversationType | undefined, text: string): string {
  if (conversationType !== 'Assistant') {
    return text
  }

  return text
    // 代码围栏的起止行，里面的代码留着
    .replace(/```[^\n]*\n?/g, '')
    // 链接与图片只留文字
    .replace(/!?\[([^\]]*)\]\([^)]*\)?/g, '$1')
    // 表格的分隔行与分隔线
    .replace(/^[ \t:|-]+$/gm, '')
    // 行首的标题、列表与引用记号
    .replace(/^[ \t]*(?:#{1,6}[ \t]+|[-*+][ \t]+|>[ \t]?)/gm, '')
    // 加粗、删除线与行内代码记号
    .replace(/[*~`]|__/g, '')
    // 表格竖线换成空格，再把连续空白与换行并成一个空格
    .replace(/\|/g, ' ')
    .replace(/\s+/g, ' ')
    .trim()
}

/** 消息正文/附件的简短标签（回复引用、搜索命中、置顶预览用）：多图/多文件带数量 */
export function messageBodyLabel(message: {
  content?: null | string
  messageType: ChatMessageType
  attachments?: ChatMessageAttachment[] | null
}): string {
  // 通话记录与聊天记录的正文是 JSON，不当文字显示
  if (message.messageType === 'Call') {
    return callRecordLabel(message.content)
  }
  if (message.messageType === 'Record') {
    return $t('chat.preview.record')
  }
  if (message.content) {
    return message.content
  }
  const count = message.attachments?.length ?? 0
  if (message.messageType === 'Image') {
    return count > 1
      ? $t('chat.preview.images', { count })
      : $t('chat.preview.image')
  }
  if (message.messageType === 'Voice') {
    return $t('chat.preview.voice', { seconds: message.attachments?.[0]?.durationSeconds ?? 0 })
  }
  if (count > 0) {
    return count > 1
      ? $t('chat.preview.files', { count })
      : $t('chat.preview.file', { name: message.attachments?.[0]?.fileName ?? '' }).trimEnd()
  }
  return ''
}

/** 一个时刻在显示时区里的日历日（YYYY-MM-DD）；空值与解析不出的为 null */
function calendarDayOf(time: string | Date, zone: string): null | string {
  const day = formatDateTime(time, zone, 'YYYY-MM-DD')
  return day === '-'
    ? null
    : day
}

/** 日历日的前一天（按日历算，不受夏令时影响） */
function previousDay(day: string): string {
  const [year, month, date] = day.split('-').map(Number)
  return new Date(Date.UTC(year!, month! - 1, date! - 1)).toISOString().slice(0, 10)
}

/**
 * 会话列表时间：今天 HH:mm、昨天、同年 M/D、跨年 YYYY/M/D
 * 按应用时区，与审计页的 formatDate 一致
 */
export function formatConversationTime(t: Translate, time?: null | string): string {
  const zone = getDisplayTimeZone()
  const day = time
    ? calendarDayOf(time, zone)
    : null
  // 没有时间或解析不出：不显示
  if (!time || !day) {
    return ''
  }
  const today = calendarDayOf(new Date(), zone)!
  if (day === today) {
    return formatDateTime(time, zone, 'HH:mm')
  }
  if (day === previousDay(today)) {
    return t('chat.time.yesterday')
  }
  return formatDateTime(time, zone, day.slice(0, 4) === today.slice(0, 4)
    ? 'M/D'
    : 'YYYY/M/D')
}

/** 消息时间：今天 HH:mm；否则 M/D HH:mm（跨年带年份；按应用时区） */
export function formatMessageTime(time?: null | string): string {
  const zone = getDisplayTimeZone()
  const day = time
    ? calendarDayOf(time, zone)
    : null
  // 没有时间或解析不出：不显示
  if (!time || !day) {
    return ''
  }
  const today = calendarDayOf(new Date(), zone)!
  if (day === today) {
    return formatDateTime(time, zone, 'HH:mm')
  }
  return formatDateTime(time, zone, day.slice(0, 4) === today.slice(0, 4)
    ? 'M/D HH:mm'
    : 'YYYY/M/D HH:mm')
}

/** 浏览器里通常能直接播放的视频扩展名 */
const VIDEO_EXTENSIONS = new Set(['m4v', 'mov', 'mp4', 'ogv', 'webm'])

/** 按文件名认视频：认出来的在气泡里就地播放，放不了再退回按普通文件显示 */
export function isChatVideoFile(fileName?: null | string): boolean {
  if (!fileName) {
    return false
  }
  const dot = fileName.lastIndexOf('.')
  // 点在最前面的是没有扩展名的文件，不算
  return dot > 0 && VIDEO_EXTENSIONS.has(fileName.slice(dot + 1).toLowerCase())
}

/** 拖进来的文件；文件夹不收（它没有内容可传） */
export function droppedFiles(transfer: DataTransfer | null | undefined): File[] {
  if (!transfer) {
    return []
  }
  const items = [...transfer.items]
  // 浏览器没给条目清单：退回文件列表，这时分不出文件夹
  if (!items.length) {
    return [...transfer.files]
  }
  return items.flatMap((item) => {
    // 一起拖进来的文字与文件夹不收
    if (item.kind !== 'file' || item.webkitGetAsEntry()?.isDirectory) {
      return []
    }
    const file = item.getAsFile()
    return file
      ? [file]
      : []
  })
}

/** 正文里的一段：带 userId 的是点到某个人的「@名字」，其余是普通文字 */
export interface ChatTextSegment {
  text: string
  userId?: string
}

/**
 * 把正文按「@名字」切段：消息只带被提及的用户 ID，名字由调用方给（userId → 名字）
 * 名字对不上的（改过名、已不在名单里）照普通文字留着；一个名字是另一个的开头时先认长的
 */
export function splitMentionText(content: string, mentionedUserIds: readonly string[], names: Readonly<Record<string, string>>): ChatTextSegment[] {
  // 名字查不到的（只剩一个 @）去掉，长的排前面先比
  const targets = mentionedUserIds
    .map(userId => ({ userId, token: `@${names[userId] ?? ''}` }))
    .filter(target => target.token.length > 1)
    .sort((left, right) => right.token.length - left.token.length)
  if (!content) {
    return []
  }
  if (!targets.length) {
    return [
      { text: content },
    ]
  }

  const segments: ChatTextSegment[] = []
  let plainStart = 0
  // 从每个 @ 起比对：对上了，先落下它前面攒的普通文字，再落这一段可点的
  let cursor = content.indexOf('@')
  while (cursor !== -1) {
    const at = cursor
    const hit = targets.find(target => content.startsWith(target.token, at))
    if (hit) {
      if (at > plainStart) {
        segments.push({
          text: content.slice(plainStart, at),
        })
      }
      segments.push({ text: hit.token, userId: hit.userId })
      plainStart = at + hit.token.length
    }
    cursor = content.indexOf('@', hit
      ? plainStart
      : at + 1)
  }
  // 最后一个提及之后剩下的文字
  if (plainStart < content.length) {
    segments.push({
      text: content.slice(plainStart),
    })
  }
  return segments
}

/** 文件大小：B/KB/MB/GB（保留一位小数） */
export function formatFileSize(bytes?: null | number): string {
  // NaN / ±Infinity 也算无效输入：后端字段缺失被 Number() 化即为 NaN，
  // 不挡住会一路渲染成 "NaN KB" / "Infinity TB" 摆到界面上
  if (bytes == null || !Number.isFinite(bytes) || bytes < 0) {
    return ''
  }
  if (bytes < 1024) {
    return `${bytes} B`
  }
  const units = ['KB', 'MB', 'GB', 'TB']
  let value = bytes / 1024
  let unitIndex = 0
  while (value >= 1024 && unitIndex < units.length - 1) {
    value /= 1024
    unitIndex += 1
  }
  return `${value.toFixed(1)} ${units[unitIndex]}`
}
