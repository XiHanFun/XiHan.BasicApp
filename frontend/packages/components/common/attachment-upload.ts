/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { MaybeRefOrGetter } from 'vue'
import { computed, ref, toValue } from 'vue'

/** 已经传上去的一个附件 */
export interface UploadedAttachment {
  fileId: string
  fileName: string
  fileSize: number
  contentType: string
}

/** 往哪个来源传、最多传几个，以及怎么传 */
export interface AttachmentUploadOptions {
  /** 在文件包里的来源，可传的类型按它的白名单 */
  source: string
  /** 最多几个 */
  max: MaybeRefOrGetter<number>
  /** 一个文件的大小上限（字节），不填只按文件包的上限 */
  maxBytes?: number
  /** 传一个文件，返回传好的附件 */
  upload: (file: File, onProgress?: (percent: number) => void, signal?: AbortSignal) => Promise<UploadedAttachment>
}

/**
 * 一次提交里已上传的附件：传完只记在这里，提交之后才归业务对象；换一次提交时 clear
 * @param options 来源、上限与上传方法
 */
export function useAttachmentUpload(options: AttachmentUploadOptions) {
  const items = ref<UploadedAttachment[]>([])
  const uploading = ref(0)
  /** 换一次提交就加一：晚到的不落进下一次 */
  let round = 0
  const max = computed(() => toValue(options.max))
  const full = computed(() => items.value.length + uploading.value >= max.value)
  const ids = computed(() => items.value.map(item => item.fileId))

  /** 上传一个；失败原样抛出，由页面提示 */
  async function add(file: File, onProgress?: (percent: number) => void, signal?: AbortSignal): Promise<void> {
    const current = round
    uploading.value += 1
    try {
      const uploaded = await options.upload(file, onProgress, signal)
      if (current === round)
        items.value.push(uploaded)
    }
    finally {
      if (current === round)
        uploading.value -= 1
    }
  }

  /** 从这次提交里拿掉一个 */
  function remove(fileId: string): void {
    items.value = items.value.filter(item => item.fileId !== fileId)
  }

  /** 清空，换下一次提交；还在传的传完也不再计入 */
  function clear(): void {
    round += 1
    items.value = []
    uploading.value = 0
  }

  return {
    source: options.source,
    maxBytes: options.maxBytes,
    max,
    items,
    uploading,
    full,
    ids,
    add,
    remove,
    clear,
  }
}

/** useAttachmentUpload 的返回值，交给 XAttachmentUpload */
export type AttachmentUpload = ReturnType<typeof useAttachmentUpload>
