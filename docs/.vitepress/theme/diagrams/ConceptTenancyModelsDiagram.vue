<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="三种租户数据隔离模型：从左到右隔离越来越强，成本与运维负担也越来越重；本应用提供左右两种，可以按租户选择" :width="760" :min-width="610">
    <svg viewBox="0 0 760 360" role="img" aria-label="共享库共享表、共享库独立 schema、独立库三种隔离模型">
      <defs>
        <marker id="ctm-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 共享库共享表 -->
      <rect class="zone" x="10" y="10" width="240" height="250" rx="10" />
      <text class="t bold c" x="130" y="34">共享库、共享表</text>
      <rect class="n" x="30" y="48" width="200" height="152" rx="8" />
      <text class="t2" x="42" y="68">一个数据库</text>
      <rect class="n-soft" x="42" y="78" width="176" height="110" rx="6" />
      <text class="t3 bold mono" x="54" y="98">orders</text>
      <text class="t3 tb" x="54" y="118">租户 A · 订单 1001</text>
      <text class="t3 tg" x="54" y="136">租户 B · 订单 2001</text>
      <text class="t3 tb" x="54" y="154">租户 A · 订单 1002</text>
      <text class="t3 tw" x="54" y="172">租户 C · 订单 3001</text>
      <text class="t3 c" x="130" y="222">每行带 tenant_id 列</text>
      <text class="t3 c" x="130" y="240">每条查询都要按它过滤</text>

      <!-- 共享库独立 schema -->
      <rect class="zone" x="260" y="10" width="240" height="250" rx="10" />
      <text class="t bold c" x="380" y="34">共享库、独立 schema</text>
      <rect class="n" x="280" y="48" width="200" height="152" rx="8" />
      <text class="t2" x="292" y="68">一个数据库</text>
      <rect class="n-soft" x="292" y="78" width="176" height="32" rx="6" />
      <text class="t3 tb" x="304" y="98">schema a · orders</text>
      <rect class="n-soft" x="292" y="116" width="176" height="32" rx="6" />
      <text class="t3 tg" x="304" y="136">schema b · orders</text>
      <rect class="n-soft" x="292" y="154" width="176" height="32" rx="6" />
      <text class="t3 tw" x="304" y="174">schema c · orders</text>
      <text class="t3 c" x="380" y="222">每个租户一个 schema</text>
      <text class="t3 c" x="380" y="240">连接时切到该租户的 schema</text>

      <!-- 独立库 -->
      <rect class="zone" x="510" y="10" width="240" height="250" rx="10" />
      <text class="t bold c" x="630" y="34">独立库</text>
      <rect class="n" x="530" y="48" width="200" height="44" rx="8" />
      <text class="t2 bold tb" x="542" y="67">库 a</text>
      <text class="t3" x="542" y="84">orders 只有租户 A 的行</text>
      <rect class="n" x="530" y="102" width="200" height="44" rx="8" />
      <text class="t2 bold tg" x="542" y="121">库 b</text>
      <text class="t3" x="542" y="138">orders 只有租户 B 的行</text>
      <rect class="n" x="530" y="156" width="200" height="44" rx="8" />
      <text class="t2 bold tw" x="542" y="175">库 c</text>
      <text class="t3" x="542" y="192">orders 只有租户 C 的行</text>
      <text class="t3 c" x="630" y="222">每个租户一个数据库</text>
      <text class="t3 c" x="630" y="240">按租户解析连接串</text>

      <!-- 本应用 -->
      <rect class="n-brand" x="30" y="272" width="200" height="30" rx="6" />
      <text class="t2 c m" x="130" y="287">本应用：Field（缺省）</text>
      <rect class="n-gray dash" x="280" y="272" width="200" height="30" rx="6" />
      <text class="t2 c m" x="380" y="287">本应用不提供</text>
      <rect class="n-brand" x="530" y="272" width="200" height="30" rx="6" />
      <text class="t2 c m" x="630" y="287">本应用：Database</text>

      <!-- 取舍轴 -->
      <line class="l-brand" x1="30" y1="322" x2="728" y2="322" marker-start="url(#ctm-ab)" marker-end="url(#ctm-ab)" />
      <text class="t3" x="30" y="346">隔离较弱 · 成本最低 · 一次升级全部租户</text>
      <text class="t3 e" x="730" y="346">隔离最强 · 成本最高 · 逐库升级与备份</text>
    </svg>
  </DiagramFrame>
</template>
