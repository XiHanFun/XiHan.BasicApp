<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="组件选型：先看是不是列表页或编辑表单，再找 ~/components 里的业务组合，然后才是 XiHan.UI 的部件；都没有时通用能力回组件库补，不在应用里另造一套" :width="760" :min-width="610">
    <svg viewBox="0 0 760 400" role="img" aria-label="组件选型决策">
      <defs>
        <marker id="fucc-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fucc-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 问题 -->
      <rect class="n" x="16" y="16" width="284" height="48" rx="8" />
      <text class="t c m" x="158" y="40">整页的列表（查、筛、分页、导出）？</text>
      <rect class="n" x="16" y="96" width="284" height="48" rx="8" />
      <text class="t c m" x="158" y="120">新增或编辑一条记录的表单？</text>
      <rect class="n" x="16" y="176" width="284" height="48" rx="8" />
      <text class="t c m" x="158" y="200">~/components 里有现成的业务组合？</text>
      <rect class="n" x="16" y="256" width="284" height="48" rx="8" />
      <text class="t c m" x="158" y="280">XiHan.UI 有对应的组件？</text>
      <rect class="n-warn" x="16" y="336" width="284" height="52" rx="8" />
      <text class="t c" x="158" y="358">都没有：通用能力回 XiHan.UI 补</text>
      <text class="t2 c" x="158" y="378">只此一处的业务组合写在模块里</text>

      <!-- 答案 -->
      <rect class="n-brand" x="360" y="16" width="384" height="48" rx="8" />
      <text class="t bold" x="376" y="35">SchemaPage + PageSchema</text>
      <text class="t2" x="376" y="54">搜索、表格、分页、导入导出与页面引导一体</text>
      <rect class="n-brand" x="360" y="96" width="384" height="48" rx="8" />
      <text class="t bold" x="376" y="115">XEditModal + XhFormRoot</text>
      <text class="t2" x="376" y="134">字段用 XhFieldRoot + X* 控件，说明用 XFieldLabel</text>
      <rect class="n-green" x="360" y="176" width="384" height="48" rx="8" />
      <text class="t bold" x="376" y="195">用 ~/components 的组件</text>
      <text class="t2" x="376" y="214">XDataTable、授权穿梭框、XFileRefUpload、XUserAvatar…</text>
      <rect class="n-green" x="360" y="256" width="384" height="48" rx="8" />
      <text class="t bold" x="376" y="275">直接用 Xh* 部件</text>
      <text class="t2" x="376" y="294">模板里可不写 import，由 XiHanUIResolver 按需解析</text>

      <!-- 是 -->
      <line class="l-brand" x1="300" y1="40" x2="358" y2="40" marker-end="url(#fucc-ab)" />
      <text class="t3 tb c" x="328" y="34">是</text>
      <line class="l-brand" x1="300" y1="120" x2="358" y2="120" marker-end="url(#fucc-ab)" />
      <text class="t3 tb c" x="328" y="114">是</text>
      <line class="l-brand" x1="300" y1="200" x2="358" y2="200" marker-end="url(#fucc-ab)" />
      <text class="t3 tb c" x="328" y="194">是</text>
      <line class="l-brand" x1="300" y1="280" x2="358" y2="280" marker-end="url(#fucc-ab)" />
      <text class="t3 tb c" x="328" y="274">是</text>

      <!-- 否 -->
      <line class="l" x1="158" y1="64" x2="158" y2="94" marker-end="url(#fucc-a)" />
      <text class="t3" x="166" y="84">否</text>
      <line class="l" x1="158" y1="144" x2="158" y2="174" marker-end="url(#fucc-a)" />
      <text class="t3" x="166" y="164">否</text>
      <line class="l" x1="158" y1="224" x2="158" y2="254" marker-end="url(#fucc-a)" />
      <text class="t3" x="166" y="244">否</text>
      <line class="l" x1="158" y1="304" x2="158" y2="334" marker-end="url(#fucc-a)" />
      <text class="t3" x="166" y="324">否</text>
    </svg>
  </DiagramFrame>
</template>
