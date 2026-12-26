<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="docker compose 一体部署：浏览器只连前端容器，Nginx 把后端路径同源转给 backend；init 建表与写种子后退出，backend 才启动；backend 只信本网段转发来的客户端地址" :width="780" :min-width="624">
    <svg viewBox="0 0 780 420" role="img" aria-label="Compose 单机拓扑">
      <defs>
        <marker id="dct-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dct-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 宿主机外的调用方 -->
      <rect class="n" x="16" y="128" width="120" height="64" rx="8" />
      <text class="t bold c" x="76" y="154">浏览器</text>
      <text class="t2 c" x="76" y="176">宿主机:8080</text>

      <rect class="n-gray" x="16" y="254" width="120" height="64" rx="8" />
      <text class="t2 bold c" x="76" y="280">接口调用方</text>
      <text class="t3 c" x="76" y="301">宿主机:9710（可选）</text>

      <!-- Compose 网络 -->
      <rect class="zone" x="160" y="16" width="604" height="330" rx="10" />
      <text class="t2" x="174" y="36">Compose 网络 basicapp（172.30.0.0/24）</text>

      <!-- init -->
      <rect class="n-gray" x="392" y="48" width="172" height="58" rx="8" />
      <text class="t bold c" x="478" y="71">init（执行完退出）</text>
      <text class="t2 c mono" x="478" y="92">schema upgrade → seed</text>

      <!-- frontend -->
      <rect class="n-brand" x="184" y="128" width="168" height="84" rx="8" />
      <text class="t bold c" x="268" y="152">frontend</text>
      <text class="t2 c" x="268" y="174">Nginx 托管前端产物</text>
      <text class="t3 c" x="268" y="194">容器 80</text>
      <text class="t3 c" x="268" y="232">反代 /api /hubs /blobs</text>
      <text class="t3 c" x="268" y="248">/webhooks /health</text>

      <!-- backend -->
      <rect class="n-brand" x="392" y="128" width="172" height="96" rx="8" />
      <text class="t bold c" x="478" y="152">backend</text>
      <text class="t2 c mono" x="478" y="173">XiHan.BasicApp.Host</text>
      <text class="t3 c" x="478" y="193">容器 9710</text>
      <text class="t3 c" x="478" y="211">只信本网段的转发头</text>

      <!-- db -->
      <rect class="n" x="600" y="128" width="148" height="84" rx="8" />
      <text class="t bold c" x="674" y="152">db</text>
      <text class="t2 c mono" x="674" y="174">postgres:19-alpine</text>
      <text class="t3 c" x="674" y="194">卷 db-data</text>

      <!-- backend-data 卷 -->
      <rect class="n-soft" x="392" y="266" width="172" height="66" rx="8" />
      <text class="t2 c bold" x="478" y="286">卷 backend-data</text>
      <text class="t3 c mono" x="478" y="304">/app/data</text>
      <text class="t3 c" x="478" y="321">init 与 backend 共用</text>

      <!-- 可选服务 -->
      <rect class="n-gray dash" x="600" y="266" width="148" height="66" rx="8" />
      <text class="t2 c bold" x="674" y="286">可选服务</text>
      <text class="t3 c" x="674" y="304">redis · rabbitmq</text>
      <text class="t3 c" x="674" y="321">qdrant，编排里已注释</text>

      <!-- coturn：宿主机网络 -->
      <rect class="n-gray dash" x="600" y="360" width="148" height="48" rx="8" />
      <text class="t2 c" x="674" y="380">coturn（可选）</text>
      <text class="t3 c" x="674" y="398">宿主机网络，浏览器直连</text>

      <!-- 连线 -->
      <line class="l-brand" x1="136" y1="160" x2="182" y2="160" marker-end="url(#dct-ab)" />
      <line class="l-brand" x1="352" y1="160" x2="390" y2="160" marker-end="url(#dct-ab)" />
      <path class="l dash" d="M136 286 H372 V200 H390" marker-end="url(#dct-a)" />
      <line class="l" x1="564" y1="170" x2="598" y2="170" marker-end="url(#dct-a)" />
      <line class="l" x1="478" y1="224" x2="478" y2="264" marker-end="url(#dct-a)" />
      <path class="l dash" d="M564 206 H582 V299 H598" marker-end="url(#dct-a)" />
      <path class="l dash" d="M564 77 H674 V126" marker-end="url(#dct-a)" />
      <line class="l dash" x1="478" y1="106" x2="478" y2="126" marker-end="url(#dct-a)" />
      <text class="t3" x="486" y="121">成功退出后才启动</text>
    </svg>
  </DiagramFrame>
</template>
