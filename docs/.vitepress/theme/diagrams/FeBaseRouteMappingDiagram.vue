<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="路由从后端页面登记一路下发：菜单树经 toMenuRoutes 投影、mapMenuToRoutes 装成路由，组件路径在 resolveView 里精确找到视图文件，找不到即报错并回落 404" :width="820" :min-width="660">
    <svg viewBox="0 0 820 346" role="img" aria-label="页面登记到视图文件的映射">
      <defs>
        <marker id="fbrm-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fbrm-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 后端 -->
      <rect class="zone" x="12" y="12" width="796" height="112" rx="10" />
      <text class="t2" x="24" y="30">后端：页面登记 → 菜单 → 按权限下发</text>

      <rect class="n" x="30" y="38" width="220" height="74" rx="8" />
      <text class="t bold c" x="140" y="60">页面登记</text>
      <text class="t2 c mono" x="140" y="82">SettingsPages.Configs</text>
      <text class="t3 c" x="140" y="100">页面码、路由、文案键、读权限</text>

      <rect class="n" x="300" y="38" width="220" height="74" rx="8" />
      <text class="t bold c" x="410" y="60">菜单 sys_menu</text>
      <text class="t2 c" x="410" y="82">种子按登记对齐页面节点</text>
      <text class="t3 c" x="410" y="100">运营可改标题、图标、排序、显隐</text>

      <rect class="n-brand" x="570" y="38" width="220" height="74" rx="8" />
      <text class="t bold c mono" x="680" y="60">auth.permissions</text>
      <text class="t2 c" x="680" y="82">按权限裁剪的菜单树</text>
      <text class="t3 c" x="680" y="100">停用的节点连同子树不下发</text>

      <line class="l" x1="250" y1="75" x2="298" y2="75" marker-end="url(#fbrm-a)" />
      <line class="l" x1="520" y1="75" x2="568" y2="75" marker-end="url(#fbrm-a)" />

      <!-- 前端 -->
      <rect class="zone" x="12" y="148" width="796" height="112" rx="10" />
      <text class="t2" x="24" y="166">前端：stores/access 与 packages/router</text>

      <rect class="n" x="24" y="174" width="178" height="76" rx="8" />
      <text class="t bold c mono" x="113" y="196">toMenuRoutes</text>
      <text class="t2 c mono" x="113" y="218">MenuNode → MenuRoute</text>
      <text class="t3 c" x="113" y="238">标题、徽标、内嵌、外链</text>

      <rect class="n" x="222" y="174" width="178" height="76" rx="8" />
      <text class="t bold c mono" x="311" y="196">mapMenuToRoutes</text>
      <text class="t2 c" x="311" y="218">目录重定向到首个子页</text>
      <text class="t3 c" x="311" y="238">外链不生成路由</text>

      <rect class="n-brand" x="420" y="174" width="178" height="76" rx="8" />
      <text class="t bold c mono" x="509" y="196">resolveView</text>
      <text class="t2 c" x="509" y="218">coreViews → 模块视图表</text>
      <text class="t3 c" x="509" y="238">→ 视图来源（插件页面）</text>

      <rect class="n-green" x="618" y="174" width="178" height="76" rx="8" />
      <text class="t bold c" x="707" y="196">页面组件</text>
      <text class="t2 c" x="707" y="218">挂在壳层布局下</text>
      <text class="t3 c mono" x="707" y="238">addRoute('RootLayout')</text>

      <path class="l-brand" d="M680 112 V136 H113 V172" marker-end="url(#fbrm-ab)" />
      <line class="l" x1="202" y1="212" x2="220" y2="212" marker-end="url(#fbrm-a)" />
      <line class="l" x1="400" y1="212" x2="418" y2="212" marker-end="url(#fbrm-a)" />
      <line class="l" x1="598" y1="212" x2="616" y2="212" marker-end="url(#fbrm-a)" />

      <!-- 路径对应 -->
      <text class="t3" x="24" y="290">路由（页面登记）</text>
      <text class="t3" x="222" y="290">组件路径（去前导斜杠 + /index）</text>
      <text class="t3" x="450" y="290">视图文件</text>

      <rect class="n-soft" x="24" y="298" width="170" height="32" rx="6" />
      <text class="t2 c mono m" x="109" y="314">/settings/configs</text>
      <rect class="n-soft" x="222" y="298" width="200" height="32" rx="6" />
      <text class="t2 c mono m" x="322" y="314">settings/configs/index</text>
      <rect class="n-soft" x="450" y="298" width="346" height="32" rx="6" />
      <text class="t2 c mono m" x="623" y="314">src/modules/settings/views/configs/index.vue</text>

      <line class="l" x1="194" y1="314" x2="220" y2="314" marker-end="url(#fbrm-a)" />
      <line class="l" x1="422" y1="314" x2="448" y2="314" marker-end="url(#fbrm-a)" />
    </svg>
  </DiagramFrame>
</template>
