<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { ref, watch } from 'vue'

/**
 * 通话里一个人的声音：不显示的音频元素，画面关着、通话窗收拢时照样出声
 *
 * 每个人各一个：多人通话里谁的声音到了就放谁的；选了扬声器就都从它出
 */
defineOptions({ name: 'ChatCallAudio' })

const props = defineProps<{
  stream: MediaStream | null
  /** 输出设备；null 为系统缺省 */
  sinkId: null | string
}>()

const emit = defineEmits<{
  /** 换不到选的扬声器 */
  sinkError: [error: unknown]
}>()

const element = ref<HTMLAudioElement | null>(null)

// 元素挂上或声音换了：接到音频元素上放
watch([
  element,
  () => props.stream,
], ([audio, stream]) => {
  if (audio && audio.srcObject !== stream) {
    audio.srcObject = stream
  }
}, { flush: 'post' })

// 选了扬声器就切过去，换不到的报给上层；浏览器不支持选输出设备时不管
watch([
  element,
  () => props.sinkId,
], ([audio, sinkId], [, previous]) => {
  // 前后都是系统缺省：音频元素本来就从缺省设备出，不用切
  if (!audio || !('setSinkId' in audio) || (!sinkId && !previous)) {
    return
  }
  // 从选过的扬声器退回系统缺省：传空串切回去
  audio.setSinkId(sinkId ?? '').catch(error => emit('sinkError', error))
}, { flush: 'post' })
</script>

<template>
  <audio ref="element" autoplay />
</template>
