<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="同一条活动的三种呈现：胶囊一直在；有正文或内容块的新消息自动展成卡片片刻；面板由用户打开，列出全部活动" :min-width="600">
    <div class="xd-row">
      <div class="xd-node is-brand">
        <strong>胶囊</strong>
        <small>一直在：最新的消息，没有消息时是最近的进行中或常驻状态</small>
        <small>左 <code>leading</code> · 中间标题 · 右 <code>trailing</code></small>
      </div>
      <div class="xd-arrow is-brand" />
      <div class="xd-node">
        <strong>卡片</strong>
        <small>新消息带 <code>detail</code> 或 <code>blocks</code>（或 <code>alert: true</code>）时自动展开，约 2.6 秒后收回；鼠标停在上面不收</small>
      </div>
      <div class="xd-arrow" />
      <div class="xd-node is-green">
        <strong>面板</strong>
        <small>鼠标停在胶囊上展开、移开收起；触屏点按，键盘聚焦后 Enter</small>
        <small>Esc、点外部、Tab 出岛即收起</small>
      </div>
    </div>
  </DiagramFrame>
</template>
