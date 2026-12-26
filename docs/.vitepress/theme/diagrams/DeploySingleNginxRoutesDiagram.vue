<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="Nginx 的路径分工：静态文件自己托管，五个后端路径同源反代到宿主 9710；gRPC、CloudEvents、MCP 与 .proto 不写进公网的 Nginx 配置，只给内网调用方" :width="800" :min-width="640">
    <svg viewBox="0 0 800 460" role="img" aria-label="Nginx 路径与后端">
      <defs>
        <marker id="dsnr-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dsnr-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 调用方 -->
      <rect class="n" x="16" y="150" width="150" height="84" rx="8" />
      <text class="t bold c" x="91" y="176">浏览器</text>
      <text class="t3 c" x="91" y="198">第三方回调</text>
      <text class="t3 c" x="91" y="218">https:// 与 wss://</text>
      <line class="l-brand" x1="166" y1="192" x2="208" y2="192" marker-end="url(#dsnr-ab)" />

      <!-- Nginx -->
      <rect class="zone" x="196" y="16" width="392" height="330" rx="10" />
      <text class="t2 bold" x="210" y="38">Nginx：TLS 终止，同源反代</text>

      <rect class="n-soft" x="212" y="52" width="360" height="40" rx="6" />
      <text class="t2 mono m" x="226" y="72">/</text>
      <text class="t3 m" x="320" y="72">前端 dist，未知路径回退 index.html</text>

      <rect class="n-brand" x="212" y="100" width="360" height="40" rx="6" />
      <text class="t2 mono m" x="226" y="120">/api/</text>
      <text class="t3 m" x="320" y="120">操作、文件上传下载、OAuth；100m</text>

      <rect class="n-brand" x="212" y="148" width="360" height="40" rx="6" />
      <text class="t2 mono m" x="226" y="168">/blobs/</text>
      <text class="t3 m" x="320" y="168">本地存储签名地址，大文件分片；100m</text>

      <rect class="n-brand" x="212" y="196" width="360" height="40" rx="6" />
      <text class="t2 mono m" x="226" y="216">/hubs/</text>
      <text class="t3 m" x="320" y="216">SignalR：Upgrade 头，读超时 300s</text>

      <rect class="n-brand" x="212" y="244" width="360" height="40" rx="6" />
      <text class="t2 mono m" x="226" y="264">/webhooks/</text>
      <text class="t3 m" x="320" y="264">第三方回调（入站 Webhook）</text>

      <rect class="n" x="212" y="292" width="360" height="40" rx="6" />
      <text class="t2 mono m" x="226" y="312">/health/</text>
      <text class="t3 m" x="320" y="312">健康检查探针</text>

      <!-- 宿主 -->
      <rect class="n-brand" x="620" y="100" width="164" height="232" rx="8" />
      <text class="t bold c" x="702" y="200">宿主 9710</text>
      <text class="t3 c" x="702" y="222">只听本机或内网</text>
      <text class="t3 c" x="702" y="242">只信登记过的代理</text>

      <line class="l-brand" x1="572" y1="120" x2="618" y2="120" marker-end="url(#dsnr-ab)" />
      <line class="l-brand" x1="572" y1="168" x2="618" y2="168" marker-end="url(#dsnr-ab)" />
      <line class="l-brand" x1="572" y1="216" x2="618" y2="216" marker-end="url(#dsnr-ab)" />
      <line class="l-brand" x1="572" y1="264" x2="618" y2="264" marker-end="url(#dsnr-ab)" />
      <line class="l" x1="572" y1="312" x2="618" y2="312" marker-end="url(#dsnr-a)" />

      <!-- 不经公网 Nginx -->
      <rect class="zone" x="196" y="362" width="588" height="86" rx="10" />
      <text class="t2 bold" x="210" y="384">不进公网 Nginx：只给内网调用方</text>

      <rect class="n-gray" x="212" y="394" width="132" height="40" rx="6" />
      <text class="t2 mono c m" x="278" y="414">gRPC 9711</text>
      <rect class="n-gray" x="356" y="394" width="132" height="40" rx="6" />
      <text class="t2 mono c m" x="422" y="414">/events</text>
      <rect class="n-gray" x="500" y="394" width="132" height="40" rx="6" />
      <text class="t2 mono c m" x="566" y="414">/mcp</text>
      <rect class="n-gray" x="644" y="394" width="132" height="40" rx="6" />
      <text class="t3 mono c m" x="710" y="414">/operations.proto</text>

      <rect class="n" x="16" y="394" width="150" height="40" rx="8" />
      <text class="t2 c m" x="91" y="414">内网服务</text>
      <line class="l dash" x1="166" y1="414" x2="208" y2="414" marker-end="url(#dsnr-a)" />
    </svg>
  </DiagramFrame>
</template>
