<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="在线备份的一致性：库是 T0 时刻的快照，文件包是 T1 到 T2 之间逐个读出的；先库后文件时，窗口内的上传只多出孤立对象，窗口内的删除会留下读不到的记录" :width="820" :min-width="660">
    <svg viewBox="0 0 820 256" role="img" aria-label="数据库与文件备份的时间窗口">
      <defs>
        <marker id="dops-bwd-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 数据库 -->
      <text class="t bold" x="12" y="60">数据库</text>
      <rect class="n-brand" x="170" y="36" width="220" height="44" rx="6" />
      <text class="t2 bold c mono" x="280" y="52">pg_dump</text>
      <text class="t3 c" x="280" y="70">内容是 T0 时刻的一致快照</text>

      <!-- 文件 -->
      <text class="t bold mono" x="12" y="112">/app/data</text>
      <rect class="n-green" x="390" y="88" width="200" height="44" rx="6" />
      <text class="t2 bold c mono" x="490" y="104">tar</text>
      <text class="t3 c" x="490" y="122">每个文件取读到时的内容</text>

      <!-- 窗口内的变化 -->
      <text class="t2 bold" x="12" y="166">窗口内的变化</text>
      <rect class="n-soft" x="170" y="142" width="205" height="46" rx="6" />
      <text class="t3 c" x="272" y="158">上传：包里有对象、库里没记录</text>
      <text class="t3 c" x="272" y="176">多出孤立对象，无害</text>
      <rect class="n-soft" x="385" y="142" width="205" height="46" rx="6" />
      <text class="t3 c" x="487" y="158">删除：库里有记录、对象已删</text>
      <text class="t3 c td" x="487" y="176">这条文件还原后读不到</text>

      <!-- 时间轴 -->
      <line class="l" x1="150" y1="208" x2="640" y2="208" marker-end="url(#dops-bwd-a)" />
      <line class="l" x1="170" y1="202" x2="170" y2="214" />
      <line class="l" x1="390" y1="202" x2="390" y2="214" />
      <line class="l" x1="590" y1="202" x2="590" y2="214" />
      <text class="t3 c" x="170" y="230">T0 开始导出库</text>
      <text class="t3 c" x="390" y="230">T1 开始打包文件</text>
      <text class="t3 c" x="590" y="230">T2 完成</text>

      <!-- 完全一致的做法 -->
      <rect class="n-warn" x="660" y="36" width="148" height="152" rx="6" />
      <text class="t bold c" x="734" y="60">要完全一致</text>
      <text class="t3 c" x="734" y="86">先停掉后端再备份</text>
      <text class="t3 c" x="734" y="104">停机期间没有写入</text>
      <text class="t3 c" x="734" y="134">或在存储层给库卷</text>
      <text class="t3 c" x="734" y="152">与数据卷同时打快照</text>

      <text class="t3" x="150" y="250">先库后文件；反过来，窗口内上传的文件会只有记录、没有内容</text>
    </svg>
  </DiagramFrame>
</template>
