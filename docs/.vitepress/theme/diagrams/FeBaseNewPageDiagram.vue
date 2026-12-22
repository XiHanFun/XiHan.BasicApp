<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="新增一个页面：后端先定操作、权限码与页面登记，导出契约并生成契约层，前端按组件路径建页面，最后过门禁；这几处改动放进同一个提交" :min-width="720">
    <div class="xd-row fe-np">
      <div class="xd-group">
        <div class="xd-group-title">后端</div>
        <div class="xd-col">
          <div class="xd-node"><strong>操作与权限码</strong><small>Operations/、&lt;包&gt;Permissions</small></div>
          <div class="xd-node is-brand"><strong>页面登记</strong><small>&lt;包&gt;Pages：页面码、路由、文案键、读权限</small></div>
          <div class="xd-node"><strong>后端文案</strong><small>错误与消息键 × 10 区域</small></div>
        </div>
      </div>
      <div class="xd-arrow" />
      <div class="xd-group">
        <div class="xd-group-title">契约</div>
        <div class="xd-col">
          <div class="xd-node"><strong>导出</strong><small>contracts export → frontend/contracts</small></div>
          <div class="xd-node is-green"><strong>生成</strong><small>pnpm gen:contracts → packages/contracts</small></div>
        </div>
      </div>
      <div class="xd-arrow" />
      <div class="xd-group">
        <div class="xd-group-title">前端页面</div>
        <div class="xd-col">
          <div class="xd-node is-brand"><strong>视图文件</strong><small>modules/&lt;包&gt;/views/&lt;路径&gt;/index.vue</small></div>
          <div class="xd-node"><strong>资源与表单</strong><small>use-&lt;页面&gt;.ts：调 ~/contracts</small></div>
          <div class="xd-node"><strong>前端文案</strong><small>locales/&lt;区域&gt;.ts × 10，含菜单标题键</small></div>
        </div>
      </div>
      <div class="xd-arrow" />
      <div class="xd-group">
        <div class="xd-group-title">验证</div>
        <div class="xd-col">
          <div class="xd-node"><strong>门禁</strong><small>pnpm check（十项）</small></div>
          <div class="xd-node"><strong>单测与构建</strong><small>pnpm test &lt;包&gt;、pnpm build</small></div>
          <div class="xd-node is-muted"><strong>后端核对</strong><small>PageViewsTests：登记 ↔ 视图</small></div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.fe-np > .xd-group {
  flex: 1 1 0;
}
</style>
