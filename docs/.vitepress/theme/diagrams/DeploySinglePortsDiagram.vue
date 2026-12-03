<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="端口规划：防火墙只对公网放行 Nginx 的 80 / 443（用通话时再加 TURN）；宿主的 9710 只让 Nginx 访问，9711 与中间件的端口只留在本机或内网" :min-width="640">
    <svg viewBox="0 0 800 352" role="img" aria-label="端口与中间件">
      <defs>
        <marker id="dsp-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dsp-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 分区 -->
      <rect class="zone" x="12" y="16" width="200" height="324" rx="10" />
      <text class="t2 bold" x="26" y="38">对公网开放</text>
      <rect class="zone" x="232" y="16" width="268" height="324" rx="10" />
      <text class="t2 bold" x="246" y="38">只给本机或内网</text>
      <rect class="zone" x="520" y="16" width="268" height="324" rx="10" />
      <text class="t2 bold" x="534" y="38">中间件（只在内网）</text>

      <!-- 公网 -->
      <rect class="n-brand" x="28" y="56" width="168" height="84" rx="8" />
      <text class="t bold c" x="112" y="80">Nginx</text>
      <text class="t2 c" x="112" y="102">443 HTTPS</text>
      <text class="t3 c" x="112" y="122">80 只做跳转</text>

      <rect class="n-gray" x="28" y="216" width="168" height="84" rx="8" />
      <text class="t bold c" x="112" y="240">TURN 中继</text>
      <text class="t2 c" x="112" y="262">3478 UDP / TCP</text>
      <text class="t3 c" x="112" y="282">中继端口段，用通话时</text>

      <!-- 本机或内网 -->
      <rect class="n-brand" x="248" y="56" width="236" height="84" rx="8" />
      <text class="t bold c" x="366" y="80">宿主 HTTP 9710</text>
      <text class="t2 c" x="366" y="102">Nginx 转发进来的请求</text>
      <text class="t3 c mono" x="366" y="122">Kestrel:Endpoints:Http</text>

      <rect class="n" x="248" y="156" width="236" height="84" rx="8" />
      <text class="t bold c" x="366" y="180">宿主 gRPC 9711</text>
      <text class="t2 c" x="366" y="202">内网服务调用，HTTP/2</text>
      <text class="t3 c" x="366" y="222">缺省只听 127.0.0.1</text>

      <rect class="n-soft" x="248" y="256" width="236" height="70" rx="8" />
      <text class="t2 bold c" x="366" y="280">插件回调</text>
      <text class="t3 c" x="366" y="300">回环上的随机端口，插件模块开着时</text>

      <!-- 中间件 -->
      <rect class="n" x="536" y="56" width="236" height="56" rx="8" />
      <text class="t2 bold c" x="654" y="79">PostgreSQL 5432（必需）</text>
      <text class="t3 c" x="654" y="99">或 MySQL、SQL Server、Oracle</text>

      <rect class="n-gray" x="536" y="124" width="236" height="44" rx="8" />
      <text class="t2 c m" x="654" y="146">Redis 6379（可选）</text>

      <rect class="n-gray" x="536" y="180" width="236" height="44" rx="8" />
      <text class="t2 c m" x="654" y="202">RabbitMQ 5672（可选）</text>

      <rect class="n-gray" x="536" y="236" width="236" height="44" rx="8" />
      <text class="t2 c m" x="654" y="258">Qdrant 6334（可选，gRPC）</text>

      <text class="t3 c" x="654" y="310">端口均为各自官方镜像的缺省值</text>

      <!-- 连线 -->
      <line class="l-brand" x1="196" y1="98" x2="246" y2="98" marker-end="url(#dsp-ab)" />
      <line class="l" x1="484" y1="98" x2="534" y2="84" marker-end="url(#dsp-a)" />
      <line class="l dash" x1="484" y1="98" x2="534" y2="146" marker-end="url(#dsp-a)" />
      <line class="l dash" x1="484" y1="98" x2="534" y2="202" marker-end="url(#dsp-a)" />
      <line class="l dash" x1="484" y1="98" x2="534" y2="258" marker-end="url(#dsp-a)" />
    </svg>
  </DiagramFrame>
</template>
