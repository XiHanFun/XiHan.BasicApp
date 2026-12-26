<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="数据库拓扑：平台库主库放平台库实体、共库租户的数据与框架记录，会写的工作单元与钉主库的读都走它；配了从库时，只读工作单元的读按权重分到从库。独立库租户的租户库实体落在各自的库里，连接串以密文存在平台库的租户目录，解密后作为 shard 连接" :width="800" :min-width="640">
    <svg viewBox="0 0 800 430" role="img" aria-label="平台库、从库与租户独立库的拓扑">
      <defs>
        <marker id="adt-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="adt-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="adt-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="adt-aw" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-warn" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <rect class="n" x="200" y="20" width="400" height="60" rx="6" />
      <text class="t bold c" x="400" y="44">后端实例（一个或多个）</text>
      <text class="t2 c" x="400" y="66">调用 → 工作单元 → 按实体落点选连接</text>

      <rect class="zone" x="16" y="130" width="470" height="290" rx="8" />
      <rect class="zone" x="506" y="130" width="278" height="290" rx="8" />

      <path class="l-brand" d="M260 82 V110 H176 V166" fill="none" marker-end="url(#adt-ab)" />
      <text class="t3" x="182" y="104">读写 · 读主库</text>
      <line class="l dash" x1="410" y1="82" x2="410" y2="166" marker-end="url(#adt-a)" />
      <text class="t3" x="416" y="104">只读的读</text>
      <path class="l-green" d="M540 82 V110 H645 V166" fill="none" marker-end="url(#adt-ag)" />
      <text class="t3" x="552" y="104">独立库租户的调用</text>

      <rect class="n-brand" x="36" y="170" width="280" height="170" rx="6" />
      <text class="t bold c" x="176" y="194">平台库主库（default 连接）</text>
      <text class="t2 c" x="176" y="222">平台库实体：账号、角色、租户、菜单…</text>
      <text class="t2 c" x="176" y="246">共库租户的租户库实体（按 tenant_id）</text>
      <text class="t2 c" x="176" y="270">框架记录：租户目录、发件箱等</text>
      <text class="t2 c" x="176" y="294">sys_version 结构版本台账</text>
      <text class="t3 c" x="176" y="320">租户目录里存独立库连接串（密文）</text>

      <rect class="n-soft" x="340" y="170" width="126" height="70" rx="6" />
      <text class="t bold c" x="403" y="198">从库 1</text>
      <text class="t3 c" x="403" y="222">按 HitRate 分读</text>
      <rect class="n-soft" x="340" y="260" width="126" height="70" rx="6" />
      <text class="t bold c" x="403" y="288">从库 2</text>
      <text class="t3 c" x="403" y="312">按 HitRate 分读</text>
      <line class="l dash" x1="318" y1="205" x2="338" y2="205" marker-end="url(#adt-a)" />
      <line class="l dash" x1="318" y1="295" x2="338" y2="295" marker-end="url(#adt-a)" />

      <rect class="n-green" x="526" y="170" width="238" height="70" rx="6" />
      <text class="t bold c" x="645" y="196">租户 A 的独立库</text>
      <text class="t2 c" x="645" y="222">该租户的租户库实体 · sys_version</text>
      <rect class="n-green" x="526" y="256" width="238" height="70" rx="6" />
      <text class="t bold c" x="645" y="282">租户 B 的独立库</text>
      <text class="t2 c" x="645" y="308">库类型可以与平台库不同</text>

      <path class="l-warn dash" d="M250 342 V362 H700 V330" fill="none" marker-end="url(#adt-aw)" />
      <text class="t3" x="526" y="382">解密租户目录里的连接串，建 shard 连接</text>

      <text class="t2 bold" x="36" y="406">平台库 XiHan:Bindings:db · 从库 BasicApp:Database:Replicas</text>
      <text class="t3" x="36" y="386">从库由数据库自己复制（虚线），应用只分读</text>
      <text class="t2 bold" x="526" y="406">每个独立库租户一个库，不配从库</text>
    </svg>
  </DiagramFrame>
</template>
