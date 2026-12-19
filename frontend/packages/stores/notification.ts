/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { NotificationContentFormat, NotificationStatus, NotificationType } from '~/types/enums'
import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { NotificationStatus as NotificationStatusEnum } from '~/types/enums'

export interface NotificationItem {
  basicId: string
  title: string
  content?: string
  contentFormat?: NotificationContentFormat
  notificationType: NotificationType
  notificationStatus: NotificationStatus
  sendTime: string
  readTime?: string
  confirmTime?: string
  isGlobal?: boolean
  needConfirm?: boolean
  icon?: string
  link?: string
}

/** 通知是否需要关注：未读，或需要确认但尚未确认 */
function needsAttention(n: NotificationItem): boolean {
  if (n.notificationStatus === NotificationStatusEnum.Unread)
    return true
  return Boolean(n.needConfirm) && !n.confirmTime
}

/**
 * 通知状态 store —— 仅维护头部铃铛需要的轻量数据，
 * 管理页面的 CRUD 仍走 notificationApi
 */
export const useNotificationStore = defineStore('notification', () => {
  const items = ref<NotificationItem[]>([])
  const loading = ref(false)

  // 需要关注的数量（未读 + 需确认未确认），用于铃铛徽章
  const unreadCount = computed(() =>
    items.value.filter(needsAttention).length,
  )

  // 站内信：全部通知；提及我：非全局通知（指定接收人的）
  const allItems = computed(() => items.value)
  const mentionedItems = computed(() =>
    items.value.filter(n => n.isGlobal === false),
  )

  const unreadAll = computed(() =>
    allItems.value.filter(needsAttention),
  )
  const unreadMentioned = computed(() =>
    mentionedItems.value.filter(needsAttention),
  )

  /** 换上新取到的通知列表 */
  function setItems(list: NotificationItem[]) {
    items.value = list
  }

  /** 本地把一条记成已读；要确认而没确认的仍算需要关注 */
  function markItemRead(id: string) {
    const item = items.value.find(n => n.basicId === id)
    if (item) {
      item.notificationStatus = NotificationStatusEnum.Read
      item.readTime = new Date().toISOString()
    }
  }

  /** 本地把一条记成已确认，没读过的同时算已读 */
  function markItemConfirmed(id: string) {
    const item = items.value.find(n => n.basicId === id)
    if (item) {
      item.notificationStatus = NotificationStatusEnum.Read
      item.readTime = item.readTime ?? new Date().toISOString()
      item.confirmTime = new Date().toISOString()
    }
  }

  /** 本地把未读的全部记成已读；要确认的不会因此算确认过 */
  function markAllRead() {
    items.value.forEach((n) => {
      if (n.notificationStatus === NotificationStatusEnum.Unread) {
        n.notificationStatus = NotificationStatusEnum.Read
        n.readTime = new Date().toISOString()
      }
    })
  }

  /** 新通知放到最前 */
  function prependItem(item: NotificationItem) {
    items.value.unshift(item)
  }

  /** 清空列表与加载态 */
  function $reset() {
    items.value = []
    loading.value = false
  }

  return {
    items,
    loading,
    unreadCount,
    allItems,
    mentionedItems,
    unreadAll,
    unreadMentioned,
    setItems,
    markItemRead,
    markItemConfirmed,
    markAllRead,
    prependItem,
    $reset,
  }
})
