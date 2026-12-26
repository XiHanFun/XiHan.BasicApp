<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="小组件的装配：各包实现 IWorkbenchWidgetProvider 登记小组件并取数；Workbench 只按调用方权限列出、核对后转发；呈现在前端，布局存进 Identity 的用户设置" :width="780" :min-width="640">
    <svg viewBox="0 0 780 380" role="img" aria-label="工作台小组件装配">
      <defs>
        <marker id="mww-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mww-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 浏览器 -->
      <rect class="zone" x="16" y="16" width="212" height="348" rx="10" />
      <text class="t2" x="30" y="36">浏览器 · 工作台看板</text>
      <rect class="n-brand" x="32" y="52" width="180" height="56" rx="8" />
      <text class="t bold c" x="122" y="75">看板</text>
      <text class="t3 c" x="122" y="95">12 栏网格，拖放与缩放</text>
      <rect class="n" x="32" y="124" width="180" height="56" rx="8" />
      <text class="t c" x="122" y="147">内置小组件的定义</text>
      <text class="t3 c" x="122" y="167">标题、图标、宽度、图表类型</text>
      <rect class="n" x="32" y="196" width="180" height="56" rx="8" />
      <text class="t c" x="122" y="219">模块登记的列表型</text>
      <text class="t3 c mono" x="122" y="239">registerWorkbenchWidget</text>
      <rect class="n-purple" x="32" y="268" width="180" height="56" rx="8" />
      <text class="t c" x="122" y="291">运行期小组件</text>
      <text class="t3 c" x="122" y="311">后端给标题与图标，按形态渲染</text>

      <!-- Workbench -->
      <rect class="zone" x="268" y="16" width="220" height="212" rx="10" />
      <text class="t2" x="282" y="36">Workbench 包（无表、无权限码）</text>
      <rect class="n-brand" x="284" y="52" width="188" height="60" rx="8" />
      <text class="t c mono" x="378" y="76">workbench.widgets</text>
      <text class="t3 c" x="378" y="98">按调用方权限列出可见的小组件</text>
      <rect class="n-brand" x="284" y="132" width="188" height="76" rx="8" />
      <text class="t c mono" x="378" y="156">workbench.widget-data</text>
      <text class="t3 c" x="378" y="178">找键 → 核权限码</text>
      <text class="t3 c" x="378" y="196">→ 转给登记它的包</text>

      <!-- 用户设置 -->
      <rect class="n-gray" x="284" y="276" width="188" height="64" rx="8" />
      <text class="t c" x="378" y="300">Identity 用户设置</text>
      <text class="t3 c mono" x="378" y="322">workbench:widgets</text>

      <!-- 提供者 -->
      <rect class="zone" x="528" y="16" width="236" height="348" rx="10" />
      <text class="t2" x="542" y="36">各包的 IWorkbenchWidgetProvider</text>
      <rect class="n" x="544" y="48" width="204" height="34" rx="6" />
      <text class="t2 c m" x="646" y="65">Auditing · 登录与访问统计</text>
      <rect class="n" x="544" y="90" width="204" height="34" rx="6" />
      <text class="t2 c m" x="646" y="107">Identity · 在线与设备</text>
      <rect class="n" x="544" y="132" width="204" height="34" rx="6" />
      <text class="t2 c m" x="646" y="149">Files · 存储占用</text>
      <rect class="n" x="544" y="174" width="204" height="34" rx="6" />
      <text class="t2 c m" x="646" y="191">Maintenance · 作业执行</text>
      <rect class="n" x="544" y="216" width="204" height="34" rx="6" />
      <text class="t2 c m" x="646" y="233">Notification · 公告与发送</text>
      <rect class="n dash" x="544" y="258" width="204" height="34" rx="6" />
      <text class="t2 c m" x="646" y="275">Workflow · 我的待办（可选）</text>
      <rect class="n-purple dash" x="544" y="300" width="204" height="48" rx="6" />
      <text class="t2 c" x="646" y="319">Plugins · 插件贡献的</text>
      <text class="t3 c" x="646" y="337">运行期登记，停用即撤回</text>

      <!-- 连线 -->
      <line class="l-brand" x1="212" y1="80" x2="282" y2="80" marker-end="url(#mww-ab)" />
      <line class="l-brand" x1="214" y1="168" x2="282" y2="168" marker-end="url(#mww-ab)" />
      <text class="t3 c" x="254" y="160">key</text>
      <line class="l" x1="472" y1="80" x2="542" y2="80" marker-end="url(#mww-a)" />
      <text class="t3 c" x="508" y="72">Widgets</text>
      <line class="l" x1="472" y1="170" x2="542" y2="170" marker-end="url(#mww-a)" />
      <text class="t3 c" x="508" y="162">GetAsync</text>
      <path class="l dash" d="M214 308 H282" marker-end="url(#mww-a)" marker-start="url(#mww-a)" />
      <text class="t3 c" x="254" y="300">布局</text>
    </svg>
  </DiagramFrame>
</template>
