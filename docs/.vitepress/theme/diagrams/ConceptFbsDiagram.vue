<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="前后端分离的两条线：开发期由后端导出契约、前端生成调用层；运行时浏览器经同一个源访问静态页面与后端接口，请求带 Bearer 令牌" :min-width="610">
    <svg viewBox="0 0 760 360" role="img" aria-label="前后端分离的契约链与运行时调用">
      <defs>
        <marker id="cfbs-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="cfbs-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 开发期 -->
      <rect class="zone" x="4" y="6" width="752" height="152" rx="10" />
      <text class="t2" x="18" y="28">开发期：后端导出契约，前端据此生成调用层（生成物入库，CI 比对漂移）</text>

      <rect class="n-brand" x="10" y="44" width="180" height="96" rx="8" />
      <text class="t bold c" x="100" y="70">后端操作</text>
      <text class="t2 c mono" x="100" y="94">[Operation] 类</text>
      <text class="t3 c" x="100" y="116">请求、响应、权限码</text>
      <text class="t3 c" x="100" y="132">页面登记、推送方法</text>

      <rect class="n" x="290" y="44" width="180" height="96" rx="8" />
      <text class="t bold c" x="380" y="70">frontend/contracts</text>
      <text class="t2 c mono" x="380" y="94">openapi.json</text>
      <text class="t2 c mono" x="380" y="114">realtime.json</text>
      <text class="t3 c" x="380" y="132">入库的契约文件</text>

      <rect class="n-green" x="570" y="44" width="180" height="96" rx="8" />
      <text class="t bold c" x="660" y="70">packages/contracts</text>
      <text class="t2 c mono" x="660" y="94">types · operations</text>
      <text class="t2 c mono" x="660" y="114">permissions · realtime</text>
      <text class="t3 c" x="660" y="132">前端只从这里调接口</text>

      <text class="t3 c" x="240" y="86">contracts</text>
      <text class="t3 c" x="240" y="99">export</text>
      <line class="l-brand" x1="190" y1="110" x2="288" y2="110" marker-end="url(#cfbs-ab)" />
      <text class="t3 c" x="520" y="86">pnpm</text>
      <text class="t3 c" x="520" y="99">gen:contracts</text>
      <line class="l-brand" x1="470" y1="110" x2="568" y2="110" marker-end="url(#cfbs-ab)" />

      <!-- 运行时 -->
      <rect class="zone" x="4" y="172" width="752" height="182" rx="10" />
      <text class="t2" x="18" y="194">运行时：浏览器经同一个源访问静态页面与后端接口</text>

      <rect class="n" x="10" y="212" width="180" height="110" rx="8" />
      <text class="t bold c" x="100" y="240">浏览器</text>
      <text class="t2 c" x="100" y="264">Vue 3 单页应用</text>
      <text class="t3 c" x="100" y="286">会话存在 localStorage</text>
      <text class="t3 c" x="100" y="304">请求头 Authorization</text>

      <rect class="n-soft" x="290" y="212" width="180" height="110" rx="8" />
      <text class="t bold c" x="380" y="240">同源入口</text>
      <text class="t2 c" x="380" y="264">开发：Vite 9100 代理</text>
      <text class="t2 c" x="380" y="286">生产：Nginx 托管 dist</text>
      <text class="t3 c" x="380" y="306">后端路径反向代理过去</text>

      <rect class="n-brand" x="570" y="212" width="180" height="110" rx="8" />
      <text class="t bold c" x="660" y="240">后端宿主</text>
      <text class="t2 c mono" x="660" y="264">HTTP 9710</text>
      <text class="t3 c" x="660" y="286">/api /hubs /blobs</text>
      <text class="t3 c" x="660" y="304">/webhooks /health</text>

      <text class="t3 c" x="240" y="256">Bearer 令牌</text>
      <line class="l-brand" x1="190" y1="268" x2="288" y2="268" marker-end="url(#cfbs-ab)" />
      <text class="t3 c" x="520" y="256">按路径转发</text>
      <line class="l" x1="470" y1="268" x2="568" y2="268" marker-end="url(#cfbs-a)" />
      <text class="t3 c" x="520" y="290">/hubs 升级为</text>
      <text class="t3 c" x="520" y="304">WebSocket</text>
    </svg>
  </DiagramFrame>
</template>
