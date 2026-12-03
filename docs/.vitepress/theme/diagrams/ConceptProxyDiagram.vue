<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="七层反向代理终止 TLS、按路径分发、写转发头；后端只信任登记过的代理，据转发头还原客户端地址与协议。四层负载均衡只转发 TCP 流，看不到路径与请求头" :min-width="610">
    <svg viewBox="0 0 760 390" role="img" aria-label="反向代理、转发头与四层七层负载均衡">
      <defs>
        <marker id="cpx-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="cpx-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 浏览器 -->
      <rect class="n" x="10" y="116" width="130" height="70" rx="8" />
      <text class="t bold c" x="75" y="142">浏览器</text>
      <text class="t3 c mono" x="75" y="164">203.0.113.7</text>

      <!-- 反向代理 -->
      <rect class="n-brand" x="196" y="76" width="224" height="150" rx="8" />
      <text class="t bold c" x="308" y="100">反向代理（七层）</text>
      <text class="t2 c" x="308" y="122">终止 TLS（HTTPS → HTTP）</text>
      <text class="t2 c" x="308" y="144">按路径分发、按策略均衡</text>
      <text class="t2 c" x="308" y="166">追加 X-Forwarded-For</text>
      <text class="t2 c" x="308" y="188">设置 X-Forwarded-Proto</text>
      <text class="t3 c" x="308" y="210">定期探测后端是否健康</text>

      <line class="l-brand" x1="140" y1="151" x2="194" y2="151" marker-end="url(#cpx-ab)" />
      <text class="t3 c" x="167" y="141">HTTPS</text>

      <!-- 上游 -->
      <rect class="n-soft" x="490" y="14" width="260" height="50" rx="8" />
      <text class="t2 bold" x="504" y="35">前端静态文件</text>
      <text class="t3" x="504" y="53">/ → index.html 与资源</text>

      <rect class="n" x="490" y="84" width="260" height="66" rx="8" />
      <text class="t2 bold" x="504" y="105">后端实例 1 · 9710</text>
      <text class="t3" x="504" y="123">/api /hubs /blobs /webhooks /health</text>
      <text class="t3 tg" x="504" y="140">信任代理后还原 203.0.113.7 与 https</text>

      <rect class="n" x="490" y="162" width="260" height="66" rx="8" />
      <text class="t2 bold" x="504" y="183">后端实例 2 · 9710</text>
      <text class="t3" x="504" y="201">同一个镜像、同一份配置</text>
      <text class="t3" x="504" y="218">共享的状态都在外部存储里</text>

      <line class="l" x1="420" y1="104" x2="488" y2="44" marker-end="url(#cpx-a)" />
      <line class="l-brand" x1="420" y1="150" x2="488" y2="118" marker-end="url(#cpx-ab)" />
      <line class="l-brand dash" x1="420" y1="180" x2="488" y2="194" marker-end="url(#cpx-ab)" />
      <text class="t3" x="490" y="246">/hubs/ 要会话粘滞：同一客户端始终落到同一实例</text>

      <!-- L4 与 L7 -->
      <rect class="n-gray" x="10" y="270" width="360" height="110" rx="8" />
      <text class="t bold" x="24" y="294">四层（L4）负载均衡</text>
      <text class="t2" x="24" y="318">只看 IP 与端口，转发整条 TCP 连接</text>
      <text class="t2" x="24" y="340">不解 TLS，看不到路径、请求头与 Cookie</text>
      <text class="t3" x="24" y="362">快、通用；按源地址哈希做粘滞</text>

      <rect class="n-gray" x="390" y="270" width="360" height="110" rx="8" />
      <text class="t bold" x="404" y="294">七层（L7）反向代理</text>
      <text class="t2" x="404" y="318">理解 HTTP：按路径、主机名、请求头分发</text>
      <text class="t2" x="404" y="340">可终止 TLS、改写请求头、做缓存与限流</text>
      <text class="t3" x="404" y="362">开销稍大；能按 Cookie 或请求内容做粘滞</text>
    </svg>
  </DiagramFrame>
</template>
