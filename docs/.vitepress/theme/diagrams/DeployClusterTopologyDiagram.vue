<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="多实例拓扑：Nginx 把接口类路径分给任一实例、把 /hubs 固定到同一个实例；实例本身不存状态，会话、作业与升级锁在库里，缓存、锁与背板在 Redis，跨实例的事件经消息代理，文件与数据保护密钥放共享存储" :width="760" :min-width="608">
    <svg viewBox="0 0 760 452" role="img" aria-label="BasicApp 多实例部署拓扑">
      <defs>
        <marker id="dclt-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dclt-b" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 浏览器 -->
      <rect class="n" x="300" y="10" width="160" height="40" rx="8" />
      <text class="t bold c" x="380" y="35">浏览器</text>
      <line class="l" x1="380" y1="50" x2="380" y2="76" marker-end="url(#dclt-a)" />

      <!-- 负载均衡 -->
      <rect class="n-brand" x="170" y="78" width="420" height="72" rx="8" />
      <text class="t bold c" x="380" y="100">Nginx：托管前端产物，并做负载均衡</text>
      <text class="t2 c mono" x="380" y="120">/api /blobs /webhooks /health → 最少连接</text>
      <text class="t2 c mono" x="380" y="140">/hubs → 按客户端地址粘滞（ip_hash）</text>

      <line class="l-brand" x1="250" y1="150" x2="146" y2="174" marker-end="url(#dclt-b)" />
      <line class="l-brand" x1="380" y1="150" x2="380" y2="174" marker-end="url(#dclt-b)" />
      <line class="l-brand" x1="510" y1="150" x2="614" y2="174" marker-end="url(#dclt-b)" />

      <!-- 实例 -->
      <rect class="zone" x="24" y="164" width="712" height="118" rx="10" />
      <rect class="n" x="40" y="176" width="200" height="76" rx="8" />
      <text class="t bold c" x="140" y="200">实例 1</text>
      <text class="t2 c" x="140" y="220">操作 · Hub · 后台循环</text>
      <text class="t3 c mono" x="140" y="239">:9710</text>

      <rect class="n" x="280" y="176" width="200" height="76" rx="8" />
      <text class="t bold c" x="380" y="200">实例 2</text>
      <text class="t2 c" x="380" y="220">操作 · Hub · 后台循环</text>
      <text class="t3 c mono" x="380" y="239">:9710</text>

      <rect class="n" x="520" y="176" width="200" height="76" rx="8" />
      <text class="t bold c" x="620" y="200">实例 N</text>
      <text class="t2 c" x="620" y="220">操作 · Hub · 后台循环</text>
      <text class="t3 c mono" x="620" y="239">:9710</text>

      <text class="t3 e" x="726" y="274">无状态 · 配置相同</text>

      <!-- 实例到依赖的总线 -->
      <line class="l" x1="108" y1="252" x2="108" y2="306" />
      <line class="l" x1="340" y1="252" x2="340" y2="306" />
      <line class="l" x1="560" y1="252" x2="560" y2="306" />
      <line class="l" x1="108" y1="306" x2="660" y2="306" />
      <line class="l" x1="108" y1="306" x2="108" y2="326" marker-end="url(#dclt-a)" />
      <line class="l" x1="292" y1="306" x2="292" y2="326" marker-end="url(#dclt-a)" />
      <line class="l" x1="476" y1="306" x2="476" y2="326" marker-end="url(#dclt-a)" />
      <line class="l" x1="660" y1="306" x2="660" y2="326" marker-end="url(#dclt-a)" />

      <!-- 依赖 -->
      <rect class="n-green" x="24" y="328" width="168" height="108" rx="8" />
      <text class="t bold c" x="108" y="352">PostgreSQL 主库</text>
      <text class="t2 c" x="108" y="374">会话 · 作业 · 升级锁</text>
      <text class="t3 c" x="108" y="394">可选从库承接只读查询</text>
      <text class="t3 c" x="108" y="420">必需</text>

      <rect class="n-purple" x="208" y="328" width="168" height="108" rx="8" />
      <text class="t bold c" x="292" y="352">Redis</text>
      <text class="t2 c" x="292" y="374">共享缓存 · 分布式锁</text>
      <text class="t3 c" x="292" y="394">SignalR 背板 · 在线状态</text>
      <text class="t3 c" x="292" y="420">多实例必需</text>

      <rect class="n-soft" x="392" y="328" width="168" height="108" rx="8" />
      <text class="t bold c" x="476" y="352">消息代理</text>
      <text class="t3 c" x="476" y="374">RabbitMQ 或 Redis Streams</text>
      <text class="t3 c" x="476" y="394">跨实例的事件与广播</text>
      <text class="t3 c" x="476" y="420">建议配</text>

      <rect class="n-soft" x="576" y="328" width="168" height="108" rx="8" />
      <text class="t bold c" x="660" y="352">共享存储</text>
      <text class="t2 c" x="660" y="374">文件 · 数据保护密钥</text>
      <text class="t3 c" x="660" y="394">共享卷，文件也可放 S3</text>
      <text class="t3 c" x="660" y="420">多实例必需</text>
    </svg>
  </DiagramFrame>
</template>
