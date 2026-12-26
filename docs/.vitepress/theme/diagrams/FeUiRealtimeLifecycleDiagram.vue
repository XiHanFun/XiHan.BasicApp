<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一条 Hub 连接的生命周期：有令牌才建连，401 先刷新令牌重试一次；连上后断线交给自动重连，建连失败或连接已关闭由每 15 秒的兜底重试接着连；令牌清除即整条拆掉" :width="760" :min-width="610">
    <svg viewBox="0 0 760 404" role="img" aria-label="SignalR 连接的建立、重连与断开">
      <defs>
        <marker id="furl-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="furl-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="furl-ad" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-danger" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 上排 -->
      <rect class="n-danger" x="16" y="36" width="150" height="60" rx="8" />
      <text class="t bold c" x="91" y="60">刷新失败</text>
      <text class="t2 c" x="91" y="80">清会话，重连随之停止</text>

      <rect class="n-purple" x="200" y="36" width="170" height="60" rx="8" />
      <text class="t bold c" x="285" y="60">negotiate 返回 401</text>
      <text class="t2 c" x="285" y="80">刷新令牌后重试一次</text>

      <rect class="n-gray" x="588" y="36" width="156" height="60" rx="8" />
      <text class="t bold c" x="666" y="60">登出 · 令牌清除</text>
      <text class="t2 c" x="666" y="80">断开、清掉监听与定时器</text>

      <!-- 中排 -->
      <rect class="n-gray" x="16" y="160" width="150" height="60" rx="8" />
      <text class="t bold c" x="91" y="184">未连接</text>
      <text class="t2 c" x="91" y="204">没有令牌时不发起</text>

      <rect class="n" x="200" y="160" width="170" height="60" rx="8" />
      <text class="t bold c" x="285" y="184">建连</text>
      <text class="t2 c" x="285" y="204">WebSocket → SSE → 长轮询</text>

      <rect class="n-green" x="420" y="160" width="140" height="60" rx="8" />
      <text class="t bold c" x="490" y="184">已连接</text>
      <text class="t2 c" x="490" y="204">已注册的监听都绑上</text>

      <rect class="n-danger" x="588" y="160" width="156" height="60" rx="8" />
      <text class="t bold c mono" x="666" y="184">ForceLogout</text>
      <text class="t2 c" x="666" y="204">断开、清会话、提示后退出</text>

      <!-- 下排 -->
      <rect class="n-soft" x="200" y="290" width="170" height="72" rx="8" />
      <text class="t bold c" x="285" y="312">兜底重试</text>
      <text class="t2 c" x="285" y="332">每 15 秒再建一次连接</text>
      <text class="t3 c" x="285" y="350">建连失败或连接已关闭时</text>

      <rect class="n-warn" x="420" y="290" width="140" height="72" rx="8" />
      <text class="t bold c" x="490" y="312">自动重连</text>
      <text class="t2 c" x="490" y="332">1、2、5、10 秒</text>
      <text class="t3 c" x="490" y="350">之后每 30 秒</text>

      <rect class="n-brand" x="588" y="290" width="156" height="72" rx="8" />
      <text class="t bold c" x="666" y="312">灵动岛</text>
      <text class="t2 c" x="666" y="332">断开超过 12 秒才提示</text>
      <text class="t3 c" x="666" y="350">恢复后提示已恢复</text>

      <!-- 连线 -->
      <line class="l" x1="166" y1="190" x2="198" y2="190" marker-end="url(#furl-a)" />
      <text class="t3 c" x="182" y="182">登录</text>
      <line class="l-green" x1="370" y1="190" x2="418" y2="190" marker-end="url(#furl-ag)" />
      <text class="t3 tg c" x="394" y="182">成功</text>

      <line class="l" x1="285" y1="160" x2="285" y2="98" marker-end="url(#furl-a)" />
      <text class="t3" x="291" y="132">401</text>
      <line class="l-danger" x1="200" y1="66" x2="168" y2="66" marker-end="url(#furl-ad)" />
      <path class="l-green" d="M370 66 H490 V158" marker-end="url(#furl-ag)" />
      <text class="t3 tg" x="380" y="58">刷新成功</text>

      <line class="l" x1="260" y1="220" x2="260" y2="288" marker-end="url(#furl-a)" />
      <text class="t3" x="232" y="258">失败</text>
      <line class="l" x1="320" y1="288" x2="320" y2="222" marker-end="url(#furl-a)" />
      <text class="t3" x="326" y="258">到点</text>

      <line class="l" x1="460" y1="220" x2="460" y2="288" marker-end="url(#furl-a)" />
      <text class="t3" x="432" y="258">断线</text>
      <line class="l-green" x1="530" y1="288" x2="530" y2="222" marker-end="url(#furl-ag)" />
      <text class="t3 tg" x="536" y="258">恢复</text>
      <line class="l" x1="560" y1="326" x2="586" y2="326" marker-end="url(#furl-a)" />

      <line class="l-danger" x1="560" y1="190" x2="586" y2="190" marker-end="url(#furl-ad)" />
      <path class="l dash" d="M540 160 V66 H586" marker-end="url(#furl-a)" />

      <text class="t3" x="16" y="392">两条 Hub 各持一条连接；灵动岛与 ForceLogout 只在通知 Hub 上，聊天每次连上（含重连）重取会话、成员与通话</text>
    </svg>
  </DiagramFrame>
</template>
