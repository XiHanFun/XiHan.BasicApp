<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="BasicApp 在生态里的位置：框架给通用机制，UI 给组件与皮肤，设计器给流程、表单、打印与报表的编辑；BasicApp 把中后台的通用业务做完，你的项目在它上面加能力包与页面" :min-width="600">
    <div class="xd-layer">
      <div class="xd-layer-label">你的项目<small>在其上扩展</small></div>
      <div class="xd-row">
        <div class="xd-node is-muted"><strong>新增能力包与前端模块</strong><small>业务实体、操作、权限码、页面登记</small></div>
        <div class="xd-node is-muted"><strong>裁剪可选模块</strong><small><code>BasicApp:Modules:&lt;名&gt;:Enabled</code></small></div>
        <div class="xd-node is-muted"><strong>主题与品牌</strong><small>偏好设置、站点设置、令牌</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">XiHan.BasicApp<small>中后台的通用业务</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>后端能力包</strong><small>身份与会话、租户、组织、授权与数据范围、设置、文件、通知、审计、运维、开放平台、实时推送，另有工作台、流程、表单、打印、报表、代码生成、聊天、AI、插件几个可选模块</small></div>
        <div class="xd-node is-brand"><strong>前端</strong><small>壳层、由后端契约生成的接口层、按后端页面登记下发的菜单与各模块页面</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">依赖<small>独立发布</small></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>XiHan.Framework</strong><small>操作管道、协议发布、仓储与工作单元、租户目录、授权判定、调度、工作流引擎</small></div>
        <div class="xd-node is-green"><strong>XiHan.UI</strong><small>Vue 组件、设计令牌与皮肤</small></div>
        <div class="xd-node is-green"><strong>设计器</strong><small>流程、表单、打印与报表设计器（Web Components）</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
