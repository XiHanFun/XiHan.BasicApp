<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="健康信息从哪来、到哪去：各 Provider 与包在本实例里周期探测，汇成本实例的聚合状态；探针只给总状态、匿名可访问，服务监控给逐项详情、要权限。维护模式挡住其余请求，但放行健康检查" :min-width="720">
    <svg viewBox="0 0 900 400" role="img" aria-label="健康项、聚合状态、探针与服务监控的关系">
      <defs>
        <marker id="phf-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="phf-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 一个实例 -->
      <rect class="zone" x="16" y="16" width="580" height="300" rx="10" />
      <text class="t2" x="30" y="36">一个后端实例</text>

      <!-- 健康项 -->
      <rect class="n-soft" x="30" y="50" width="220" height="252" rx="8" />
      <text class="t2 bold" x="44" y="72">健康项（周期探测）</text>
      <text class="t3 mono" x="44" y="96">persistence.sqlsugar.database</text>
      <text class="t3 mono" x="44" y="116">caching.redis.connection</text>
      <text class="t3 mono" x="44" y="136">messaging.*.connection</text>
      <text class="t3 mono" x="44" y="156">messaging.outbox.backlog</text>
      <text class="t3 mono" x="44" y="176">objectstorage.store.&lt;名&gt;</text>
      <text class="t3 mono" x="44" y="196">scheduling.database.leader</text>
      <text class="t3 mono" x="44" y="216">basicapp.schema</text>
      <text class="t3 mono" x="44" y="236">basicapp.plugins</text>
      <text class="t3" x="44" y="258">……以服务监控列出的为准</text>
      <text class="t3" x="44" y="284">各项自己报 Ready / Degraded</text>

      <!-- 聚合 -->
      <rect class="n-brand" x="300" y="110" width="170" height="104" rx="8" />
      <text class="t bold c" x="385" y="136">聚合状态</text>
      <text class="t2 c" x="385" y="158">Ready</text>
      <text class="t2 c" x="385" y="178">有一项降级即 Degraded</text>
      <text class="t3 c" x="385" y="198">启动失败为 Failed</text>
      <line class="l-brand" x1="250" y1="162" x2="298" y2="162" marker-end="url(#phf-ab)" />

      <!-- 维护模式 -->
      <rect class="n-warn" x="300" y="244" width="270" height="58" rx="8" />
      <text class="t2 bold c" x="435" y="266">维护模式（别的节点在升级共享库）</text>
      <text class="t3 c" x="435" y="288">其余请求 503，健康检查照常放行</text>

      <!-- 出口：探针 -->
      <rect class="n" x="640" y="50" width="244" height="104" rx="8" />
      <text class="t bold c" x="762" y="74">探针 /health/*</text>
      <text class="t3 c" x="762" y="96">startup · ready · live</text>
      <text class="t3 c" x="762" y="116">只给 status 与 state</text>
      <text class="t3 c" x="762" y="136">匿名、不经内核管道</text>
      <path class="l" d="M470 140 H600 Q606 140 606 134 V102 H638" marker-end="url(#phf-a)" />

      <!-- 出口：服务监控 -->
      <rect class="n" x="640" y="196" width="244" height="104" rx="8" />
      <text class="t bold c" x="762" y="220">服务监控 server.get</text>
      <text class="t3 c" x="762" y="242">逐项状态、错误码、数据</text>
      <text class="t3 c" x="762" y="262">另附运行信息（IHostMonitor）</text>
      <text class="t3 c mono" x="762" y="282">maintenance.server.read</text>
      <path class="l" d="M470 190 H600 Q606 190 606 196 V242 H638" marker-end="url(#phf-a)" />

      <!-- 谁用 -->
      <text class="t2" x="640" y="180">编排器、负载均衡 ↑</text>
      <text class="t2" x="640" y="326">运维人员 ↑ 只看到处理这次请求的实例</text>

      <text class="t3" x="16" y="350">Degraded 仍算就绪：可选依赖断开时照常服务、不被摘下；连不上数据库这类硬依赖在启动时就失败</text>
      <text class="t3" x="16" y="372">多实例时每个实例各有一份健康快照，探针按实例探测</text>
    </svg>
  </DiagramFrame>
</template>
