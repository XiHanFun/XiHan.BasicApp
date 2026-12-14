<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="整体架构：各类客户端经同一份契约进入宿主，所有业务调用都走内核的操作管道，再由能力包在框架之上完成业务，落到数据库与可选中间件" :min-width="640">
    <div class="xd-layer">
      <div class="xd-layer-label">客户端</div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>Vue 前端</strong><small>浏览器，经 Nginx 或开发服务器同源访问</small></div>
        <div class="xd-node"><strong>内部服务</strong><small>gRPC</small></div>
        <div class="xd-node"><strong>AI 客户端</strong><small>MCP</small></div>
        <div class="xd-node"><strong>第三方系统</strong><small>签名开放接口、OAuth 2.0 / OIDC、Webhook</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">契约<small>由后端导出</small></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>openapi.json · realtime.json</strong><small>前端生成 <code>~/contracts</code>：类型、操作客户端、权限码、枚举、推送方法</small></div>
        <div class="xd-node is-green"><strong>operations.proto · MCP 工具</strong><small>同一份操作 Schema，按 <code>Expose</code> 发布</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">宿主<small>XiHan.<wbr>BasicApp.<wbr>Host</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>前置中间件</strong><small>转发头、安全响应头、跨域、维护模式</small></div>
        <div class="xd-node"><strong>协议端点</strong><small><code>/api</code>、gRPC、<code>/mcp</code>、<code>/hubs</code></small></div>
        <div class="xd-node"><strong>普通端点</strong><small>文件上传下载、头像、OAuth 重定向、Webhook</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">操作管道<small>每个调用都经过</small></div>
      <div class="xd-row smap-stages">
        <span class="xd-tag">Ingress</span>
        <span class="xd-tag">Observe</span>
        <span class="xd-tag">Resilience</span>
        <span class="xd-tag is-brand">Authenticate</span>
        <span class="xd-tag is-brand">Tenant</span>
        <span class="xd-tag is-brand">Authorize</span>
        <span class="xd-tag">Validate</span>
        <span class="xd-tag">Idempotency</span>
        <span class="xd-tag">Transaction</span>
        <span class="xd-tag is-brand">Handle</span>
        <span class="xd-tag">Egress</span>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">能力包<small>Tier 0–3</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>身份租户</strong><small>Identity、Tenancy、Organization、Access</small></div>
        <div class="xd-node is-brand"><strong>平台能力</strong><small>Settings、Notification、Files、Auditing、Maintenance、OpenPlatform、Realtime</small></div>
        <div class="xd-node is-muted smap-wide"><strong>可选模块</strong><small>Workbench、Workflow、Forms、Printing、Reporting、CodeGeneration、Chat、AI、Plugins</small></div>
        <div class="xd-node is-green smap-narrow"><strong>基座</strong><small>Contracts、Runtime</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">XiHan.<wbr>Framework<small>NuGet 包</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>内核</strong><small>操作、管道、Result / Error、消息目录</small></div>
        <div class="xd-node"><strong>协议</strong><small>HTTP、gRPC、MCP、OpenAPI 生成</small></div>
        <div class="xd-node"><strong>Provider</strong><small>SqlSugar 持久化、JWT、数据库版的租户目录、授予、审计、调度、工作流、本地化</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">数据与中间件</div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>数据库</strong><small>PostgreSQL（缺省）、MySQL、SQL Server；平台库必需，租户可分独立库</small></div>
        <div class="xd-node is-muted"><strong>Redis</strong><small>共享缓存、实时推送跨实例</small></div>
        <div class="xd-node is-muted"><strong>消息代理</strong><small>RabbitMQ 或 Redis Streams</small></div>
        <div class="xd-node is-muted"><strong>文件与向量</strong><small>本地目录或 S3 兼容存储；Qdrant</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.smap-stages {
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
}

.smap-wide {
  flex-grow: 1.2;
}

.smap-narrow {
  flex-grow: 0.8;
}
</style>
