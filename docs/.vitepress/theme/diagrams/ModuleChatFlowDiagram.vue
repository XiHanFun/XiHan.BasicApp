<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="消息先在事务里取序号落库，提交之后再推给成员；通话的状态走 HTTP 操作，信令经聊天 Hub 转发，媒体在浏览器之间直连，不通时经 TURN 中继" :min-width="640">
    <svg viewBox="0 0 780 470" role="img" aria-label="聊天消息与通话信令的流向">
      <defs>
        <marker id="mcf-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mcf-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mcf-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 消息 -->
      <rect class="zone" x="16" y="16" width="748" height="140" rx="10" />
      <text class="t2" x="30" y="36">消息：先落库，提交之后推送</text>
      <rect class="n" x="30" y="56" width="110" height="60" rx="8" />
      <text class="t bold c" x="85" y="80">发送端</text>
      <text class="t3 c mono" x="85" y="100">send</text>
      <rect class="n-brand" x="186" y="50" width="210" height="72" rx="8" />
      <text class="t bold c" x="291" y="72">同一个事务</text>
      <text class="t3 c" x="291" y="92">会话行加一取序号（行锁排先后）</text>
      <text class="t3 c" x="291" y="110">写消息、成员未读加一</text>
      <rect class="n-soft" x="442" y="56" width="130" height="60" rx="8" />
      <text class="t bold c" x="507" y="80">提交之后</text>
      <text class="t3 c" x="507" y="100">按成员点发</text>
      <rect class="n" x="618" y="50" width="132" height="72" rx="8" />
      <text class="t bold c" x="684" y="72">成员的各个连接</text>
      <text class="t3 c mono" x="684" y="92">ReceiveChatMessage</text>
      <text class="t3 c" x="684" y="110">跨实例经 Redis</text>
      <line class="l-brand" x1="140" y1="86" x2="184" y2="86" marker-end="url(#mcf-ab)" />
      <line class="l" x1="396" y1="86" x2="440" y2="86" marker-end="url(#mcf-a)" />
      <line class="l" x1="572" y1="86" x2="616" y2="86" marker-end="url(#mcf-a)" />
      <text class="t3" x="186" y="144">断线回来按序号游标取 history 补齐；已读位只前移，推给全体成员</text>

      <!-- 通话 -->
      <rect class="zone" x="16" y="172" width="748" height="286" rx="10" />
      <text class="t2" x="30" y="192">通话：HTTP 管状态，Hub 转信令，媒体不经服务端</text>
      <rect class="n" x="40" y="204" width="120" height="36" rx="8" />
      <text class="t bold c m" x="100" y="222">浏览器 A（发起）</text>
      <rect class="n-brand" x="310" y="204" width="160" height="36" rx="8" />
      <text class="t bold c m" x="390" y="222">Chat 包与聊天 Hub</text>
      <rect class="n" x="620" y="204" width="120" height="36" rx="8" />
      <text class="t bold c m" x="680" y="222">浏览器 B（受邀）</text>
      <line class="l dash" x1="100" y1="240" x2="100" y2="380" />
      <line class="l dash" x1="390" y1="240" x2="390" y2="380" />
      <line class="l dash" x1="680" y1="240" x2="680" y2="380" />

      <line class="l-brand" x1="100" y1="262" x2="388" y2="262" marker-end="url(#mcf-ab)" />
      <text class="t3 c mono" x="244" y="256">chat-calls.start</text>
      <line class="l dash" x1="390" y1="284" x2="678" y2="284" marker-end="url(#mcf-a)" />
      <text class="t3 c" x="535" y="278">ChatCallChanged：响铃</text>
      <line class="l-brand" x1="680" y1="310" x2="392" y2="310" marker-end="url(#mcf-ab)" />
      <text class="t3 c mono" x="535" y="304">chat-calls.accept</text>
      <line class="l dash" x1="390" y1="332" x2="102" y2="332" marker-end="url(#mcf-a)" />
      <text class="t3 c" x="244" y="326">ChatCallChanged：接通</text>
      <line class="l" x1="102" y1="360" x2="388" y2="360" marker-start="url(#mcf-a)" marker-end="url(#mcf-a)" />
      <line class="l" x1="392" y1="360" x2="678" y2="360" marker-start="url(#mcf-a)" marker-end="url(#mcf-a)" />
      <text class="t3 c" x="244" y="354">CallSignal · ChatCallSignal</text>
      <text class="t3 c" x="535" y="354">offer / answer、ICE 候选，不落库</text>

      <line class="l-green thick" x1="100" y1="396" x2="680" y2="396" marker-start="url(#mcf-ag)" marker-end="url(#mcf-ag)" />
      <text class="t3 c" x="390" y="390">媒体：WebRTC 直连</text>
      <rect class="n-gray" x="320" y="414" width="140" height="32" rx="6" />
      <text class="t3 c m" x="390" y="430">STUN 探地址 · TURN 中继</text>
      <path class="l dash" d="M100 396 V430 H318" marker-end="url(#mcf-a)" />
      <path class="l dash" d="M680 396 V430 H462" marker-end="url(#mcf-a)" />
      <text class="t3" x="112" y="424">直连不通时经中继</text>
    </svg>
  </DiagramFrame>
</template>
