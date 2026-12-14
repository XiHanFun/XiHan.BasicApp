<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="扩展点地图：能在左列解决的不进中列，中列尽量加新文件而不改已有包；通用组件、框架能力与设计器本身的问题回右列的上游仓库修" :min-width="760">
    <div class="xd-row gd-em">
      <div class="xd-group">
        <div class="xd-group-title">只改配置或在页面上操作</div>
        <div class="xd-col">
          <div class="xd-node is-green"><strong>可选模块开关</strong><small>BasicApp:Modules:&lt;名&gt;:Enabled</small></div>
          <div class="xd-node is-green"><strong>数据库类型与连接</strong><small>XiHan:Bindings:db</small></div>
          <div class="xd-node is-green"><strong>缓存与消息代理</strong><small>绑定 cache、queue</small></div>
          <div class="xd-node is-green"><strong>文件存储</strong><small>存储配置页：S3 兼容配置、设为缺省</small></div>
          <div class="xd-node is-green"><strong>Logo 与系统名</strong><small>站点设置页</small></div>
          <div class="xd-node is-green"><strong>插件</strong><small>上传 .xhplugin、批准授予、启用</small></div>
        </div>
      </div>
      <div class="xd-group">
        <div class="xd-group-title">改本仓库代码</div>
        <div class="xd-col">
          <div class="xd-node is-brand"><strong>新包与增删改查</strong><small>backend/src、frontend/src/modules</small></div>
          <div class="xd-node is-brand"><strong>主题缺省值与令牌桥</strong><small>packages/constants/app.ts、packages/design</small></div>
          <div class="xd-node is-brand"><strong>打印数据源、报表数据集、审批业务</strong><small>AddPrintDataSource、AddReportDataset、AddWorkflowBusiness</small></div>
          <div class="xd-node is-brand"><strong>设计器接线</strong><small>packages/designers、printing、reporting</small></div>
          <div class="xd-node is-brand"><strong>升级脚本</strong><small>Host/Schema/&lt;版本&gt;/&lt;库类型&gt;</small></div>
          <div class="xd-node is-brand"><strong>新模块开关</strong><small>Host/HostModules.cs</small></div>
        </div>
      </div>
      <div class="xd-group">
        <div class="xd-group-title">回到上游仓库</div>
        <div class="xd-col">
          <div class="xd-node is-purple"><strong>XiHan.UI</strong><small>通用组件的缺陷与新组件、缺的语义令牌</small></div>
          <div class="xd-node is-purple"><strong>XiHan.Framework</strong><small>框架级契约、新的存储或消息 Provider、内置活动类型</small></div>
          <div class="xd-node is-purple"><strong>设计器仓库</strong><small>设计器元素、模板 schema 与运行时元素</small></div>
          <div class="xd-node is-muted"><strong>不要这样做</strong><small>页面 CSS 盖组件缺陷、复制上游实现、长期挂临时链接</small></div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.gd-em > .xd-group {
  flex: 1 1 0;
}
</style>
