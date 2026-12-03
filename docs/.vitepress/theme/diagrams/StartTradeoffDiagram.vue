<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="几处关键取舍：左列是中后台项目里常见的写法，右列是本项目的选择；右列多写的登记代码换来单一事实源与可测试的边界" :min-width="600">
    <div class="xd-grid stf-grid">
      <div class="stf-head">方面</div>
      <div class="stf-head">常见写法</div>
      <div class="stf-head">本项目</div>

      <div class="xd-node is-muted"><strong>接口</strong></div>
      <div class="xd-node"><strong>Controller / Minimal API</strong><small>每种协议各写一遍入口</small></div>
      <div class="xd-node is-brand"><strong>一个操作一份契约</strong><small>HTTP、gRPC、MCP 都从 <code>[Operation]</code> 推导</small></div>

      <div class="xd-node is-muted"><strong>装配</strong></div>
      <div class="xd-node"><strong>约定扫描、拦截器</strong><small>写得少，但看不出谁装了什么</small></div>
      <div class="xd-node is-brand"><strong>Feature 里显式登记</strong><small>包提供了什么以 <code>&lt;包&gt;Feature</code> 为准</small></div>

      <div class="xd-node is-muted"><strong>前端接口层</strong></div>
      <div class="xd-node"><strong>手写请求与类型</strong><small>前后端靠约定对齐</small></div>
      <div class="xd-node is-brand"><strong>从 openapi.json 生成</strong><small>CI 重新导出比对，不一致即失败</small></div>

      <div class="xd-node is-muted"><strong>错误</strong></div>
      <div class="xd-node"><strong>统一信封 + 业务码</strong><small>HTTP 状态常年 200</small></div>
      <div class="xd-node is-brand"><strong>RFC 9457 + 错误码</strong><small>状态码由错误种类决定，成功不加信封</small></div>

      <div class="xd-node is-muted"><strong>租户</strong></div>
      <div class="xd-node"><strong>请求头带租户 ID</strong><small>客户端自报</small></div>
      <div class="xd-node is-brand"><strong>只从令牌解析</strong><small>平台库与租户库分开，没有租户上下文查不到租户数据</small></div>

      <div class="xd-node is-muted"><strong>表结构</strong></div>
      <div class="xd-node"><strong>迁移类或手工脚本</strong><small>换库要重写一套</small></div>
      <div class="xd-node is-brand"><strong>ORM 建表补列 + 升级脚本</strong><small>版本台账记每一步，启动时自动执行</small></div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.stf-grid {
  grid-template-columns: 96px 1fr 1fr;
  align-items: stretch;
}

.stf-head {
  padding: 0 4px;
  color: var(--vp-c-text-2);
  font-size: 12px;
  font-weight: 600;
}
</style>
