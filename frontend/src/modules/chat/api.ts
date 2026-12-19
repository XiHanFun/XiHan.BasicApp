/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type {
  ChatApiContract,
  ChatAttachmentUploadResult,
  ChatDepartmentPickerNode,
} from './types'
import type { components } from '~/contracts'
import { chatCalls, chatConversations, chatMessages } from '~/contracts'
import { assertUploadAllowed } from '~/files'
import { endpointUrl, throwOnFailed, uploadForm } from '~/request'
import { canHashForFastUpload, sha256Hex } from '~/utils'

type ChatAttachmentResponse = components['schemas']['ChatAttachmentResponse']
type ChatAttachmentUploadResponse = components['schemas']['ChatAttachmentUploadResponse']
type ChatDepartmentNode = components['schemas']['ChatDepartmentNode']

/** 普通上传端点（multipart 字段 file，只要聊天的发送权限；不在操作路由表里） */
export const CHAT_ATTACHMENT_UPLOAD_PATH = '/api/chat-messages/attachments'

/** 聊天附件在文件包里的来源，上传按它的白名单核对（没另设的同通用） */
const CHAT_ATTACHMENT_SOURCE = 'chat'

/** 部门节点转成选人面板要的形状，没有下级的给空（null） */
function mapDepartment(node: ChatDepartmentNode): ChatDepartmentPickerNode {
  return {
    departmentId: node.departmentId,
    departmentName: node.departmentName,
    children: node.children.length > 0
      ? node.children.map(mapDepartment)
      : null,
  }
}

/** 上传与秒传的响应都收成界面要的三项：文件 ID、文件名、大小 */
function toUploadResult(attachment: ChatAttachmentResponse): ChatAttachmentUploadResult {
  return { fileId: attachment.fileId, fileName: attachment.fileName, fileSize: attachment.fileSize }
}

/**
 * 用生成的操作客户端组装聊天 API 契约
 * 移出与禁言是批量操作，逐项失败的抛出
 * 附件只走聊天自己的上传、秒传与签名（方案 H2：附件以会话为访问范围，不要通用文件权限）
 */
export function createChatApi(): ChatApiContract {
  return {
    openSingleConversation: peerUserId => chatConversations.openSingle({ peerUserId }),
    createGroupConversation: (conversationName, memberUserIds) => chatConversations.createGroup({ conversationName, memberUserIds }),
    openDepartmentConversation: departmentId => chatConversations.openDepartment({ departmentId }),
    addMembers: async (conversationId, userIds) => throwOnFailed(await chatConversations.addMembers({ conversationId, userIds })),
    removeMember: async (conversationId, userId) => throwOnFailed(await chatConversations.removeMembers({
      conversationId,
      userIds: [userId],
    })),
    leaveConversation: async (conversationId) => {
      await chatConversations.leave({ conversationId })
    },
    dissolveConversation: async (conversationId) => {
      await chatConversations.dissolve({ conversationId })
    },
    sendMessage: input => chatMessages.send(input),
    recallMessage: async (messageId) => {
      await chatMessages.recall({ messageId })
    },
    markRead: async (conversationId, upToMessageId) => {
      await chatConversations.markRead({ conversationId, upToMessageId: upToMessageId ?? null })
    },
    editMessage: (messageId, content) => chatMessages.edit({ messageId, content }),
    toggleReaction: (messageId, emoji) => chatMessages.react({ messageId, emoji }),
    forwardMessages: async (messageIds, conversationIds, merge = false) => throwOnFailed(await chatMessages.forward({ messageIds, conversationIds, merge })),
    pinMessage: async (messageId) => {
      await chatMessages.pin({ messageId })
    },
    unpinMessage: async (messageId) => {
      await chatMessages.unpin({ messageId })
    },
    setConversationPinned: (conversationId, isPinned) => chatConversations.pin({ conversationId, isPinned }),
    setConversationMuted: (conversationId, isMuted) => chatConversations.mute({ conversationId, isMuted }),
    setConversationHidden: (conversationId, isHidden) => chatConversations.hide({ conversationId, isHidden }),
    updateConversationInfo: async (input) => {
      await chatConversations.updateInfo(input)
    },
    transferOwner: async (conversationId, newOwnerUserId) => {
      await chatConversations.transferOwner({ conversationId, newOwnerUserId })
    },
    setMemberSilence: async (conversationId, userId, isSilenced) => throwOnFailed(await chatConversations.silenceMembers({
      conversationId,
      userIds: [userId],
      isSilenced,
    })),
    setMemberRole: async (conversationId, userId, memberRole) => {
      await chatConversations.setMemberRole({ conversationId, userId, memberRole })
    },
    myConversations: async () => (await chatConversations.mine({})).items,
    messageHistory: query => chatMessages.history(query),
    searchMessages: query => chatMessages.search(query),
    searchAllMessages: query => chatMessages.searchAll(query),
    conversationMedia: query => chatMessages.media(query),
    userProfile: userId => chatConversations.userProfile({ userId }),
    members: async conversationId => (await chatConversations.members({ conversationId })).items,
    readPositions: async conversationId => (await chatConversations.readPositions({ conversationId })).items,
    pinnedMessages: async conversationId => (await chatMessages.pinned({ conversationId })).items,
    // 聊天专属选人端点（只要会话读权限）；空白关键字不发，免得查询串里带一段空格
    userOptions: query => chatConversations.userOptions({ ...query, keyword: query.keyword?.trim() || null }),
    // 聊天专属部门树：当前一侧启用的部门（平台侧没有部门）
    departmentTree: async () => (await chatConversations.departmentTree({})).items.map(mapDepartment),
    async uploadAttachment(file, onProgress) {
      // 类型与大小先在浏览器里核对，不合的直接给出原因、不发请求；后端照样核对
      await assertUploadAllowed(file, { attachment: CHAT_ATTACHMENT_SOURCE })
      // 秒传：同一侧已有内容相同的文件即直接得到附件；没命中、浏览器不支持或文件超大时走普通上传
      if (canHashForFastUpload(file)) {
        try {
          const fast = await chatMessages.fastUpload({
            hash: await sha256Hex(file),
            size: file.size,
            fileName: file.name,
            contentType: file.type || null,
          })
          if (fast.attachment) {
            onProgress?.(100)
            return toUploadResult(fast.attachment)
          }
        }
        catch {
          // 秒传只是探测：探测失败不阻断，照常走普通上传，普通上传的失败照常抛出
        }
      }
      const form = new FormData()
      form.append('file', file, file.name)
      const uploaded = await uploadForm<ChatAttachmentUploadResponse>(CHAT_ATTACHMENT_UPLOAD_PATH, form, { onProgress })
      if (!uploaded.attachment)
        throw new Error('chat-messages.upload returned no attachment')
      return toUploadResult(uploaded.attachment)
    },
    // 后端签发的地址原样使用（不能再拼参数）；相对地址补上接口前缀
    getFileUrl: async (conversationId, fileId, download = false) => {
      const signed = await chatMessages.presign({ conversationId, fileId, download })
      return {
        url: endpointUrl(signed.url),
        expiresAt: signed.expiresAt,
      }
    },
    startCall: (conversationId, media, inviteeUserIds) => chatCalls.start({ conversationId, media, inviteeUserIds }),
    acceptCall: callId => chatCalls.accept({ callId }),
    rejectCall: callId => chatCalls.reject({ callId }),
    joinCall: callId => chatCalls.join({ callId }),
    hangupCall: callId => chatCalls.hangup({ callId }),
    activeCall: () => chatCalls.active({}),
    ongoingCall: conversationId => chatCalls.ongoing({ conversationId }),
    callSettings: () => chatCalls.settings({}),
    callIceServers: async () => (await chatCalls.iceServers({})).iceServers,
  }
}
