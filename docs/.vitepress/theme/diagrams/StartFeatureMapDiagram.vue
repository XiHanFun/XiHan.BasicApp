<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="功能地图：按种子写入的缺省菜单目录排列；灰色的整组属于可选模块，工作台、在线聊天与插件管理也随各自模块开关；壳层功能不在菜单里" :min-width="640">
    <div class="xd-col">
      <div class="xd-grid sfm-grid">
        <div class="xd-node is-green"><strong>工作台 · 壳层</strong><small>工作台、控制中心、个人中心、偏好设置、命令面板、分屏、锁屏</small></div>
        <div class="xd-node is-brand"><strong>租户管理</strong><small>租户列表、套餐管理、我的订阅</small></div>
        <div class="xd-node is-brand"><strong>消息中心</strong><small>通知公告、我的消息、消息模板、邮件短信；在线聊天、聊天审计</small></div>
        <div class="xd-node is-brand"><strong>集成中心</strong><small>推送服务（群机器人、Telegram）、开放接口（凭证、OAuth 应用、Webhook）、邮件与短信配置</small></div>
        <div class="xd-node is-muted"><strong>AI 中心</strong><small>提供商、提示词、知识库、助手</small></div>
        <div class="xd-node is-muted"><strong>流程中心</strong><small>发起中心、审批中心、流程定义、流程实例、表单模板、审批效率</small></div>
        <div class="xd-node is-muted"><strong>插件应用</strong><small>已启用插件登记的页面</small></div>
        <div class="xd-node"><strong>帮助中心</strong><small>项目概览、官方文档、代码仓库</small></div>
      </div>
      <div class="xd-group">
        <div class="xd-group-title">平台管理</div>
        <div class="xd-grid sfm-grid-3">
          <div class="xd-node is-brand"><strong>系统权限</strong><small>用户、部门、岗位、外部主体、角色、权限目录、菜单、字段安全、授权申请、访问策略、约束规则、二次验证规则</small></div>
          <div class="xd-node is-brand"><strong>系统设置</strong><small>参数配置、字典、业务编号、站点设置</small></div>
          <div class="xd-node is-brand"><strong>系统服务</strong><small>任务调度、缓存管理、版本管理、升级记录、插件管理</small></div>
          <div class="xd-node is-brand"><strong>系统监控</strong><small>在线用户、服务监控</small></div>
          <div class="xd-node is-brand"><strong>系统日志</strong><small>访问、操作、登录、异常、变更、权限、条件命中、出站调用日志，链路追踪</small></div>
          <div class="xd-node is-brand"><strong>文件服务</strong><small>文件管理、存储配置、导出中心</small></div>
          <div class="xd-node is-muted"><strong>打印服务</strong><small>打印模板</small></div>
          <div class="xd-node is-muted"><strong>报表开发</strong><small>报表设计、报表中心、数据大屏</small></div>
          <div class="xd-node is-muted"><strong>在线开发</strong><small>代码生成</small></div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.sfm-grid,
.sfm-grid-3 {
  grid-template-columns: repeat(4, 1fr);
  align-items: stretch;
}

.sfm-grid-3 {
  grid-template-columns: repeat(3, 1fr);
}
</style>
