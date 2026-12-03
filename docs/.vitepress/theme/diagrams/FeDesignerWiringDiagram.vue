<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="设计器是 Web Components：模块页面只认应用内的 ~/printing 与 ~/designers，由它们引入 npm 上的设计器包并接好语言、图标、属性编辑器与设置同步；模板和流程定义的存取、权限与复核在后端能力包" :min-width="640">
    <div class="xd-layer">
      <div class="xd-layer-label">后端能力包<small>存取、权限、复核</small></div>
      <div class="xd-row">
        <div class="xd-node is-muted"><strong>Printing</strong><small>print-templates.*：存模板、结构校验、按编码解析；print-data-sources.list：数据源目录</small></div>
        <div class="xd-node is-muted"><strong>Workflow</strong><small>workflow-definitions.*：存 WorkflowJson、发布时结构校验；activity-types：活动类型目录</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">模块页面<small>src/modules</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>printing 模块</strong><small>打印模板页：&lt;xh-print-designer&gt;；setup.ts 调 configurePrinting</small></div>
        <div class="xd-node is-brand"><strong>workflow 模块</strong><small>流程定义页：&lt;xh-flow-designer&gt;；定义与实例的流程图：&lt;xh-flow-viewer&gt;</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">应用内共用包<small>packages（~）</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>~/printing</strong><small>数据源注册表、浏览器打印与客户端直打；~/printing/designer 只给编辑页</small></div>
        <div class="xd-node"><strong>~/designers</strong><small>跟随语言、属性编辑器、图标、菜单栏标题与状态栏、设置同步；~/designers/flow 换算 WorkflowJson</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">npm 包<small>catalog 声明版本</small></div>
      <div class="xd-row">
        <div class="xd-node is-purple"><strong>@xihan-print/*</strong><small>core、runtime、designer</small></div>
        <div class="xd-node is-purple"><strong>@xihan-flow/*</strong><small>core（含工作流引擎预设）、runtime、designer</small></div>
        <div class="xd-node is-purple"><strong>@xihan-ui/*</strong><small>designer-kit、designer-shell、web-components</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
