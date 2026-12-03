<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="新增一个操作的步骤：先在能力包里定契约、写请求响应与操作、补权限错误文案，再登记页面、跑测试，最后导出契约交给前端生成类型；后端、契约文件与前端页面在同一个提交里" :min-width="640">
    <div class="xd-group">
      <div class="xd-group-title">能力包里 · 后端代码</div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>确定契约</strong><small>操作 ID、权限码、错误码、消息键</small></div>
        <div class="xd-arrow is-brand" />
        <div class="xd-node"><strong>请求与响应</strong><small>record、Data<wbr>Annotations、JsonContext</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>实现操作</strong><small>IOperation、Expose、Permission</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>权限、错误与文案</strong><small>Permissions、Errors、10 个区域文件</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-group">
      <div class="xd-group-title">验证与交付 · 到前端为止</div>
      <div class="xd-row">
        <div class="xd-node is-muted"><strong>登记页面</strong><small>可选：Pages.cs、seed 对齐菜单</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>测试</strong><small>架构测试、集成测试</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>导出契约</strong><small>contracts export</small></div>
        <div class="xd-arrow is-brand" />
        <div class="xd-node is-green"><strong>前端</strong><small>gen:contracts、页面与资源适配器</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
