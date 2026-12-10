/**
 * api.ts：聊天 API 契约到生成的操作客户端的映射
 *
 * 职责边界：锁定这几处——批量操作的逐项失败要抛出（不当成功吞掉）、置顶与免打扰传新值、
 * 转发走服务端、选人与部门树的字段换算、附件先按聊天的白名单预检再秒传再普通上传、附件地址按会话签出且原样使用、通话的六个操作
 * 网络层用 configureRequest 换掉 fetch，普通上传（XMLHttpRequest）替身掉 uploadForm
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { CHAT_ATTACHMENT_UPLOAD_PATH, createChatApi } from '@/modules/chat/api'
import { UploadRejectedError } from '~/files'
import { configureRequest } from '~/request'

const upload = vi.hoisted(() => ({
  calls: [] as { path: string, fileName: string | null }[],
  result: {
    attachment: {
      fileId: 'f-up',
      fileName: 'a.png',
      fileSize: 3,
      contentType: 'image/png',
    },
  } as unknown,
}))

// 规则怎么核对由 ~/files 的用例覆盖，这里只看附件按聊天来源核对、核对不过不发请求
const precheck = vi.hoisted(() => vi.fn())

vi.mock('~/files', async importOriginal => ({
  ...await importOriginal<typeof import('~/files')>(),
  assertUploadAllowed: precheck,
}))

vi.mock('~/request', async importOriginal => ({
  ...await importOriginal<typeof import('~/request')>(),
  uploadForm: (path: string, form: FormData, options?: { onProgress?: (percent: number) => void }) => {
    const file = form.get('file')
    upload.calls.push({
      path,
      fileName: file instanceof File
        ? file.name
        : null,
    })
    options?.onProgress?.(100)
    return Promise.resolve(upload.result)
  },
}))

interface Call { method: string, url: string, body: unknown }

function json(status: number, body: object, contentType = 'application/json'): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': contentType },
  })
}

function record(respond: (call: Call) => Response, baseUrl = ''): Call[] {
  const calls: Call[] = []
  configureRequest({
    baseUrl,
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      const call = {
        method: init?.method ?? 'GET',
        url: String(url),
        body: init?.body
          ? JSON.parse(String(init.body))
          : undefined,
      }
      calls.push(call)
      return respond(call)
    }) as unknown as typeof fetch,
  })
  return calls
}

beforeEach(() => {
  precheck.mockReset()
  precheck.mockResolvedValue(undefined)
  upload.calls = []
  upload.result = {
    attachment: {
      fileId: 'f-up',
      fileName: 'a.png',
      fileSize: 3,
      contentType: 'image/png',
    },
  }
})

afterEach(() => {
  configureRequest({ baseUrl: '' })
})

describe('批量操作的逐项失败', () => {
  it('移出成员走批量接口，被逐项拒绝时带着原因抛出', async () => {
    const calls = record(() => json(200, {
      succeeded: [],
      failed: [
        { id: 'u-2', code: 'CHAT_DENIED_004', message: 'CHAT_DENIED_004 的原因' },
      ],
    }))

    await expect(createChatApi().removeMember('c-1', 'u-2')).rejects.toThrow('CHAT_DENIED_004 的原因')
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/chat-conversations:remove-members',
      body: {
        conversationId: 'c-1',
        userIds: ['u-2'],
      },
    })
  })

  it('禁言单个成员也是批量接口，成功时不抛', async () => {
    const calls = record(() => json(200, {
      succeeded: ['u-2'],
      failed: [],
    }))

    await createChatApi().setMemberSilence('c-1', 'u-2', true)

    expect(calls[0]).toMatchObject({
      url: '/api/chat-conversations:silence-members',
      body: {
        conversationId: 'c-1',
        userIds: ['u-2'],
        isSilenced: true,
      },
    })
  })

  it('退群与解散只带会话；解散被拒绝时带着服务端的原因抛出', async () => {
    const calls = record(call => (call.url.endsWith(':dissolve') && (call.body as { conversationId: string }).conversationId === 'c-2'
      ? json(403, { code: 'CHAT_DENIED_003', detail: 'Only the owner can do this.' })
      : json(200, { conversationId: 'c-1' })))
    const api = createChatApi()

    await api.leaveConversation('c-1')
    await api.dissolveConversation('c-1')
    await expect(api.dissolveConversation('c-2')).rejects.toMatchObject({ code: 'CHAT_DENIED_003' })

    expect(calls.map(call => [call.method, call.url, call.body])).toEqual([
      [
        'POST',
        '/api/chat-conversations:leave',
        { conversationId: 'c-1' },
      ],
      [
        'POST',
        '/api/chat-conversations:dissolve',
        { conversationId: 'c-1' },
      ],
      [
        'POST',
        '/api/chat-conversations:dissolve',
        { conversationId: 'c-2' },
      ],
    ])
  })

  it('转发是服务端操作：目标会话逐项失败时抛出', async () => {
    const calls = record(() => json(200, {
      succeeded: [],
      failed: [
        { id: 'c-9', code: 'CHAT_NOTFOUND_001', message: 'CHAT_NOTFOUND_001 的原因' },
      ],
    }))

    await expect(createChatApi().forwardMessages(['m-1'], ['c-9'])).rejects.toThrow('CHAT_NOTFOUND_001 的原因')
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/chat-messages:forward',
      body: {
        messageIds: ['m-1'],
        conversationIds: ['c-9'],
        merge: false,
      },
    })
  })

  it('转发可以带多条，merge 为真即合并成一条聊天记录', async () => {
    const calls = record(() => json(200, {
      succeeded: ['c-2'],
      failed: [],
    }))

    await createChatApi().forwardMessages(['m-1', 'm-2'], ['c-2'], true)

    expect(calls[0]?.body).toEqual({
      messageIds: ['m-1', 'm-2'],
      conversationIds: ['c-2'],
      merge: true,
    })
  })
})

describe('个人开关与查询', () => {
  it('置顶、免打扰与隐藏传新值（不是切换），返回生效后的状态', async () => {
    const calls = record((call) => {
      const body = call.body as { isPinned?: boolean, isMuted?: boolean, isHidden?: boolean }
      return json(200, { isOn: body.isPinned ?? body.isMuted ?? body.isHidden })
    })
    const api = createChatApi()

    await expect(api.setConversationPinned('c-1', true)).resolves.toEqual({ isOn: true })
    await expect(api.setConversationMuted('c-1', false)).resolves.toEqual({ isOn: false })
    await expect(api.setConversationHidden('c-1', true)).resolves.toEqual({ isOn: true })
    expect(calls.map(call => [call.url, call.body])).toEqual([
      [
        '/api/chat-conversations:pin',
        { conversationId: 'c-1', isPinned: true },
      ],
      [
        '/api/chat-conversations:mute',
        { conversationId: 'c-1', isMuted: false },
      ],
      [
        '/api/chat-conversations:hide',
        { conversationId: 'c-1', isHidden: true },
      ],
    ])
  })

  it('历史走只读 GET，游标与条数进查询串；列表类响应取 items', async () => {
    const calls = record(call => (call.url.includes('history')
      ? json(200, { items: [], hasMore: true })
      : json(200, {
          items: [
            { conversationId: 'c-1' },
          ],
        })))
    const api = createChatApi()

    await expect(api.messageHistory({ conversationId: 'c-1', beforeMessageId: 'm-5', take: 30 })).resolves.toEqual({ items: [], hasMore: true })
    await expect(api.myConversations()).resolves.toEqual([
      { conversationId: 'c-1' },
    ])
    expect(calls[0]).toMatchObject({ method: 'GET', url: '/api/chat-messages:history?conversationId=c-1&beforeMessageId=m-5&take=30' })
    expect(calls[1]).toMatchObject({ method: 'GET', url: '/api/chat-conversations:mine' })
  })

  it('已读上报不给消息即读到最新', async () => {
    const calls = record(() => json(200, { userId: 'me', lastReadMessageId: null, lastReadSeq: 0 }))

    await createChatApi().markRead('c-1')

    expect(calls[0]).toMatchObject({
      url: '/api/chat-conversations:mark-read',
      body: { conversationId: 'c-1', upToMessageId: null },
    })
  })

  it('选人：原样交回一页候选；空白关键字不进查询串，部门与分页照带', async () => {
    const page = {
      items: [
        {
          userId: 'u-1',
          userName: 'alice',
          displayName: 'Alice',
          avatarFileId: 'f-a',
          departmentName: 'R&D',
        },
      ],
      hasMore: true,
    }
    const calls = record(() => json(200, page))

    await expect(createChatApi().userOptions({
      keyword: '  ',
      departmentId: 'd-1',
      skip: 30,
      limit: 30,
    })).resolves.toEqual(page)
    expect(calls[0]?.url).toBe('/api/chat-conversations:user-options?departmentId=d-1&skip=30&limit=30')

    await createChatApi().userOptions({ keyword: ' ali ', limit: 30 })
    expect(calls[1]?.url).toBe('/api/chat-conversations:user-options?keyword=ali&limit=30')
  })

  it('部门树：没有下级的节点 children 为空，不出空数组的展开箭头', async () => {
    record(() => json(200, {
      items: [
        {
          departmentId: 'd-1',
          departmentName: '研发',
          children: [
            { departmentId: 'd-2', departmentName: '前端', children: [] },
          ],
        },
      ],
    }))

    await expect(createChatApi().departmentTree()).resolves.toEqual([
      {
        departmentId: 'd-1',
        departmentName: '研发',
        children: [
          { departmentId: 'd-2', departmentName: '前端', children: null },
        ],
      },
    ])
  })
})

describe('附件', () => {
  it('秒传命中直接得到附件，不再普通上传', async () => {
    const calls = record(() => json(200, {
      attachment: {
        fileId: 'f-fast',
        fileName: 'a.png',
        fileSize: 3,
        contentType: 'image/png',
      },
    }))
    const progress: number[] = []

    const result = await createChatApi().uploadAttachment(new File(['abc'], 'a.png', { type: 'image/png' }), percent => progress.push(percent))

    expect(result).toEqual({ fileId: 'f-fast', fileName: 'a.png', fileSize: 3 })
    expect(progress).toEqual([100])
    expect(upload.calls).toEqual([])
    // SHA-256('abc')
    expect(calls[0]).toMatchObject({
      url: '/api/chat-messages:fast-upload',
      body: {
        hash: 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad',
        size: 3,
        fileName: 'a.png',
        contentType: 'image/png',
      },
    })
  })

  it('秒传没命中或探测失败都回退普通上传（multipart 字段 file，聊天自己的端点）', async () => {
    record(() => json(200, { attachment: null }))
    await expect(createChatApi().uploadAttachment(new File(['abc'], 'a.png'))).resolves.toEqual({ fileId: 'f-up', fileName: 'a.png', fileSize: 3 })

    record(() => json(400, { code: 'CHAT_VALIDATION_001', status: 400, detail: 'bad hash' }, 'application/problem+json'))
    await expect(createChatApi().uploadAttachment(new File(['abc'], 'a.png'))).resolves.toMatchObject({ fileId: 'f-up' })

    expect(upload.calls).toEqual([
      { path: CHAT_ATTACHMENT_UPLOAD_PATH, fileName: 'a.png' },
      { path: CHAT_ATTACHMENT_UPLOAD_PATH, fileName: 'a.png' },
    ])
  })

  it('先按聊天来源的白名单预检，不合的直接抛出、不探测也不上传', async () => {
    const calls = record(() => json(200, { attachment: null }))
    precheck.mockRejectedValue(new UploadRejectedError('rejected'))
    const file = new File(['MZ'], 'setup.exe')

    await expect(createChatApi().uploadAttachment(file)).rejects.toThrow('rejected')

    expect(precheck).toHaveBeenCalledWith(file, { attachment: 'chat' })
    expect(calls).toEqual([])
    expect(upload.calls).toEqual([])
  })

  it('普通上传没给出附件时报错，而不是返回空附件', async () => {
    record(() => json(200, { attachment: null }))
    upload.result = { attachment: null }

    await expect(createChatApi().uploadAttachment(new File(['abc'], 'a.png'))).rejects.toThrow('no attachment')
  })

  it('附件地址按会话签出：相对地址补接口前缀，绝对地址原样使用、不再拼参数', async () => {
    const calls = record(call => json(200, {
      url: call.url.includes('download=true')
        ? 'https://oss.example/a.png?sig=1'
        : '/blobs/a.png?sig=1',
      expiresAt: '2026-11-01T01:00:00Z',
    }), '/base')
    const api = createChatApi()

    await expect(api.getFileUrl('c-1', 'f-1')).resolves.toEqual({ url: '/base/blobs/a.png?sig=1', expiresAt: '2026-11-01T01:00:00Z' })
    await expect(api.getFileUrl('c-1', 'f-1', true)).resolves.toMatchObject({ url: 'https://oss.example/a.png?sig=1' })
    expect(calls.map(call => call.url)).toEqual([
      '/base/api/chat-messages:presign?conversationId=c-1&fileId=f-1&download=false',
      '/base/api/chat-messages:presign?conversationId=c-1&fileId=f-1&download=true',
    ])
  })
})

describe('跨会话搜索、图片与文件、资料', () => {
  it('跨会话搜索带关键字与偏移；图片与文件按会话与类别取；资料按用户取', async () => {
    const calls = record(request => json(200, request.url.includes('user-profile')
      ? {
          userId: 'u-2',
          userName: 'bob',
          displayName: 'Bob',
          avatarFileId: null,
          departmentName: 'R&D',
          isOnline: true,
          commonGroups: [],
        }
      : { items: [], hasMore: false }))
    const api = createChatApi()

    await expect(api.searchAllMessages({ keyword: 'report', skip: 20, take: 20 })).resolves.toEqual({ items: [], hasMore: false })
    await api.conversationMedia({
      conversationId: 'c-1',
      kind: 'File',
      beforeMessageId: 'm-9',
      take: 30,
    })
    await expect(api.userProfile('u-2')).resolves.toMatchObject({ userName: 'bob', departmentName: 'R&D' })

    expect(calls.map(request => [request.method, request.url])).toEqual([
      ['GET', '/api/chat-messages:search-all?keyword=report&skip=20&take=20'],
      ['GET', '/api/chat-messages:media?conversationId=c-1&kind=File&beforeMessageId=m-9&take=30'],
      ['GET', '/api/chat-conversations:user-profile?userId=u-2'],
    ])
  })
})

describe('通话', () => {
  const call = {
    callId: 'k-1',
    conversationId: 'c-1',
    conversationType: 'Group',
    conversationName: 'Team',
    initiatorUserId: 'u-1',
    media: 'Video',
    status: 'Ringing',
    startedAt: '2026-11-14T08:00:00Z',
    ringExpiresAt: '2026-11-14T08:01:00Z',
    participants: [],
  }

  it('发起带会话与媒体，群里另带点名邀请的人；接听、拒绝、加入、挂断只带通话', async () => {
    const calls = record(() => json(200, call))
    const api = createChatApi()

    await expect(api.startCall('c-1', 'Video')).resolves.toMatchObject({ callId: 'k-1', media: 'Video' })
    await api.startCall('c-1', 'Voice', ['u-2', 'u-3'])
    await api.acceptCall('k-1')
    await api.rejectCall('k-1')
    await api.joinCall('k-1')
    await api.hangupCall('k-1')

    expect(calls).toEqual([
      {
        method: 'POST',
        url: '/api/chat-calls:start',
        body: { conversationId: 'c-1', media: 'Video' },
      },
      {
        method: 'POST',
        url: '/api/chat-calls:start',
        body: {
          conversationId: 'c-1',
          media: 'Voice',
          inviteeUserIds: ['u-2', 'u-3'],
        },
      },
      {
        method: 'POST',
        url: '/api/chat-calls:accept',
        body: { callId: 'k-1' },
      },
      {
        method: 'POST',
        url: '/api/chat-calls:reject',
        body: { callId: 'k-1' },
      },
      {
        method: 'POST',
        url: '/api/chat-calls:join',
        body: { callId: 'k-1' },
      },
      {
        method: 'POST',
        url: '/api/chat-calls:hangup',
        body: { callId: 'k-1' },
      },
    ])
  })

  it('当前通话原样带回通话与服务端的时间；穿透服务器只取那一组', async () => {
    const calls = record(request => json(200, request.url.endsWith(':active')
      ? { call, now: '2026-11-14T08:00:20Z' }
      : {
          iceServers: [
            {
              urls: ['stun:turn.example.com:3478'],
            },
          ],
          expiresAt: null,
        }))
    const api = createChatApi()

    await expect(api.activeCall()).resolves.toEqual({ call, now: '2026-11-14T08:00:20Z' })
    await expect(api.callIceServers()).resolves.toEqual([
      {
        urls: ['stun:turn.example.com:3478'],
      },
    ])
    expect(calls.map(request => [request.method, request.url])).toEqual([
      ['GET', '/api/chat-calls:active'],
      ['GET', '/api/chat-calls:ice-servers'],
    ])
  })

  it('会话里的通话按会话取，没有为空；通话的设置原样带回', async () => {
    const calls = record(request => json(200, request.url.includes(':ongoing')
      ? { call: null, now: '2026-11-14T08:00:20Z' }
      : { ringSeconds: 60, maxVoiceParticipants: 8, maxVideoParticipants: 6 }))
    const api = createChatApi()

    await expect(api.ongoingCall('c-1')).resolves.toEqual({ call: null, now: '2026-11-14T08:00:20Z' })
    await expect(api.callSettings()).resolves.toEqual({ ringSeconds: 60, maxVoiceParticipants: 8, maxVideoParticipants: 6 })
    expect(calls.map(request => [request.method, request.url])).toEqual([
      ['GET', '/api/chat-calls:ongoing?conversationId=c-1'],
      ['GET', '/api/chat-calls:settings'],
    ])
  })

  it('占线这类拒绝带着服务端的原因抛出', async () => {
    record(() => json(409, { code: 'CHAT_CONFLICT_003', detail: '对方正在通话中，稍后再试。' }, 'application/problem+json'))

    await expect(createChatApi().startCall('c-1', 'Voice')).rejects.toMatchObject({ code: 'CHAT_CONFLICT_003', detail: '对方正在通话中，稍后再试。' })
  })
})
