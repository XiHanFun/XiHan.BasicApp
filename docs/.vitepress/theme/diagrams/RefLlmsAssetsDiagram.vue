<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="机读资产与站点页面出自同一批 Markdown 源文件：构建结束时一次写出索引、全站正文、分册与每页一份 .md；开发服务器按需生成单页" :min-width="720">
    <div class="xd-layer">
      <div class="xd-layer-label">构建<small>pnpm build</small></div>
      <div class="xd-row">
        <div class="xd-node">
          <strong>源文件</strong>
          <small><code>docs/**/*.md</code>，与站点页面同一份</small>
        </div>
        <div class="xd-arrow" />
        <div class="xd-node is-brand">
          <strong>构建结束时写出</strong>
          <small>文档主题按 <code>config.ts</code> 的 <code>llms</code> 登记（站点地址、栏目、分册）生成</small>
        </div>
        <div class="xd-arrow" />
        <div class="xd-col ref-llms-out">
          <div class="xd-node is-green"><strong><code>llms.txt</code></strong><small>索引：每页的标题、地址与一句话摘要</small></div>
          <div class="xd-node is-green"><strong><code>llms-full.txt</code></strong><small>全站正文</small></div>
          <div class="xd-node is-green"><strong><code>llms-backend.txt</code> 等分册</strong><small>后端手册、前端手册、部署各一册</small></div>
          <div class="xd-node is-green"><strong>每页一份 <code>.md</code></strong><small>与页面同路径，如 <code>/api-guide.md</code></small></div>
        </div>
      </div>
    </div>

    <div class="xd-layer">
      <div class="xd-layer-label">开发<small>pnpm dev</small></div>
      <div class="xd-row">
        <div class="xd-node">
          <strong>开发服务器</strong>
          <small>请求 <code>/__markdown/&lt;源文件路径&gt;</code> 时现算，内容与构建出的单页 <code>.md</code> 相同</small>
        </div>
        <div class="xd-arrow" />
        <div class="xd-node is-muted">
          <strong>「取本页 Markdown」</strong>
          <small>正文上方的链接：构建产物里指向同路径的 <code>.md</code>，开发时指向 <code>/__markdown/</code></small>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.ref-llms-out {
  flex: 1.2 1 0;
  min-width: 0;
}
</style>
