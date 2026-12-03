<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="图标字符串的解析链：Icon 取前缀找本地图标集，已装好就离线渲染；本地收录但还没装的先按需加载再重新挂载；没收录的不显示，全程不访问在线 API" :min-width="610">
    <svg viewBox="0 0 760 330" role="img" aria-label="图标解析链">
      <defs>
        <marker id="fuir-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fuir-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fuir-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fuir-ad" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-danger" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 图标字符串 -->
      <rect class="n-gray" x="16" y="40" width="150" height="64" rx="8" />
      <text class="t bold c" x="91" y="66">图标字符串</text>
      <text class="t2 c mono" x="91" y="88">lucide:users</text>
      <text class="t3 c" x="91" y="124">后端页面登记、菜单管理</text>
      <text class="t3 c" x="91" y="140">通知、看板、页面代码</text>

      <!-- Icon -->
      <rect class="n-brand" x="200" y="40" width="140" height="64" rx="8" />
      <text class="t bold c" x="270" y="66">Icon 组件</text>
      <text class="t2 c mono" x="270" y="88">~/components</text>

      <!-- 取前缀 -->
      <rect class="n" x="374" y="40" width="160" height="64" rx="8" />
      <text class="t bold c" x="454" y="66">取前缀 lucide</text>
      <text class="t2 c" x="454" y="88">图标集已装好？</text>

      <!-- 渲染 -->
      <rect class="n-green" x="570" y="40" width="174" height="64" rx="8" />
      <text class="t bold c" x="657" y="66">离线渲染 SVG</text>
      <text class="t2 c mono" x="657" y="88">@iconify/vue/offline</text>

      <!-- 本地收录？ -->
      <rect class="n" x="369" y="160" width="170" height="64" rx="8" />
      <text class="t bold c" x="454" y="186">本地收录了这个图标集？</text>
      <text class="t2 c" x="454" y="208">七个 @iconify-json/* 包</text>

      <!-- 按需加载 -->
      <rect class="n-warn" x="570" y="160" width="174" height="64" rx="8" />
      <text class="t bold c" x="657" y="186">按需加载图标集</text>
      <text class="t2 c" x="657" y="208">动态 import，只装一次</text>

      <!-- 不显示 -->
      <rect class="n-danger" x="369" y="260" width="170" height="56" rx="8" />
      <text class="t bold c" x="454" y="282">不显示</text>
      <text class="t2 c" x="454" y="302">不访问 Iconify 在线 API</text>

      <!-- 预载 -->
      <rect class="n-soft" x="16" y="176" width="324" height="80" rx="8" />
      <text class="t bold" x="32" y="200">启动时预载（main.ts 挂载前）</text>
      <text class="t2 mono" x="32" y="222">lucide · tabler · mdi · simple-icons</text>
      <text class="t3" x="32" y="242">carbon · ep · heroicons 首次用到时再加载</text>

      <!-- 连线 -->
      <line class="l" x1="166" y1="72" x2="198" y2="72" marker-end="url(#fuir-a)" />
      <line class="l" x1="340" y1="72" x2="372" y2="72" marker-end="url(#fuir-a)" />
      <line class="l-green" x1="534" y1="72" x2="568" y2="72" marker-end="url(#fuir-ag)" />
      <text class="t3 tg c" x="551" y="62">已装</text>
      <line class="l" x1="454" y1="104" x2="454" y2="158" marker-end="url(#fuir-a)" />
      <text class="t3" x="462" y="136">未装</text>
      <line class="l-brand" x1="539" y1="192" x2="568" y2="192" marker-end="url(#fuir-ab)" />
      <text class="t3 tb c" x="553" y="184">是</text>
      <line class="l-brand" x1="657" y1="160" x2="657" y2="106" marker-end="url(#fuir-ab)" />
      <text class="t3 tb e" x="649" y="138">装好后重新挂载</text>
      <line class="l-danger" x1="454" y1="224" x2="454" y2="258" marker-end="url(#fuir-ad)" />
      <text class="t3 td" x="462" y="246">否</text>
    </svg>
  </DiagramFrame>
</template>
