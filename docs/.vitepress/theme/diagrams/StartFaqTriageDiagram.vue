<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="按现象分流：先看启动日志或响应的状态码，再按 code 找到对应的排查方向" :min-width="620">
    <div class="xd-grid sft-grid">
      <div class="sft-head">现象</div>
      <div class="sft-head">常见 code 或日志</div>
      <div class="sft-head">先查</div>

      <div class="xd-node is-danger"><strong>启动即退出</strong></div>
      <div class="xd-node"><strong>RUNTIME_VALIDATION_001</strong><small>Startup aborted · Failed to connect to Redis</small></div>
      <div class="xd-node is-muted"><strong>配置与中间件</strong><small>数据库绑定、平台库升级、缓存绑定</small></div>

      <div class="xd-node is-warn"><strong>401</strong></div>
      <div class="xd-node"><strong>SECURITY_DENIED_001 / 003</strong><small>SECURITY_DENIED_007</small></div>
      <div class="xd-node is-muted"><strong>令牌</strong><small>缺失或失效就刷新、重新登录；007 要先二次验证</small></div>

      <div class="xd-node is-warn"><strong>403</strong></div>
      <div class="xd-node"><strong>IDENTITY_DENIED_002</strong><small>ACCESS_DENIED_004 · 其他 DENIED</small></div>
      <div class="xd-node is-muted"><strong>会话与权限</strong><small>会话锁定、访问策略、权限码逐项排查</small></div>

      <div class="xd-node is-purple"><strong>429</strong></div>
      <div class="xd-node"><strong>KERNEL_UNAVAILABLE_002</strong><small>访问策略里的限流</small></div>
      <div class="xd-node is-muted"><strong>限流</strong><small>按 Retry-After 等待后重试</small></div>

      <div class="xd-node is-purple"><strong>503</strong></div>
      <div class="xd-node"><strong>IDENTITY_UNAVAILABLE_001</strong><small>ACCESS_UNAVAILABLE_001 · RUNTIME_UNAVAILABLE_003 / 007</small></div>
      <div class="xd-node is-muted"><strong>暂不可用</strong><small>登录节流、来源封禁、维护模式、租户库待升级</small></div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.sft-grid {
  grid-template-columns: 96px 1fr 1fr;
  align-items: stretch;
}

.sft-head {
  padding: 0 4px;
  color: var(--vp-c-text-2);
  font-size: 12px;
  font-weight: 600;
}
</style>
