<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="先分清卡在哪一步，再去看对应的线索" :min-width="560">
    <div class="xd-grid sft-grid">
      <div class="sft-head">卡在哪</div>
      <div class="sft-head">先看什么</div>
      <div class="sft-head">多半是</div>

      <div class="xd-node is-danger"><strong>后端起不来</strong></div>
      <div class="xd-node"><strong>控制台最后一条错误</strong></div>
      <div class="xd-node is-muted"><small>配置没给全、数据库或 Redis 连不上、端口被占</small></div>

      <div class="xd-node is-warn"><strong>登录不了</strong></div>
      <div class="xd-node"><strong>页面上的提示</strong></div>
      <div class="xd-node is-muted"><small>密码不对、租户框填错、账号锁定或停用</small></div>

      <div class="xd-node is-warn"><strong>页面或菜单不对</strong></div>
      <div class="xd-node"><strong>浏览器控制台</strong></div>
      <div class="xd-node is-muted"><small>没重启后端、没刷新页面、没有权限</small></div>

      <div class="xd-node is-brand"><strong>接口报错</strong></div>
      <div class="xd-node"><strong>响应里的状态码、code 与 traceId</strong></div>
      <div class="xd-node is-muted"><small>没登录、没权限、参数不对、暂时不可用</small></div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.sft-grid {
  grid-template-columns: 1fr 1.2fr 1.6fr;
  align-items: stretch;
}

.sft-head {
  padding: 0 4px;
  color: var(--vp-c-text-2);
  font-size: 12px;
  font-weight: 600;
}
</style>
