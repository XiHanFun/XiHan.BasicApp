<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一次调用从上往下走：哪种协议进来的请求都过同一条管道，再交给能力包里的操作" :min-width="640">
    <div class="xd-layer">
      <div class="xd-layer-label">谁来调用</div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>Vue 前端</strong><small>HTTP</small></div>
        <div class="xd-node"><strong>内部服务</strong><small>gRPC</small></div>
        <div class="xd-node"><strong>AI 客户端</strong><small>MCP</small></div>
        <div class="xd-node"><strong>第三方系统</strong><small>签名接口、OAuth 2.0 / OIDC</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">操作管道<small>每个调用都经过</small></div>
      <div class="xd-row sar-stages">
        <span class="xd-tag">认证</span>
        <span class="xd-tag">定租户</span>
        <span class="xd-tag">查权限</span>
        <span class="xd-tag">校验参数</span>
        <span class="xd-tag">开事务</span>
        <span class="xd-tag is-brand">执行操作</span>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">能力包</div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>你的业务包</strong><small>操作、实体、权限码、页面</small></div>
        <div class="xd-node"><strong>可选模块</strong><small>工作流、报表、聊天等，用不到就关掉</small></div>
        <div class="xd-node"><strong>平台能力</strong><small>设置、通知、文件、审计等</small></div>
        <div class="xd-node"><strong>身份与权限</strong><small>用户、租户、组织、授权</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">数据</div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>数据库</strong><small>必需；租户可以用独立库</small></div>
        <div class="xd-node is-muted"><strong>Redis、消息队列</strong><small>可选，跑多个实例时用</small></div>
        <div class="xd-node is-muted"><strong>文件存储、向量库</strong><small>可选，缺省存本机目录</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.sar-stages {
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}
</style>
