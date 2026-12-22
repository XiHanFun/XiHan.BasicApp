<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="AI 工具在仓库里改代码的一轮：先读规范与技能，再按契约改后端与前端，最后由编译器、架构测试与前端门禁检查" :min-width="720">
    <div class="xd-layer">
      <div class="xd-layer-label">开始前<small>读规范</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand">
          <strong>AGENTS.md</strong>
          <small>约定、命令、架构约束与禁止事项；CLAUDE.md 链接到它</small>
        </div>
        <div class="xd-arrow" />
        <div class="xd-node">
          <strong>按任务加载技能</strong>
          <small><code>backend-development</code>、<code>frontend-development</code>、<code>fullstack-contracts</code></small>
        </div>
        <div class="xd-arrow" />
        <div class="xd-node">
          <strong>读目标包</strong>
          <small><code>&lt;包&gt;Feature.cs</code>、相邻操作、<code>Queries/</code>、测试与配置</small>
        </div>
      </div>
    </div>

    <div class="xd-arrow is-down" />

    <div class="xd-layer">
      <div class="xd-layer-label">动手<small>后端是契约真源</small></div>
      <div class="xd-row">
        <div class="xd-node">
          <strong>后端</strong>
          <small>操作类、<code>Expose</code>、权限码、10 个区域的文案</small>
        </div>
        <div class="xd-arrow" />
        <div class="xd-node is-brand">
          <strong>契约</strong>
          <small><code>contracts export</code> → <code>pnpm gen:contracts</code></small>
        </div>
        <div class="xd-arrow" />
        <div class="xd-node">
          <strong>前端</strong>
          <small>模块页面、<code>SchemaPage</code>、从 <code>~/contracts</code> 调用</small>
        </div>
      </div>
    </div>

    <div class="xd-arrow is-down" />

    <div class="xd-layer">
      <div class="xd-layer-label">收尾<small>门禁说了算</small></div>
      <div class="xd-row">
        <div class="xd-node is-green">
          <strong>后端门禁</strong>
          <small>Release 构建 0 警告（含 <code>XHG004</code>）、架构测试与集成测试</small>
        </div>
        <div class="xd-arrow" />
        <div class="xd-node is-green">
          <strong>前端门禁</strong>
          <small><code>pnpm test &lt;包&gt;</code>、<code>pnpm check</code>、<code>pnpm build</code></small>
        </div>
        <div class="xd-arrow" />
        <div class="xd-node">
          <strong>提交</strong>
          <small>生成物与后端改动同一提交，提交信息用 <code>commit-msg</code> 技能</small>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>
