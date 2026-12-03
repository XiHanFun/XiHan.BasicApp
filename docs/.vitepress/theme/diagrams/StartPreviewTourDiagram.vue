<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="本机体验路线：先在平台一侧看管理功能，再切到演示租户走一遍流程审批，最后用链路追踪回看刚才的每一次调用" :min-width="620">
    <div class="xd-col">
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>登录与工作台</strong><small><code>superadmin</code> 登录，首页是工作台</small></div>
        <div class="xd-arrow is-brand"></div>
        <div class="xd-node is-brand"><strong>平台管理</strong><small>给角色设字段脱敏，回到用户列表看效果</small></div>
        <div class="xd-arrow is-brand"></div>
        <div class="xd-node is-brand"><strong>控制中心</strong><small>切到演示租户 <code>demo</code>，整页重建</small></div>
      </div>
      <div class="xd-arrow is-down is-brand"></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>发起演示流程</strong><small>流程定义里点「发起」，实例详情看当前节点</small></div>
        <div class="xd-arrow"></div>
        <div class="xd-node is-green"><strong>模仿经办人办理</strong><small>模仿登录切到经办人，在审批中心办理</small></div>
        <div class="xd-arrow"></div>
        <div class="xd-node is-green"><strong>回看链路</strong><small>链路追踪按 trace-id 串起这些调用</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
