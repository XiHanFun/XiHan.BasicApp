<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="上：两端能互相打通时媒体直连；下：打不通时媒体经 TURN 转发。两种情形信令都经后端的聊天 Hub，TURN 凭据由后端按共享密钥现签" :width="760" :min-width="608">
    <svg viewBox="0 0 760 424" role="img" aria-label="WebRTC 直连与经 TURN 中继的对比">
      <defs>
        <marker id="dtp-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dtp-g" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dtp-w" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-warn" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 上半：直连 -->
      <rect class="zone" x="8" y="8" width="744" height="188" rx="10" />
      <text class="t2 bold" x="22" y="30">直连：两端能互相打通（同一网段，或 NAT 允许打洞）</text>

      <rect class="n-soft" x="270" y="44" width="220" height="48" rx="8" />
      <text class="t bold c" x="380" y="64">后端 · 聊天 Hub</text>
      <text class="t3 c" x="380" y="82">只转发信令，不经手媒体</text>

      <rect class="n-brand" x="24" y="104" width="150" height="56" rx="8" />
      <text class="t bold c" x="99" y="128">浏览器 A</text>
      <text class="t3 c" x="99" y="147">麦克风 · 摄像头 · 屏幕</text>

      <rect class="n-brand" x="586" y="104" width="150" height="56" rx="8" />
      <text class="t bold c" x="661" y="128">浏览器 B</text>
      <text class="t3 c" x="661" y="147">麦克风 · 摄像头 · 屏幕</text>

      <line class="l dash" x1="174" y1="112" x2="268" y2="76" marker-start="url(#dtp-a)" marker-end="url(#dtp-a)" />
      <line class="l dash" x1="586" y1="112" x2="492" y2="76" marker-start="url(#dtp-a)" marker-end="url(#dtp-a)" />
      <text class="t3" x="186" y="80">信令</text>
      <text class="t3 e" x="574" y="80">信令</text>

      <line class="l-green thick" x1="176" y1="132" x2="584" y2="132" marker-start="url(#dtp-g)" marker-end="url(#dtp-g)" />
      <text class="t2 tg c" x="380" y="124">媒体直连（UDP，SRTP 加密）</text>

      <rect class="n-gray" x="270" y="146" width="220" height="36" rx="8" />
      <text class="t2 c" x="380" y="168">STUN：问出自己的公网地址</text>
      <line class="l dash" x1="174" y1="152" x2="268" y2="164" marker-end="url(#dtp-a)" />
      <line class="l dash" x1="586" y1="152" x2="492" y2="164" marker-end="url(#dtp-a)" />

      <!-- 下半：经 TURN -->
      <rect class="zone" x="8" y="212" width="744" height="204" rx="10" />
      <text class="t2 bold" x="22" y="234">经 TURN 中继：一端在对称型 NAT 后，或防火墙只放行出站 TCP 443</text>

      <rect class="n-soft" x="270" y="248" width="220" height="48" rx="8" />
      <text class="t bold c" x="380" y="268">后端签发限时凭据</text>
      <text class="t3 c" x="380" y="286">操作 chat-calls.ice-servers</text>

      <rect class="n-warn" x="270" y="322" width="220" height="72" rx="8" />
      <text class="t bold c" x="380" y="344">TURN 中继（coturn）</text>
      <text class="t3 c" x="380" y="362">3478 UDP/TCP · 5349 TLS</text>
      <text class="t3 c" x="380" y="380">中继端口段（UDP）</text>

      <line class="l dash" x1="380" y1="296" x2="380" y2="320" />
      <text class="t3" x="388" y="313">同一个 TurnSecret</text>

      <rect class="n-brand" x="24" y="300" width="150" height="56" rx="8" />
      <text class="t bold c" x="99" y="324">浏览器 A</text>
      <text class="t3 c" x="99" y="343">取 ICE 服务器与凭据</text>

      <rect class="n-brand" x="586" y="300" width="150" height="56" rx="8" />
      <text class="t bold c" x="661" y="324">浏览器 B</text>
      <text class="t3 c" x="661" y="343">取 ICE 服务器与凭据</text>

      <line class="l dash" x1="174" y1="306" x2="268" y2="274" marker-end="url(#dtp-a)" />
      <line class="l dash" x1="586" y1="306" x2="492" y2="274" marker-end="url(#dtp-a)" />
      <text class="t3" x="190" y="284">取凭据</text>

      <line class="l-warn thick" x1="176" y1="348" x2="268" y2="348" marker-start="url(#dtp-w)" marker-end="url(#dtp-w)" />
      <line class="l-warn thick" x1="492" y1="348" x2="584" y2="348" marker-start="url(#dtp-w)" marker-end="url(#dtp-w)" />
      <text class="t3 tw c" x="380" y="408">媒体经中继转发，进出都占中继的带宽</text>
    </svg>
  </DiagramFrame>
</template>
