<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="没配 Redis 时三种缓存接口都落在本进程；配了 Redis，ISharedCache 与字节存储直连 Redis，ICache 变成本机 L1 加 Redis L2，写入经 Redis 频道让其他实例的 L1 失效" :min-width="620">
    <div class="xd-grid pcl-grid">
      <div class="xd-group">
        <div class="xd-group-title">没配 Redis：Full Profile 的进程内实现</div>
        <div class="xd-col">
          <div class="xd-node"><strong>ISharedCache</strong><small>本进程内存，各包的读穿缓存</small></div>
          <div class="xd-node"><strong>ICache</strong><small>本进程内存，框架的授予、租户目录与译文版本戳</small></div>
          <div class="xd-node"><strong>ICacheStore</strong><small>本进程内存，分布式锁与幂等去重</small></div>
          <div class="xd-node is-muted">多实例时各管各的：失效只对本实例生效，其他实例等到过期</div>
        </div>
      </div>
      <div class="xd-group">
        <div class="xd-group-title">配了 Redis：Caching.Redis + Caching.Hybrid</div>
        <div class="xd-col">
          <div class="xd-node is-brand"><strong>ISharedCache</strong><small>直连 Redis，所有实例看到同一份</small></div>
          <div class="xd-row">
            <div class="xd-node is-green pcl-l1"><strong>ICache L1</strong><small>本机有界 LRU，存活不超过 LocalTimeToLive</small></div>
            <div class="xd-arrow" />
            <div class="xd-node is-brand"><strong>ICache L2</strong><small>Redis，写入经频道通知各实例清 L1</small></div>
          </div>
          <div class="xd-node is-brand"><strong>ICacheStore</strong><small>直连 Redis，锁、幂等与限流额度跨实例共用</small></div>
          <div class="xd-node is-muted">连不上 Redis 时启动即失败，之后断开健康项降级</div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.pcl-grid {
  grid-template-columns: 1fr 1fr;
}

.pcl-l1 {
  flex-grow: 1.2;
}
</style>
