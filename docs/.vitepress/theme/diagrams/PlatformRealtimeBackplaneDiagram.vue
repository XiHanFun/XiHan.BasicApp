<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="推送随提交发出：操作里只暂存，提交成功后按组发给 SignalR；配了 Redis 时经背板送到其他实例上的同组连接，各实例的连接快照也写进共享缓存供在线状态汇总" :width="880" :min-width="700">
    <svg viewBox="0 0 880 400" role="img" aria-label="Hub 推送与 Redis 背板">
      <defs>
        <marker id="prb-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="prb-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 实例 A -->
      <rect class="zone" x="16" y="16" width="404" height="238" rx="10" />
      <text class="t2" x="30" y="36">实例 A（处理这次写操作）</text>

      <rect class="n" x="30" y="52" width="170" height="60" rx="8" />
      <text class="t bold c" x="115" y="76">写操作</text>
      <text class="t3 c" x="115" y="96">SendAsync 只暂存</text>

      <rect class="n-brand" x="234" y="52" width="170" height="60" rx="8" />
      <text class="t bold c" x="319" y="76">提交后发出</text>
      <text class="t3 c" x="319" y="96">RealtimeDispatchMiddleware</text>

      <rect class="n-soft" x="30" y="168" width="170" height="60" rx="8" />
      <text class="t bold c" x="115" y="192">本实例的连接</text>
      <text class="t3 c" x="115" y="212">同一用户的端 1</text>

      <rect class="n" x="234" y="168" width="170" height="60" rx="8" />
      <text class="t bold c" x="319" y="192">SignalR Hub</text>
      <text class="t3 c" x="319" y="212">按会话、用户、侧的组发</text>

      <line class="l" x1="200" y1="82" x2="232" y2="82" marker-end="url(#prb-a)" />
      <line class="l-brand" x1="319" y1="112" x2="319" y2="166" marker-end="url(#prb-ab)" />
      <text class="t3" x="326" y="144">回滚即丢弃</text>
      <line class="l-brand" x1="234" y1="198" x2="202" y2="198" marker-end="url(#prb-ab)" />

      <!-- 实例 B -->
      <rect class="zone" x="460" y="16" width="404" height="238" rx="10" />
      <text class="t2" x="474" y="36">实例 B</text>

      <rect class="n" x="476" y="168" width="170" height="60" rx="8" />
      <text class="t bold c" x="561" y="192">SignalR Hub</text>
      <text class="t3 c" x="561" y="212">同名的组</text>

      <rect class="n-soft" x="680" y="168" width="170" height="60" rx="8" />
      <text class="t bold c" x="765" y="192">本实例的连接</text>
      <text class="t3 c" x="765" y="212">同一用户的端 2</text>

      <line class="l-brand" x1="646" y1="198" x2="678" y2="198" marker-end="url(#prb-ab)" />

      <!-- Redis -->
      <rect class="n-brand" x="250" y="300" width="380" height="84" rx="8" />
      <text class="t bold c" x="440" y="324">Redis（配了缓存绑定 cache 才有）</text>
      <text class="t2 c" x="440" y="346">SignalR 背板：频道前缀 KeyPrefix + realtime:</text>
      <text class="t2 c" x="440" y="368">在线快照：每个实例一个键，15 秒心跳续期</text>

      <path class="l-brand" d="M319 228 V264 Q319 270 325 270 H360 V298" marker-end="url(#prb-ab)" />
      <path class="l-brand" d="M520 298 V270 H555 Q561 270 561 264 V230" marker-end="url(#prb-ab)" />

      <text class="t3" x="16" y="290">没配 Redis：推送与组都在进程内，</text>
      <text class="t3" x="16" y="306">只有实例 A 上的连接收得到</text>
    </svg>
  </DiagramFrame>
</template>
