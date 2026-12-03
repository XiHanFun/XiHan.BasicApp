<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="MCP 的两条入口共用同一个服务端与同一批工具；每个 tools/call 都在自己的作用域里走一遍完整的内核管道，与前端点按钮没有区别" :min-width="720">
    <div class="xd-row">
      <div class="xd-node is-muted">
        <strong>AI 客户端</strong>
        <small>Claude Code、Cursor、VS Code 等</small>
      </div>
      <div class="xd-arrow" />
      <div class="xd-col ref-mcp-entries">
        <div class="xd-node">
          <strong>HTTP：<code>POST /mcp</code></strong>
          <small>外层认证，凭据无效 401；再依次查 Origin（403）、Content-Type（415）、协议版本头（400）、请求体大小（413）</small>
        </div>
        <div class="xd-node">
          <strong>stdio：<code>mcp</code> 命令</strong>
          <small>客户端把宿主当子进程启动，凭据取 <code>--authorization</code> 或 <code>XIHAN_AUTHORIZATION</code></small>
        </div>
      </div>
      <div class="xd-arrow" />
      <div class="xd-node is-brand">
        <strong>MCP 服务端</strong>
        <small><code>initialize</code>、<code>ping</code>、<code>tools/list</code>、<code>tools/call</code>；工具取自操作登记表里 <code>Expose</code> 含 <code>Mcp</code> 的操作</small>
      </div>
    </div>

    <div class="xd-arrow is-down" />

    <div class="xd-layer">
      <div class="xd-layer-label">每个 tools/call<small>独立作用域，先上排后下排</small></div>
      <div class="xd-col">
        <div class="xd-row">
          <div class="xd-node"><strong>韧性</strong><small>限流、并发与熔断</small></div>
          <div class="xd-arrow" />
          <div class="xd-node"><strong>认证</strong><small>令牌的主体</small></div>
          <div class="xd-arrow" />
          <div class="xd-node"><strong>租户</strong><small>令牌里的租户</small></div>
        </div>
        <div class="xd-row">
          <div class="xd-node"><strong>授权</strong><small>权限码与访问策略</small></div>
          <div class="xd-arrow" />
          <div class="xd-node"><strong>校验与事务</strong><small>请求 Schema、工作单元</small></div>
          <div class="xd-arrow" />
          <div class="xd-node is-green"><strong>操作</strong><small>结果成为 <code>content</code>，失败带 <code>isError</code></small></div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.ref-mcp-entries {
  flex: 1.4 1 0;
  min-width: 0;
}
</style>
