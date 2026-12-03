<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一次调用的往返：路由由操作 ID 推导，请求头带令牌、语言与追踪；响应按状态码分支，失败一律是 application/problem+json，程序只看 code" :min-width="640">
    <div class="xd-col">
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>方法与路径</strong><small>由操作 ID 与请求形状推导；载荷按路由值、请求体、查询串合并</small></div>
        <div class="xd-arrow is-brand"></div>
        <div class="xd-node is-brand"><strong>请求头</strong><small>Authorization、Accept-Language、traceparent、可选 xihan-deadline</small></div>
        <div class="xd-arrow is-brand"></div>
        <div class="xd-node is-brand"><strong>操作管道</strong><small>认证、租户、授权、校验、事务，最后执行操作</small></div>
      </div>
      <div class="xd-arrow is-down is-brand"></div>
      <div class="xd-grid sarf-grid">
        <div class="xd-node is-green"><strong>200 / 201</strong><small>正文就是响应 DTO；批量操作逐项看 failed</small></div>
        <div class="xd-node is-warn"><strong>400</strong><small>VALIDATION，字段级 errors</small></div>
        <div class="xd-node is-warn"><strong>401</strong><small>刷新令牌后重放一次；SECURITY_DENIED_007 先二次验证</small></div>
        <div class="xd-node is-danger"><strong>403 / 404 / 409</strong><small>无权限、找不到、冲突，按 code 分支</small></div>
        <div class="xd-node is-purple"><strong>429 / 503</strong><small>限流或暂不可用，按 Retry-After 等待后重试</small></div>
        <div class="xd-node is-muted"><strong>408 / 504 / 500</strong><small>取消、超时、未预期错误，带 traceId 排查</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.sarf-grid {
  grid-template-columns: repeat(3, 1fr);
  align-items: stretch;
}
</style>
