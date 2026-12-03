<script setup lang="ts">
// 配图外框：统一的边框、窄屏横向滚动与图注；图本身放进默认插槽
const props = defineProps<{
  /** 图下方的一句图注，同时作为滚动区的可及名 */
  caption: string;
  /** 画布最小宽度（px），窄于它时横向滚动，避免 SVG 缩到文字看不清 */
  minWidth?: number;
}>();
</script>

<template>
  <figure class="xd">
    <div class="xd-scroll" tabindex="0" role="group" :aria-label="props.caption">
      <div class="xd-canvas" :style="props.minWidth ? { minWidth: `${props.minWidth}px` } : undefined">
        <slot />
      </div>
    </div>
    <figcaption class="xd-caption">{{ props.caption }}</figcaption>
  </figure>
</template>
