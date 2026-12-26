<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="对外暴露面：公网只到反向代理的 443，后端与各依赖都留在内网；后端主动连外部服务时经出站地址策略，缺省只放行公网地址" :width="860" :min-width="700">
    <svg viewBox="0 0 860 280" role="img" aria-label="部署的网络边界与暴露面">
      <defs>
        <marker id="dops-exd-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dops-exd-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 公网 -->
      <text class="t3" x="12" y="62">公网</text>
      <rect class="n-soft" x="12" y="100" width="120" height="60" rx="6" />
      <text class="t2 bold c" x="72" y="124">浏览器</text>
      <text class="t3 c" x="72" y="144">第三方回调</text>
      <line class="l-brand" x1="132" y1="130" x2="170" y2="130" marker-end="url(#dops-exd-ab)" />
      <text class="t3 c" x="151" y="122">443</text>

      <!-- 边界 -->
      <text class="t3" x="172" y="62">边界</text>
      <rect class="n-brand" x="172" y="70" width="156" height="120" rx="6" />
      <text class="t2 bold c" x="250" y="92">反向代理</text>
      <text class="t3 c" x="250" y="114">TLS 终止、HSTS</text>
      <text class="t3 c" x="250" y="132">安全响应头、请求体上限</text>
      <text class="t3 c mono" x="250" y="152">/api /hubs /blobs</text>
      <text class="t3 c mono" x="250" y="170">/webhooks /health</text>
      <line class="l" x1="328" y1="130" x2="370" y2="130" marker-end="url(#dops-exd-a)" />
      <text class="t3 c" x="349" y="122">9710</text>

      <!-- 内网 -->
      <rect class="zone" x="360" y="56" width="290" height="150" rx="8" />
      <text class="t3" x="368" y="50">内网</text>
      <rect class="n" x="372" y="70" width="130" height="120" rx="6" />
      <text class="t2 bold c" x="437" y="92">后端</text>
      <text class="t3 c" x="437" y="114">认证、授权、限流</text>
      <text class="t3 c" x="437" y="132">只信代理的转发头</text>
      <text class="t3 c" x="437" y="152">gRPC 9711</text>
      <text class="t3 c" x="437" y="170">缺省只听本机</text>

      <rect class="n-gray" x="530" y="70" width="110" height="34" rx="6" />
      <text class="t3 c m" x="585" y="87">PostgreSQL</text>
      <rect class="n-gray" x="530" y="113" width="110" height="34" rx="6" />
      <text class="t3 c m" x="585" y="130">Redis · RabbitMQ</text>
      <rect class="n-gray" x="530" y="156" width="110" height="34" rx="6" />
      <text class="t3 c m" x="585" y="173">数据卷（密钥环）</text>
      <line class="l" x1="502" y1="100" x2="528" y2="87" marker-end="url(#dops-exd-a)" />
      <line class="l" x1="502" y1="130" x2="528" y2="130" marker-end="url(#dops-exd-a)" />
      <line class="l" x1="502" y1="160" x2="528" y2="173" marker-end="url(#dops-exd-a)" />

      <!-- 出站 -->
      <path class="l dash" d="M437 70 V30 H759 V94" marker-end="url(#dops-exd-a)" />
      <text class="t3 c" x="598" y="24">出站：缺省只放行公网地址（出站地址策略）</text>
      <text class="t3" x="676" y="62">外部服务</text>
      <rect class="n-purple" x="670" y="96" width="178" height="76" rx="6" />
      <text class="t2 bold c" x="759" y="118">Webhook、AI 模型</text>
      <text class="t3 c" x="759" y="138">OAuth、邮件、短信、机器人</text>
      <text class="t3 c" x="759" y="156">S3 兼容存储</text>

      <!-- 不对外开放的端口 -->
      <rect class="n-danger" x="172" y="222" width="478" height="40" rx="6" />
      <text class="t2 c" x="411" y="238">对公网只开 80 / 443</text>
      <text class="t3 c" x="411" y="254">后端 9710、gRPC 9711、数据库、Redis、RabbitMQ、Qdrant 都只在内网</text>
    </svg>
  </DiagramFrame>
</template>
