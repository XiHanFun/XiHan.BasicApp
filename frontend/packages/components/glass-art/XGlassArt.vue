<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { resolveMotionPreference } from '@xihan-ui/motion'
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useTheme } from '~/hooks'

/**
 * 玻璃动图（新版欢迎页的章节屏、关于页的产品卡片）：离线渲染的透明底 AVIF，按明暗各一套
 *
 * 先播一遍组装段，播完换成旋转段一直循环（两段在同一条时间线上连续渲出，前后接得上）；减少动态效果时放拼好后的静帧
 */
defineOptions({ name: 'XGlassArt' })

const props = defineProps<{
  dark: GlassClip
  light: GlassClip
}>()

interface GlassClip {
  /** 组装段：零件边转边飞入落位，只播一次 */
  intro: string
  /** 旋转段：拼好后匀速旋转，无缝循环 */
  loop: string
  /** 拼好后的静帧 */
  still: string
}

/** 组装段 72 帧、每秒 24 帧 */
const INTRO_MS = 3000
const FRAME_MS = 1000 / 24

/** 每个文件只下载一次 */
const blobs = new Map<string, Promise<Blob>>()

/** 下载一个文件；同一文件只下载一次，并发的共用同一次请求 */
function fetchBlob(url: string): Promise<Blob> {
  let blob = blobs.get(url)
  if (!blob) {
    blob = fetch(url).then((response) => {
      if (!response.ok)
        throw new Error(`${url}：HTTP ${response.status}`)
      return response.blob()
    })
    // 失败的不留在缓存里，下次播放重新下载
    blob.catch(() => blobs.delete(url))
    blobs.set(url, blob)
  }
  return blob
}

/** 先把图解码好，换上去时不闪空白 */
async function decode(url: string): Promise<void> {
  const image = new Image()
  image.src = url
  await image.decode()
}

const { isDark } = useTheme()
const reduced = ref(false)
const source = ref<string>()
/** 播放的序号：每播一遍加一，上一遍还没完成的步骤据此作废 */
let run = 0
let timer: ReturnType<typeof setTimeout> | undefined
let urls: string[] = []

/** 撤掉换段的计时，回收用过的对象地址 */
function release(): void {
  clearTimeout(timer)
  for (const url of urls)
    URL.revokeObjectURL(url)
  urls = []
}

/**
 * 取一个新的 blob 地址并解码好：浏览器把它当成一张新图，一显示就从第一帧播
 * （同一地址的动图在浏览器里共用一条播放进度，再次进入时会停在上回播到的地方）；这次播放已被取代时返回空
 */
async function prepare(url: string, current: number): Promise<string | undefined> {
  const blob = await fetchBlob(url)
  // 下载期间又重播或已卸载，这一遍不再继续
  if (current !== run)
    return undefined
  const objectUrl = URL.createObjectURL(blob)
  urls.push(objectUrl)
  await decode(objectUrl)
  return current === run
    ? objectUrl
    : undefined
}

/** 播一遍：先组装段，播完换成循环的旋转段；减少动态效果时只放静帧 */
async function play(): Promise<void> {
  const current = ++run
  release()
  const clip = isDark.value ? props.dark : props.light
  if (reduced.value) {
    source.value = clip.still
    return
  }
  // 两段同时下载，组装段一到就播，不等旋转段
  const loop = prepare(clip.loop, current)
  // 旋转段失败由下面的 await 抛出；先接住，免得组装段还在播就报未处理
  loop.catch(() => undefined)
  const introUrl = await prepare(clip.intro, current)
  if (!introUrl)
    return
  source.value = introUrl
  const shown = performance.now()
  const loopUrl = await loop
  if (!loopUrl)
    return
  // 提前一帧换：浏览器若不认「只播一次」而重播组装段，会闪一下空画面，早一帧只是少转 1.25°；
  // 旋转段到得晚就停在拼好的那一帧，到了再接着转
  const wait = Math.max(0, INTRO_MS - FRAME_MS - (performance.now() - shown))
  timer = setTimeout(() => {
    if (current === run)
      source.value = loopUrl
  }, wait)
}

/** 开始播放，失败只记日志 */
function start(): void {
  play().catch(error => console.error('[glass-art] 动图加载失败', error))
}

// 动效偏好只在挂载时读一次，读完再开播
onMounted(() => {
  reduced.value = resolveMotionPreference(document.documentElement) === 'reduce'
  start()
})

// 换明暗时用另一套从组装段重播
watch(isDark, start)

// 序号加一让在途的步骤作废，再回收地址
onBeforeUnmount(() => {
  run++
  release()
})
</script>

<template>
  <img v-if="source" class="chapter-art" :src="source" alt="" draggable="false">
</template>

<style scoped>
.chapter-art {
  display: block;
  inline-size: 100%;
  block-size: 100%;
  object-fit: contain;
  user-select: none;
}
</style>
