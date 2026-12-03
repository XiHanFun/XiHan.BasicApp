<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";

const levels = [
  { base: "AppEntity", baseCols: "id · concurrency_stamp", tenant: "TenantScopedEntity" },
  { base: "AppRecord", baseCols: "+ created_at · created_by", tenant: "TenantScopedRecord" },
  { base: "AppAuditedEntity", baseCols: "+ 修改时间与修改人、软删除三列", tenant: "TenantScopedAuditedEntity" },
  { base: "AppAggregateRoot", baseCols: "+ 领域事件缓冲（不落库）", tenant: "TenantScopedAggregateRoot" },
];
</script>

<template>
  <DiagramFrame caption="实体基类的继承关系，箭头指向基类：左列一层套一层，越往下字段越多；右列各自继承左边同一层，只多一列 tenant_id（实现 IMultiTenant），只用于租户库实体。高亮的 AppAuditedEntity 是缺省选择；平台库实体用左列，需要分平台与租户两侧时再实现 IOwnedByTenant" :min-width="610">
    <svg viewBox="0 0 760 400" role="img" aria-label="实体基类的继承树">
      <defs>
        <marker id="aet-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="aet-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <text class="t2 bold" x="40" y="30">平台库实体的基类（可再实现 IOwnedByTenant）</text>
      <text class="t2 bold" x="460" y="30">租户库实体的基类</text>

      <g v-for="(level, i) in levels" :key="level.base">
        <rect :class="i === 2 ? 'n-brand' : 'n'" x="40" :y="50 + i * 90" width="262" height="56" rx="6" />
        <text class="t bold mono c" x="171" :y="72 + i * 90">{{ level.base }}</text>
        <text class="t2 c" x="171" :y="94 + i * 90">{{ level.baseCols }}</text>

        <rect class="n-green" x="460" :y="50 + i * 90" width="262" height="56" rx="6" />
        <text class="t bold mono c" x="591" :y="72 + i * 90">{{ level.tenant }}</text>
        <text class="t2 c" x="591" :y="94 + i * 90">+ tenant_id（IMultiTenant）</text>

        <line class="l-brand" x1="458" :y1="78 + i * 90" x2="304" :y2="78 + i * 90" marker-end="url(#aet-ab)" />
        <line v-if="i > 0" class="l" x1="171" :y1="50 + i * 90" x2="171" :y2="108 + (i - 1) * 90" marker-end="url(#aet-a)" />
      </g>

      <text class="t3" x="190" y="126">继承</text>
      <text class="t3 c" x="381" y="72">继承</text>
    </svg>
  </DiagramFrame>
</template>
