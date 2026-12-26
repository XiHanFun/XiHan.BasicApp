<script setup lang="ts">
import { stages } from "../../sidebar";

// 首页的文档地图：与侧栏同一份清单，一屏看到全部文章
</script>

<template>
  <section class="doc-map" aria-labelledby="doc-map-title">
    <h2 id="doc-map-title">文档地图</h2>
    <p class="doc-map-lead">按顺序读，是从零到独立负责一个项目；带着问题来，直接找到那一篇。</p>
    <div v-for="stage in stages" :key="stage.dir" class="doc-map-stage">
      <h3>
        {{ stage.text }}<small>{{ stage.hint }}</small>
      </h3>
      <div class="doc-map-groups">
        <div v-for="(group, index) in stage.groups" :key="index" class="doc-map-group">
          <h4 v-if="group.text">{{ group.text }}</h4>
          <ul>
            <li v-for="article in group.items" :key="article.link">
              <a :href="article.link">{{ article.text }}</a>
              <span v-if="article.tag" class="doc-tag">{{ article.tag }}</span>
            </li>
          </ul>
        </div>
      </div>
    </div>
  </section>
</template>

<style scoped>
.doc-map {
  max-width: 1152px;
  margin: 80px auto 0;
  padding: 0 24px;
}

.doc-map h2 {
  margin: 0;
  font-size: 28px;
  font-weight: 700;
  line-height: 1.3;
  text-align: center;
}

.doc-map-lead {
  margin: 12px 0 32px;
  text-align: center;
  color: var(--vp-c-text-2);
}

/* 每个阶段一行：左边是阶段名，右边是它的文章 */
.doc-map-stage {
  display: grid;
  grid-template-columns: 148px 1fr;
  gap: 24px;
  padding: 24px 0;
  border-top: 1px solid var(--vp-c-divider);
}

.doc-map-stage h3 {
  margin: 0;
  font-size: 18px;
  font-weight: 600;
  line-height: 28px;
}

.doc-map-stage h3 small {
  display: block;
  font-size: 13px;
  font-weight: 400;
  line-height: 20px;
  color: var(--vp-c-text-2);
}

.doc-map-group + .doc-map-group {
  margin-top: 16px;
}

.doc-map-group h4 {
  margin: 0 0 4px;
  font-size: 13px;
  font-weight: 600;
  line-height: 24px;
  color: var(--vp-c-text-2);
}

.doc-map-group ul {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(220px, 1fr));
  gap: 4px 16px;
  margin: 0;
  padding: 0;
  list-style: none;
}

.doc-map-group li {
  margin: 0;
  font-size: 15px;
  line-height: 28px;
}

.doc-map-group a {
  font-weight: 400;
  text-decoration: none;
  color: var(--vp-c-text-1);
  transition: color 0.25s;
}

.doc-map-group a:hover {
  color: var(--vp-c-brand-1);
}

@media (max-width: 640px) {
  .doc-map {
    margin-top: 56px;
  }

  .doc-map-stage {
    grid-template-columns: 1fr;
    gap: 12px;
  }

  .doc-map-group ul {
    grid-template-columns: repeat(auto-fill, minmax(160px, 1fr));
  }
}
</style>
