<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一个权限码的合并次序：用户本人的 Deny 压过一切；角色上的 Deny 只拿走它所在的那条角色链（角色连同它的上级），别的角色照样能给出" :width="760" :min-width="610">
    <svg viewBox="0 0 760 320" role="img" aria-label="授予与拒绝的合并次序">
      <defs>
        <marker id="agm-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="agm-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="agm-ad" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-danger" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 判定次序 -->
      <rect class="n" x="20" y="20" width="320" height="44" rx="8" />
      <text class="t c m" x="180" y="42">用户本人在这个码或 * 上有 Deny？</text>
      <line class="l-danger" x1="340" y1="42" x2="378" y2="42" marker-end="url(#agm-ad)" />
      <text class="t3 c" x="358" y="36">是</text>
      <rect class="n-danger" x="380" y="24" width="90" height="36" rx="6" />
      <text class="t bold c m" x="425" y="42">不持有</text>

      <line class="l" x1="180" y1="64" x2="180" y2="90" marker-end="url(#agm-a)" />
      <text class="t3" x="188" y="82">否</text>

      <rect class="n" x="20" y="92" width="320" height="44" rx="8" />
      <text class="t c m" x="180" y="114">用户本人有 Grant，或受委托了这个码？</text>
      <line class="l-green" x1="340" y1="114" x2="378" y2="114" marker-end="url(#agm-ag)" />
      <text class="t3 c" x="358" y="108">是</text>
      <rect class="n-green" x="380" y="96" width="90" height="36" rx="6" />
      <text class="t bold c m" x="425" y="114">持有</text>

      <line class="l" x1="180" y1="136" x2="180" y2="162" marker-end="url(#agm-a)" />
      <text class="t3" x="188" y="154">否</text>

      <rect class="n" x="20" y="164" width="320" height="56" rx="8" />
      <text class="t c" x="180" y="186">有一条角色链没有 Deny 且有 Grant？</text>
      <text class="t3 c" x="180" y="206">持有或受委托的角色，各连同它的上级</text>
      <line class="l-green" x1="340" y1="192" x2="378" y2="192" marker-end="url(#agm-ag)" />
      <text class="t3 c" x="358" y="186">是</text>
      <rect class="n-green" x="380" y="174" width="90" height="36" rx="6" />
      <text class="t bold c m" x="425" y="192">持有</text>

      <line class="l" x1="180" y1="220" x2="180" y2="246" marker-end="url(#agm-a)" />
      <text class="t3" x="188" y="238">否</text>
      <rect class="n-danger" x="135" y="248" width="90" height="36" rx="6" />
      <text class="t bold c m" x="180" y="266">不持有</text>

      <!-- 例子 -->
      <rect class="zone" x="500" y="12" width="248" height="296" rx="10" />
      <text class="t2 bold" x="514" y="34">例：某人持有「销售」与「经理」</text>

      <rect class="n-danger" x="514" y="50" width="100" height="40" rx="6" />
      <text class="t c m" x="564" y="70">销售 · Deny</text>
      <line class="l" x1="614" y1="70" x2="632" y2="70" marker-end="url(#agm-a)" />
      <rect class="n-green" x="634" y="50" width="100" height="40" rx="6" />
      <text class="t c m" x="684" y="70">员工 · Grant</text>
      <text class="t3" x="640" y="104">上级</text>
      <text class="t2 td" x="514" y="116">链 1 不给出：链上有 Deny</text>

      <rect class="n-green" x="514" y="136" width="100" height="40" rx="6" />
      <text class="t c m" x="564" y="156">经理 · Grant</text>
      <text class="t2 tg" x="514" y="198">链 2 给出</text>

      <rect class="n-green" x="514" y="216" width="220" height="40" rx="6" />
      <text class="t bold c m" x="624" y="236">结论：持有</text>
      <text class="t3" x="514" y="280">用户本人再加一条 Deny，</text>
      <text class="t3" x="514" y="296">结论即变成不持有</text>
    </svg>
  </DiagramFrame>
</template>
