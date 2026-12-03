<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="四种「服务端把消息推给浏览器」的方式：上方横线是客户端、下方横线是服务端，向下的箭头是请求或上行消息，向上的箭头是响应或推送" :min-width="610">
    <svg viewBox="0 0 760 400" role="img" aria-label="轮询、长轮询、SSE 与 WebSocket 的时序对比">
      <defs>
        <marker id="crt-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="6" markerHeight="6" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="crt-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="6" markerHeight="6" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="crt-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="6" markerHeight="6" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 轮询 -->
      <rect class="n-soft" x="10" y="14" width="150" height="76" rx="8" />
      <text class="t bold" x="22" y="38">轮询</text>
      <text class="t3" x="22" y="58">定时发请求问一次</text>
      <text class="t3" x="22" y="76">多数响应是空的</text>
      <line class="l" x1="176" y1="24" x2="744" y2="24" />
      <line class="l" x1="176" y1="80" x2="744" y2="80" />
      <line class="l" x1="190" y1="24" x2="204" y2="78" marker-end="url(#crt-a)" />
      <line class="l" x1="212" y1="80" x2="226" y2="26" marker-end="url(#crt-a)" />
      <line class="l" x1="320" y1="24" x2="334" y2="78" marker-end="url(#crt-a)" />
      <line class="l" x1="342" y1="80" x2="356" y2="26" marker-end="url(#crt-a)" />
      <line class="l" x1="450" y1="24" x2="464" y2="78" marker-end="url(#crt-a)" />
      <line class="l-green" x1="472" y1="80" x2="486" y2="26" marker-end="url(#crt-ag)" />
      <text class="t3 tg" x="494" y="44">有新消息</text>
      <line class="l" x1="580" y1="24" x2="594" y2="78" marker-end="url(#crt-a)" />
      <line class="l" x1="602" y1="80" x2="616" y2="26" marker-end="url(#crt-a)" />
      <line class="l" x1="700" y1="24" x2="714" y2="78" marker-end="url(#crt-a)" />
      <line class="l" x1="722" y1="80" x2="736" y2="26" marker-end="url(#crt-a)" />

      <!-- 长轮询 -->
      <rect class="n-soft" x="10" y="110" width="150" height="76" rx="8" />
      <text class="t bold" x="22" y="134">长轮询</text>
      <text class="t3" x="22" y="154">服务端挂住请求</text>
      <text class="t3" x="22" y="172">有消息才返回，再发下一个</text>
      <line class="l" x1="176" y1="120" x2="744" y2="120" />
      <line class="l" x1="176" y1="176" x2="744" y2="176" />
      <line class="l" x1="190" y1="120" x2="204" y2="174" marker-end="url(#crt-a)" />
      <line class="l-brand dash" x1="206" y1="170" x2="350" y2="170" />
      <line class="l-green" x1="352" y1="176" x2="366" y2="122" marker-end="url(#crt-ag)" />
      <line class="l" x1="372" y1="120" x2="386" y2="174" marker-end="url(#crt-a)" />
      <line class="l-brand dash" x1="388" y1="170" x2="560" y2="170" />
      <line class="l-green" x1="562" y1="176" x2="576" y2="122" marker-end="url(#crt-ag)" />
      <line class="l" x1="582" y1="120" x2="596" y2="174" marker-end="url(#crt-a)" />
      <line class="l-brand dash" x1="598" y1="170" x2="740" y2="170" />
      <text class="t3 tb" x="230" y="162">挂起等待</text>

      <!-- SSE -->
      <rect class="n-soft" x="10" y="206" width="150" height="76" rx="8" />
      <text class="t bold" x="22" y="230">Server-Sent Events</text>
      <text class="t3" x="22" y="250">一个长期的 HTTP 响应</text>
      <text class="t3" x="22" y="268">只能服务端往下推</text>
      <line class="l" x1="176" y1="216" x2="744" y2="216" />
      <line class="l" x1="176" y1="272" x2="744" y2="272" />
      <line class="l" x1="190" y1="216" x2="204" y2="270" marker-end="url(#crt-a)" />
      <text class="t3" x="212" y="262">GET text/event-stream</text>
      <line class="l-green" x1="340" y1="272" x2="354" y2="218" marker-end="url(#crt-ag)" />
      <line class="l-green" x1="450" y1="272" x2="464" y2="218" marker-end="url(#crt-ag)" />
      <line class="l-green" x1="560" y1="272" x2="574" y2="218" marker-end="url(#crt-ag)" />
      <line class="l-green" x1="680" y1="272" x2="694" y2="218" marker-end="url(#crt-ag)" />
      <text class="t3 tg" x="362" y="236">事件</text>

      <!-- WebSocket -->
      <rect class="n-soft" x="10" y="302" width="150" height="86" rx="8" />
      <text class="t bold" x="22" y="326">WebSocket</text>
      <text class="t3" x="22" y="346">HTTP 升级成双向连接</text>
      <text class="t3" x="22" y="364">两端随时互发消息帧</text>
      <line class="l" x1="176" y1="312" x2="744" y2="312" />
      <line class="l" x1="176" y1="368" x2="744" y2="368" />
      <line class="l" x1="190" y1="312" x2="204" y2="366" marker-end="url(#crt-a)" />
      <line class="l" x1="212" y1="368" x2="226" y2="314" marker-end="url(#crt-a)" />
      <text class="t3" x="232" y="386">Upgrade → 101</text>
      <line class="l-brand" x1="330" y1="312" x2="344" y2="366" marker-end="url(#crt-ab)" />
      <line class="l-green" x1="410" y1="368" x2="424" y2="314" marker-end="url(#crt-ag)" />
      <line class="l-brand" x1="500" y1="312" x2="514" y2="366" marker-end="url(#crt-ab)" />
      <line class="l-green" x1="600" y1="368" x2="614" y2="314" marker-end="url(#crt-ag)" />
      <line class="l-green" x1="690" y1="368" x2="704" y2="314" marker-end="url(#crt-ag)" />
      <text class="t3 tb" x="352" y="386">上行</text>
      <text class="t3 tg" x="432" y="386">推送</text>
    </svg>
  </DiagramFrame>
</template>
