<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="两种发号方式：严格连续每次都锁规则行，号码连续递增，吞吐受这一行的锁限制；号段模式一次取一段放在本进程里发，只有号段用完才锁规则行，号码不重复但多实例之间不按时间递增" :min-width="720">
    <svg viewBox="0 0 900 400" role="img" aria-label="严格连续与号段模式的发号对比">
      <defs>
        <marker id="pnb-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pnb-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 严格连续 -->
      <rect class="zone" x="16" y="16" width="420" height="320" rx="10" />
      <text class="t bold" x="30" y="40">严格连续（Strict，缺省）</text>

      <rect class="n" x="30" y="58" width="120" height="40" rx="8" />
      <text class="t2 c" x="90" y="83">发号请求 1</text>
      <rect class="n" x="30" y="108" width="120" height="40" rx="8" />
      <text class="t2 c" x="90" y="133">发号请求 2</text>
      <rect class="n" x="30" y="158" width="120" height="40" rx="8" />
      <text class="t2 c" x="90" y="183">发号请求 3</text>

      <rect class="n-brand" x="220" y="58" width="200" height="140" rx="8" />
      <text class="t bold c" x="320" y="80">每次一个独立事务</text>
      <text class="t3 c" x="320" y="104">加锁更新规则行</text>
      <text class="t3 c" x="320" y="124">查幂等、翻转周期</text>
      <text class="t3 c" x="320" y="144">推进流水、写发号记录</text>
      <text class="t3 c" x="320" y="164">提交，外层失败也不回收</text>
      <text class="t3 c" x="320" y="186">同一规则在这一行上排队</text>

      <line class="l" x1="150" y1="78" x2="218" y2="96" marker-end="url(#pnb-a)" />
      <line class="l" x1="150" y1="128" x2="218" y2="128" marker-end="url(#pnb-a)" />
      <line class="l" x1="150" y1="178" x2="218" y2="160" marker-end="url(#pnb-a)" />

      <rect class="n-green" x="30" y="226" width="390" height="40" rx="8" />
      <text class="t2 c mono" x="225" y="251">SO-20261203-0001 → 0002 → 0003</text>
      <line class="l" x1="320" y1="198" x2="320" y2="224" marker-end="url(#pnb-a)" />
      <text class="t3" x="30" y="290">适合：发票、凭证这类要求连续、可审计的编号</text>
      <text class="t3" x="30" y="310">代价：每个号都锁一次行，高并发时排队</text>

      <!-- 号段 -->
      <rect class="zone" x="464" y="16" width="420" height="320" rx="10" />
      <text class="t bold" x="478" y="40">号段（Segment）</text>

      <rect class="n-brand" x="574" y="58" width="200" height="56" rx="8" />
      <text class="t bold c" x="674" y="80">规则行</text>
      <text class="t3 c" x="674" y="100">当前值 = 已取走的段尾</text>

      <rect class="n-soft" x="478" y="160" width="190" height="70" rx="8" />
      <text class="t2 bold c" x="573" y="182">实例 A 的号段</text>
      <text class="t3 c mono" x="573" y="202">101 … 200</text>
      <text class="t3 c" x="573" y="220">在内存里接着发</text>

      <rect class="n-soft" x="680" y="160" width="190" height="70" rx="8" />
      <text class="t2 bold c" x="775" y="182">实例 B 的号段</text>
      <text class="t3 c mono" x="775" y="202">201 … 300</text>
      <text class="t3 c" x="775" y="220">在内存里接着发</text>

      <path class="l-brand" d="M624 114 V136 H573 V158" marker-end="url(#pnb-ab)" />
      <path class="l-brand" d="M724 114 V136 H775 V158" marker-end="url(#pnb-ab)" />
      <text class="t3 c" x="674" y="150">用完才锁一次行取下一段</text>

      <rect class="n-green" x="478" y="248" width="392" height="36" rx="8" />
      <text class="t2 c" x="674" y="271">A 发 101、102，B 发 201，A 再发 103：不重复，不按时间递增</text>
      <text class="t3" x="478" y="306">适合：订单号、流水号这类只要唯一、量大的编号</text>
      <text class="t3" x="478" y="326">代价：重启或周期翻转时手上没发出的号跳过</text>

      <text class="t3" x="16" y="364">两种方式发出的号都不回收：外层调用失败、号段作废都会留下空洞</text>
      <text class="t3" x="16" y="384">同一幂等键参数相同即重放上次的结果，参数不同即 SETTINGS_CONFLICT_013</text>
    </svg>
  </DiagramFrame>
</template>
