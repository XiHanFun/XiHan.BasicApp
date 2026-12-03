<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="左：SignalR 先协商再按 WebSocket、SSE、长轮询的顺序选传输；右：多实例时连接分散在各实例上，推送经 Redis 背板转到持有目标连接的实例" :min-width="610">
    <svg viewBox="0 0 760 330" role="img" aria-label="SignalR 的协商、传输回退与 Redis 背板">
      <defs>
        <marker id="csr-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="csr-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="csr-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 左：建立连接 -->
      <rect class="zone" x="6" y="6" width="364" height="318" rx="10" />
      <text class="t2 bold" x="20" y="28">建立连接</text>

      <rect class="n" x="20" y="42" width="336" height="52" rx="6" />
      <text class="t2" x="32" y="63">1 协商：POST /hubs/notification/negotiate</text>
      <text class="t3" x="32" y="82">带访问令牌；返回连接令牌与服务端支持的传输</text>
      <line class="l" x1="188" y1="94" x2="188" y2="106" marker-end="url(#csr-a)" />

      <rect class="n" x="20" y="108" width="336" height="72" rx="6" />
      <text class="t2" x="32" y="129">2 按顺序尝试传输，前一个不可用就回退</text>
      <rect class="n-brand" x="32" y="140" width="96" height="26" rx="4" />
      <text class="t3 c m" x="80" y="153">WebSocket</text>
      <line class="l" x1="128" y1="153" x2="146" y2="153" marker-end="url(#csr-a)" />
      <rect class="n-soft" x="148" y="140" width="96" height="26" rx="4" />
      <text class="t3 c m" x="196" y="153">SSE</text>
      <line class="l" x1="244" y1="153" x2="262" y2="153" marker-end="url(#csr-a)" />
      <rect class="n-soft" x="264" y="140" width="84" height="26" rx="4" />
      <text class="t3 c m" x="306" y="153">长轮询</text>
      <line class="l" x1="188" y1="180" x2="188" y2="192" marker-end="url(#csr-a)" />

      <rect class="n" x="20" y="194" width="336" height="52" rx="6" />
      <text class="t2" x="32" y="215">3 WebSocket 升级：GET …?access_token=…</text>
      <text class="t3" x="32" y="234">请求头 Upgrade: websocket，服务端回 101</text>
      <line class="l" x1="188" y1="246" x2="188" y2="258" marker-end="url(#csr-a)" />

      <rect class="n" x="20" y="260" width="336" height="52" rx="6" />
      <text class="t2" x="32" y="281">4 握手选定消息协议，之后双向收发</text>
      <text class="t3" x="32" y="300">服务端每 15 秒发心跳，30 秒收不到客户端消息即断开</text>

      <!-- 右：横向扩展 -->
      <rect class="zone" x="386" y="6" width="368" height="318" rx="10" />
      <text class="t2 bold" x="400" y="28">多实例：Redis 背板</text>

      <rect class="n-soft" x="404" y="44" width="150" height="44" rx="6" />
      <text class="t2 c m" x="479" y="66">浏览器 A</text>
      <rect class="n-soft" x="590" y="44" width="150" height="44" rx="6" />
      <text class="t2 c m" x="665" y="66">浏览器 B</text>

      <rect class="n-brand" x="404" y="132" width="150" height="56" rx="6" />
      <text class="t bold c" x="479" y="154">实例 1</text>
      <text class="t3 c" x="479" y="174">操作提交后推送</text>
      <rect class="n-brand" x="590" y="132" width="150" height="56" rx="6" />
      <text class="t bold c" x="665" y="154">实例 2</text>
      <text class="t3 c" x="665" y="174">持有 B 的连接</text>

      <line class="l" x1="479" y1="88" x2="479" y2="130" />
      <text class="t3" x="486" y="114">连接</text>
      <line class="l-green" x1="665" y1="130" x2="665" y2="90" marker-end="url(#csr-ag)" />
      <text class="t3 tg" x="672" y="114">送达</text>

      <rect class="n-warn" x="470" y="240" width="204" height="56" rx="6" />
      <text class="t bold c" x="572" y="262">Redis 背板</text>
      <text class="t3 c" x="572" y="282">按组转发到每个实例</text>

      <line class="l-brand" x1="479" y1="188" x2="479" y2="238" marker-end="url(#csr-ab)" />
      <text class="t3 tb" x="486" y="218">推给 B 的用户组</text>
      <line class="l-brand" x1="665" y1="240" x2="665" y2="190" marker-end="url(#csr-ab)" />
    </svg>
  </DiagramFrame>
</template>
