<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { useIntersectionObserver } from '@vueuse/core'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { buildPath, getDetailScale, getLoaderConfig, getParticle, getRotation } from './math-curve-loaders'

/**
 * 加载动画：沿数学曲线运动的粒子，name 对应偏好设置里的加载动画
 *
 * 不在可视区时停帧；preview 用在偏好设置的选择器里，同时铺很多个，降配保证流畅
 */
defineOptions({ name: 'PageLoader' })

const props = withDefaults(defineProps<{
  /** 加载器标识（与偏好 loadingName 对应） */
  name?: string
  /** 像素尺寸 */
  size?: number
  /** 预览态：选择器中同时渲染多个，降配以保证流畅 */
  preview?: boolean
}>(), {
  name: 'lissajous-drift',
  size: 44,
  preview: false,
})

const config = computed(() => getLoaderConfig(props.name))

// 居中偏移：采样曲线包围盒中心，平移到 (50,50)，使各曲线（如心形波/心形线等非对称曲线）在卡片中上下左右居中
const centerOffset = computed(() => {
  const cfg = config.value
  let minX = Number.POSITIVE_INFINITY
  let maxX = Number.NEGATIVE_INFINITY
  let minY = Number.POSITIVE_INFINITY
  let maxY = Number.NEGATIVE_INFINITY
  const steps = 240
  for (let i = 0; i <= steps; i++) {
    const point = cfg.point(i / steps, 0.8)
    minX = Math.min(minX, point.x)
    maxX = Math.max(maxX, point.x)
    minY = Math.min(minY, point.y)
    maxY = Math.max(maxY, point.y)
  }
  return { dx: 50 - (minX + maxX) / 2, dy: 50 - (minY + maxY) / 2 }
})
// 预览态降低粒子数与路径采样（选择器一次渲染 20+ 个）；实际加载态全量还原
const particleCount = computed(() => props.preview
  ? Math.min(config.value.particleCount, 44)
  : config.value.particleCount)
const pathSteps = computed(() => props.preview ? 220 : 460)
const particleList = computed(() => Array.from({ length: particleCount.value }, (_, index) => index))

const svgEl = ref<SVGSVGElement | null>(null)
const groupEl = ref<SVGGElement | null>(null)
const pathEl = ref<SVGPathElement | null>(null)
let circleEls: SVGCircleElement[] = []

/** 收集各粒子的元素，逐帧直接改它们的属性 */
function collectCircle(el: unknown, index: number) {
  if (el) {
    circleEls[index] = el as SVGCircleElement
  }
}

let raf = 0
let startTime = 0
/** 只在看得见时逐帧推进：每帧要重算路径、改写几十个粒子的四个属性，看不见的那些白白占主线程 */
let inView = false

/** 画一帧：按已过的时间算出旋转、轨迹与各粒子的位置，再约下一帧 */
function frame(now: number) {
  const cfg = config.value
  const count = particleCount.value
  const time = now - startTime
  const progress = (time % cfg.durationMs) / cfg.durationMs
  const detailScale = getDetailScale(time, cfg, 0)
  const rotation = getRotation(time, cfg, 0)

  // 先把曲线挪到正中并转到位，再重画背景轨迹
  const offset = centerOffset.value
  groupEl.value?.setAttribute('transform', `translate(${offset.dx.toFixed(2)} ${offset.dy.toFixed(2)}) rotate(${rotation.toFixed(2)} 50 50)`)
  pathEl.value?.setAttribute('d', buildPath(cfg, detailScale, pathSteps.value))

  // 粒子逐个改位置、半径与透明度；元素还没渲染出来的跳过
  for (let index = 0; index < count; index++) {
    const node = circleEls[index]
    if (!node) {
      continue
    }
    const particle = getParticle(cfg, index, count, progress, detailScale)
    node.setAttribute('cx', particle.x.toFixed(2))
    node.setAttribute('cy', particle.y.toFixed(2))
    node.setAttribute('r', particle.radius.toFixed(2))
    node.setAttribute('opacity', particle.opacity.toFixed(3))
  }

  raf = requestAnimationFrame(frame)
}

/** 从头播：撤掉在途的那一帧，重新记起始时刻 */
function start() {
  cancelAnimationFrame(raf)
  startTime = typeof performance === 'undefined'
    ? 0
    : performance.now()
  raf = requestAnimationFrame(frame)
}

/** 停帧 */
function stop() {
  cancelAnimationFrame(raf)
  raf = 0
}

// 偏好抽屉里一排二十来个预览：藏在未选中的标签页里、或滚出抽屉可视区的，交叉观察报不可见即停帧，
// 再露出来从头播。环境没有 IntersectionObserver 时退回挂载即播
const { isSupported: observable } = useIntersectionObserver(svgEl, ([entry]) => {
  inView = entry?.isIntersecting ?? false
  if (inView) {
    start()
  }
  else {
    stop()
  }
})

// 换曲线后粒子数可能不同：旧元素作废，新的渲染出来再从头播
watch(() => props.name, () => {
  circleEls = []
  void nextTick(() => {
    if (inView || !observable.value) {
      start()
    }
  })
})

// 环境不支持交叉观察时没有谁来喊开始，挂载即播
onMounted(() => {
  if (!observable.value) {
    start()
  }
})
onBeforeUnmount(stop)
</script>

<template>
  <svg
    ref="svgEl"
    class="xh-page-loader"
    :style="{ width: `${size}px`, height: `${size}px` }"
    viewBox="0 0 100 100"
    fill="none"
    aria-hidden="true"
  >
    <g ref="groupEl">
      <path
        ref="pathEl"
        stroke="currentColor"
        :stroke-width="config.strokeWidth"
        stroke-linecap="round"
        stroke-linejoin="round"
        opacity="0.1"
      />
      <circle
        v-for="index in particleList"
        :key="index"
        :ref="(el) => collectCircle(el, index)"
        fill="currentColor"
      />
    </g>
  </svg>
</template>

<style scoped>
.xh-page-loader {
  color: var(--xh-fg-brand);
  overflow: visible;
}
</style>
