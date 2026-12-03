<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="docker compose 一体部署：浏览器只连前端容器，Nginx 把后端路径同源转给 backend；init 建表与写种子后退出，backend 才启动" :min-width="640">
    <svg viewBox="0 0 760 380" role="img" aria-label="Compose 单机拓扑">
      <defs>
        <marker id="dct-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dct-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 浏览器 -->
      <rect class="n" x="16" y="150" width="120" height="64" rx="8" />
      <text class="t bold c" x="76" y="176">浏览器</text>
      <text class="t2 c" x="76" y="198">主机:8080</text>

      <!-- Compose 网络 -->
      <rect class="zone" x="160" y="16" width="584" height="348" rx="10" />
      <text class="t2" x="174" y="36">Compose 网络 basicapp（172.30.0.0/24）</text>

      <!-- init -->
      <rect class="n-gray" x="380" y="52" width="160" height="60" rx="8" />
      <text class="t bold c" x="460" y="76">init（执行完退出）</text>
      <text class="t2 c mono" x="460" y="97">schema upgrade → seed</text>

      <!-- frontend -->
      <rect class="n-brand" x="184" y="140" width="156" height="84" rx="8" />
      <text class="t bold c" x="262" y="164">frontend</text>
      <text class="t2 c" x="262" y="186">Nginx 托管静态资源</text>
      <text class="t3 c" x="262" y="206">容器 80 → 宿主 8080</text>

      <!-- backend -->
      <rect class="n-brand" x="380" y="140" width="160" height="84" rx="8" />
      <text class="t bold c" x="460" y="164">backend</text>
      <text class="t2 c mono" x="460" y="186">XiHan.BasicApp.Host</text>
      <text class="t3 c" x="460" y="206">HTTP 9710</text>

      <!-- db -->
      <rect class="n" x="584" y="140" width="144" height="84" rx="8" />
      <text class="t bold c" x="656" y="164">db</text>
      <text class="t2 c mono" x="656" y="186">postgres:19-alpine</text>
      <text class="t3 c" x="656" y="206">卷 db-data</text>

      <!-- backend-data 卷 -->
      <rect class="n-soft" x="380" y="268" width="160" height="56" rx="8" />
      <text class="t2 c bold" x="460" y="290">卷 backend-data</text>
      <text class="t3 c mono" x="460" y="310">/app/data</text>

      <!-- 可选服务 -->
      <rect class="n-gray dash" x="584" y="268" width="144" height="56" rx="8" />
      <text class="t2 c" x="656" y="290">redis · rabbitmq · qdrant</text>
      <text class="t3 c" x="656" y="310">可选，编排里已注释</text>

      <!-- 连线 -->
      <line class="l-brand" x1="136" y1="182" x2="182" y2="182" marker-end="url(#dct-ab)" />
      <line class="l-brand" x1="340" y1="182" x2="378" y2="182" marker-end="url(#dct-ab)" />
      <text class="t3 c" x="360" y="246">/api /hubs /blobs</text>
      <text class="t3 c" x="360" y="260">/webhooks /health</text>
      <line class="l" x1="540" y1="182" x2="582" y2="182" marker-end="url(#dct-a)" />
      <line class="l" x1="460" y1="224" x2="460" y2="266" marker-end="url(#dct-a)" />
      <line class="l dash" x1="540" y1="296" x2="582" y2="296" marker-end="url(#dct-a)" />
      <path class="l dash" d="M540 82 H656 V138" marker-end="url(#dct-a)" />
      <line class="l dash" x1="460" y1="112" x2="460" y2="138" marker-end="url(#dct-a)" />
      <text class="t3" x="468" y="130">成功退出后启动</text>
      <path class="l dash" d="M400 112 V128 Q400 134 394 134 H300 Q296 134 296 140 V296 Q296 302 302 302 H378" />
      <text class="t3" x="304" y="290">共用同一卷</text>
    </svg>
  </DiagramFrame>
</template>
