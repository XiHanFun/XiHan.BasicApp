<script setup lang="ts">
import { computed } from "vue";

const props = defineProps<{
  /** assets/preview 下的文件名，不带扩展名 */
  name: string;
  title: string;
  /** 独占一行 */
  wide?: boolean;
}>();

const images = import.meta.glob<string>("../../../../assets/preview/*.png", { eager: true, query: "?url", import: "default" });

const src = computed(() => images[`../../../../assets/preview/${props.name}.png`]);
</script>

<template>
  <figure class="preview-shot" :class="{ 'is-wide': wide }">
    <a :href="src" target="_blank" rel="noopener noreferrer">
      <img :src="src" :alt="title" width="3840" height="2160" loading="lazy" decoding="async" />
    </a>
    <figcaption>
      <strong>{{ title }}</strong>
      <slot />
    </figcaption>
  </figure>
</template>

<style scoped>
.preview-shot {
  margin: 0;
  min-width: 0;
}

.preview-shot.is-wide {
  grid-column: 1 / -1;
}

.preview-shot img {
  display: block;
  width: 100%;
  height: auto;
  border: 1px solid var(--vp-c-divider);
  border-radius: 8px;
}

.preview-shot figcaption {
  margin-top: 8px;
  text-align: center;
  font-size: 14px;
  line-height: 1.6;
  color: var(--vp-c-text-2);
}

.preview-shot figcaption strong {
  color: var(--vp-c-text-1);
}

.preview-shot figcaption :deep(p) {
  margin: 0;
  line-height: 1.6;
}
</style>
