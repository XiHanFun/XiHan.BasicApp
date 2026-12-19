/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { computed, onBeforeUnmount, ref } from 'vue'

/**
 * 语音录制（浏览器原生 MediaRecorder，不引第三方）
 *
 * 格式由浏览器决定：Chrome / Firefox 产出 audio/webm;codecs=opus，Safari 产出 audio/mp4
 * 不做转码，因此跨浏览器互通有限——Safari 放不了 webm/opus
 */

/** 录音时长上限（秒），与后端 MaxVoiceSeconds 对齐 */
export const MAX_VOICE_SECONDS = 60

/** 低于这个秒数视为误触，不产出结果 */
const MIN_VOICE_SECONDS = 1

/** 按优先级挑一个当前浏览器支持的容器 */
const PREFERRED_MIME_TYPES = [
  'audio/webm;codecs=opus',
  'audio/webm',
  'audio/mp4',
  'audio/ogg;codecs=opus',
]

export interface VoiceRecording {
  file: File
  /** 取整后的秒数，向上取整保证 1 秒以内的录音不显示成 0 */
  durationSeconds: number
}

/** 挑一个当前浏览器录得了的格式；都不支持为 undefined，由浏览器自己定 */
function pickMimeType(): string | undefined {
  if (typeof MediaRecorder === 'undefined') {
    return undefined
  }
  return PREFERRED_MIME_TYPES.find(type => MediaRecorder.isTypeSupported(type))
}

/** 录音文件的扩展名，随实际录出来的格式 */
function extensionOf(mimeType: string | undefined): string {
  if (!mimeType) {
    return 'webm'
  }
  if (mimeType.includes('mp4')) {
    return 'm4a'
  }
  if (mimeType.includes('ogg')) {
    return 'ogg'
  }
  return 'webm'
}

/** 录一段语音：start 开始，stop 停下取回结果，cancel 放弃；组件卸载时自动放弃 */
export function useVoiceRecorder() {
  const recording = ref(false)
  /** 正在要麦克风（第一次用时浏览器会弹窗等用户点），还没开始录 */
  const starting = ref(false)
  const elapsed = ref(0)
  /** 浏览器是否具备录音能力（无 MediaRecorder 或非安全上下文时为 false） */
  const supported = computed(() =>
    typeof MediaRecorder !== 'undefined' && !!navigator.mediaDevices?.getUserMedia)

  let recorder: MediaRecorder | null = null
  let stream: MediaStream | null = null
  let chunks: Blob[] = []
  let tickTimer: ReturnType<typeof setInterval> | null = null
  let startedAt = 0
  let autoStopTimer: ReturnType<typeof setTimeout> | null = null
  let resolveResult: ((value: VoiceRecording | null) => void) | null = null
  /** 第几次要麦克风：等待途中放弃的那次，拿到麦克风也不再录 */
  let attempt = 0
  /** 到上限自动停下来、但调用方还没来取的结果（按住不放录满 60 秒的情形） */
  let finishedResult: VoiceRecording | null = null

  /** 收尾：停掉计时与自动停止、放掉麦克风，状态回到没在录 */
  function cleanup(): void {
    if (tickTimer) {
      clearInterval(tickTimer)
      tickTimer = null
    }
    if (autoStopTimer) {
      clearTimeout(autoStopTimer)
      autoStopTimer = null
    }
    // 停掉轨道，浏览器的「正在使用麦克风」才会消失
    stream?.getTracks().forEach(track => track.stop())
    stream = null
    recorder = null
    chunks = []
    recording.value = false
    elapsed.value = 0
  }

  /**
   * 要到麦克风；等待途中放弃了的为 null，刚拿到的麦克风当场放掉
   */
  async function requestStream(): Promise<MediaStream | null> {
    const current = ++attempt
    starting.value = true
    try {
      const granted = await navigator.mediaDevices.getUserMedia({ audio: true })
      if (current === attempt) {
        return granted
      }
      granted.getTracks().forEach(track => track.stop())
      return null
    }
    catch (error) {
      // 已经放弃的那次被拒绝也不再报
      if (current === attempt) {
        throw error
      }
      return null
    }
    finally {
      if (current === attempt) {
        starting.value = false
      }
    }
  }

  /**
   * 开始录音。麦克风被拒绝或不支持时抛出，调用方负责提示；等麦克风途中 cancel() 了就不录
   */
  async function start(): Promise<void> {
    if (recording.value || starting.value || !supported.value) {
      return
    }
    const granted = await requestStream()
    if (!granted) {
      return
    }
    stream = granted
    // 上一段录满后没人来取的不再留着
    finishedResult = null
    const mimeType = pickMimeType()
    recorder = new MediaRecorder(stream, mimeType
      ? { mimeType }
      : undefined)
    chunks = []
    startedAt = Date.now()

    recorder.ondataavailable = (event) => {
      if (event.data.size > 0) {
        chunks.push(event.data)
      }
    }
    // 停下之后（松手或到上限）把收到的数据合成一段结果
    recorder.onstop = () => {
      const seconds = Math.ceil((Date.now() - startedAt) / 1000)
      const type = recorder?.mimeType || mimeType || 'audio/webm'
      const blob = new Blob(chunks, { type })
      const done = resolveResult
      resolveResult = null
      cleanup()
      // 太短当误触丢弃；blob 为空说明浏览器没吐出数据，同样按失败处理
      const result: VoiceRecording | null = seconds < MIN_VOICE_SECONDS || blob.size === 0
        ? null
        : {
            file: new File([blob], `voice-${startedAt}.${extensionOf(type)}`, { type }),
            durationSeconds: Math.min(seconds, MAX_VOICE_SECONDS),
          }
      // 有人在等 stop() 的结果：直接交给他
      if (done) {
        done(result)
        return
      }
      // 到上限自动停的：调用方还按着没松手，先存住，等它 stop() 时取走
      finishedResult = result
    }

    recorder.start()
    recording.value = true
    tickTimer = setInterval(() => {
      elapsed.value = Math.floor((Date.now() - startedAt) / 1000)
    }, 200)
    // 到上限自动停：录到 60 秒仍不松手时直接出结果，而不是继续录成超长文件
    autoStopTimer = setTimeout(() => {
      if (recorder?.state === 'recording')
        recorder.stop()
    }, MAX_VOICE_SECONDS * 1000)
  }

  /**
   * 停止并取回录音；时长不足或无数据时返回 null
   */
  function stop(): Promise<VoiceRecording | null> {
    if (!recorder || recorder.state !== 'recording') {
      // 已经自动停过则把存住的结果交出去，否则录满 60 秒的那条会凭空消失
      const parked = finishedResult
      finishedResult = null
      cleanup()
      return Promise.resolve(parked)
    }
    return new Promise<VoiceRecording | null>((resolve) => {
      resolveResult = resolve
      recorder?.stop()
    })
  }

  /** 放弃本次录音（松手前移出按钮等） */
  function cancel(): void {
    // 有人在等 stop() 的结果也要给个交代：最后交 null，不让他一直等
    const done = resolveResult
    resolveResult = null
    finishedResult = null
    // 还在等麦克风的那次作废
    attempt++
    starting.value = false
    if (recorder?.state === 'recording') {
      // 先摘掉 onstop 再停：放弃的录音不产出结果
      recorder.onstop = null
      recorder.stop()
    }
    cleanup()
    done?.(null)
  }

  // 组件卸载：没录完的放弃，麦克风放掉
  onBeforeUnmount(cancel)

  return {
    supported,
    recording,
    starting,
    elapsed,
    start,
    stop,
    cancel,
  }
}
