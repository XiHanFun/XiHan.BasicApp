<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="读穿缓存与提交后失效：写入方在调用里只记下要删的键，工作单元结束后才删；并发请求随后未命中，经 StoreScope 读主库拿到的已是提交后的新值" :width="800" :min-width="640">
    <svg viewBox="0 0 800 440" role="img" aria-label="读穿缓存与提交后失效的时序">
      <defs>
        <marker id="pci-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pci-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pci-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 参与方 -->
      <rect class="n-brand" x="25" y="16" width="130" height="44" rx="8" />
      <text class="t bold c" x="90" y="36">写入调用</text>
      <text class="t3 c" x="90" y="52">某个写操作</text>

      <rect class="n" x="185" y="16" width="130" height="44" rx="8" />
      <text class="t bold c" x="250" y="36">失效中间件</text>
      <text class="t3 c" x="250" y="52">Transaction 阶段开头</text>

      <rect class="n" x="345" y="16" width="130" height="44" rx="8" />
      <text class="t bold c" x="410" y="36">数据库</text>
      <text class="t3 c" x="410" y="52">主库</text>

      <rect class="n" x="505" y="16" width="130" height="44" rx="8" />
      <text class="t bold c" x="570" y="36">共享缓存</text>
      <text class="t3 c mono" x="570" y="52">ISharedCache</text>

      <rect class="n-soft" x="655" y="16" width="130" height="44" rx="8" />
      <text class="t bold c" x="720" y="36">并发请求</text>
      <text class="t3 c" x="720" y="52">读同一个键</text>

      <!-- 生命线 -->
      <line class="l dash" x1="90" y1="60" x2="90" y2="372" />
      <line class="l dash" x1="250" y1="60" x2="250" y2="372" />
      <line class="l dash" x1="410" y1="60" x2="410" y2="372" />
      <line class="l dash" x1="570" y1="60" x2="570" y2="372" />
      <line class="l dash" x1="720" y1="60" x2="720" y2="372" />

      <!-- 写入新值 -->
      <text class="t2 c" x="250" y="88">写入新值（事务未提交）</text>
      <line class="l-brand" x1="90" y1="96" x2="408" y2="96" marker-end="url(#pci-ab)" />

      <!-- 只记下 -->
      <rect class="n-brand" x="25" y="110" width="190" height="42" rx="6" />
      <text class="t2 c mono" x="120" y="127">CacheInvalidation</text>
      <text class="t2 c" x="120" y="144">只记下要删的键</text>

      <!-- 提交前读到旧值 -->
      <text class="t2 c" x="645" y="174">命中旧值（还没提交，旧值正确）</text>
      <line class="l" x1="720" y1="182" x2="572" y2="182" marker-end="url(#pci-a)" />

      <!-- 提交 -->
      <text class="t2 c" x="250" y="210">提交</text>
      <line class="l-brand" x1="90" y1="218" x2="408" y2="218" marker-end="url(#pci-ab)" />

      <!-- 删键 -->
      <text class="t2 c" x="410" y="246">工作单元结束后一次删除记下的键</text>
      <line class="l-brand" x1="250" y1="254" x2="568" y2="254" marker-end="url(#pci-ab)" />

      <!-- 未命中 -->
      <text class="t2 c" x="645" y="282">未命中</text>
      <line class="l" x1="720" y1="290" x2="572" y2="290" marker-end="url(#pci-a)" />

      <!-- 读主库 -->
      <text class="t2 c" x="565" y="318">经 StoreScope 读主库，拿到新值</text>
      <line class="l-green" x1="720" y1="326" x2="412" y2="326" marker-end="url(#pci-ag)" />

      <!-- 回填 -->
      <text class="t2 c" x="645" y="354">回填新值</text>
      <line class="l-green" x1="720" y1="362" x2="572" y2="362" marker-end="url(#pci-ag)" />

      <!-- 反例 -->
      <rect class="n-danger" x="25" y="386" width="760" height="40" rx="6" />
      <text class="t c" x="405" y="411">反例：直接调 cache.RemoveAsync 会在提交前删键，并发请求随后未命中、把旧值读回缓存，直到过期</text>
    </svg>
  </DiagramFrame>
</template>
