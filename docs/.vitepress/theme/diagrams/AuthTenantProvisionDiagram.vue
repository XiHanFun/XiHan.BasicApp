<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="平台开通租户的三步（独立库多两步），数据落在哪里，以及一次带租户的调用怎样找到它的数据：账号、目录、套餐与授权在平台库，组织与业务数据按隔离方式落在共库或租户自己的库" :min-width="720">
    <div class="xd-group">
      <div class="xd-group-title">开通（平台侧）</div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>tenants.create</strong><small>写租户与目录（启用），绑定套餐</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-muted"><strong>configure-database</strong><small>独立库才要：隔离方式与加密的连接</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-muted"><strong>initialize-database</strong><small>建库与租户库实体的表，登记结构版本</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-green"><strong>initialize-admin</strong><small>管理员即所有者，建内置角色 <code>admin</code></small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-grid" style="grid-template-columns: 1fr 1fr">
      <div class="xd-group">
        <div class="xd-group-title">平台库（一份）</div>
        <div class="xd-col">
          <div class="xd-node"><strong>租户目录</strong><small><code>tenant_record</code>：启用、到期、分片连接</small></div>
          <div class="xd-node"><strong>租户业务</strong><small>租户、套餐与白名单、成员</small></div>
          <div class="xd-node"><strong>账号与授权</strong><small>角色与角色分配用 <code>OwnerTenantId</code> 分侧，账号用 <code>HomeTenantId</code> 记注册地</small></div>
        </div>
      </div>
      <div class="xd-group">
        <div class="xd-group-title">租户库实体（按隔离方式）</div>
        <div class="xd-col">
          <div class="xd-node is-purple"><strong>共库 <code>Field</code></strong><small>缺省；与平台库同库，按 <code>tenant_id</code> 严格过滤</small></div>
          <div class="xd-node is-purple"><strong>独立库 <code>Database</code></strong><small>每个租户一个库，只建租户库实体的表</small></div>
          <div class="xd-node is-muted"><strong>例如</strong><small>部门、岗位、文件、通知、聊天、工作流</small></div>
        </div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-group">
      <div class="xd-group-title">一次带租户的调用</div>
      <div class="xd-row">
        <div class="xd-node"><strong>令牌的 <code>tenant</code></strong><small>只认令牌声明</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-warn"><strong>目录校验</strong><small>不存在、停用或到期即拒绝</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>分片</strong><small>独立库取解密后的连接</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-warn"><strong>结构版本闸门</strong><small>独立库没升到当前版本即 503</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-green"><strong>仓储与查询</strong><small>没有租户上下文一行都查不到</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
