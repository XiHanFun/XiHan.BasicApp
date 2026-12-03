<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="本应用的租户数据布局：租户只从访问令牌的 tenant 声明解析；平台库放账号、租户、角色等共享数据，租户的业务数据按隔离方式落在平台库或租户自己的库，仓储都按租户严格过滤" :min-width="600">
    <div class="xd-row">
      <div class="xd-node is-brand"><strong>访问令牌</strong><small><code>sub</code> · <code>sid</code> · <code>tenant</code></small><small>平台账号的令牌没有 <code>tenant</code></small></div>
      <div class="xd-arrow is-brand" />
      <div class="xd-node"><strong>租户解析</strong><small>只认令牌声明，不认请求头、查询串与域名</small><small>核对租户目录：存在且启用</small></div>
      <div class="xd-arrow" />
      <div class="xd-node"><strong>仓储过滤</strong><small>租户库实体按 <code>tenant_id</code> 严格相等过滤</small><small>没有租户上下文时一行都查不到</small></div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-row">
      <div class="xd-group">
        <div class="xd-group-title">平台库（绑定 db，启动必需）</div>
        <div class="xd-col">
          <div class="xd-node is-green"><strong>平台库实体</strong><small>用户、会话、租户、套餐、角色、菜单、参数、字典……</small><small>不带租户过滤；两侧各有一份的（角色、参数、字典等）用 <code>OwnerTenantId</code> 分侧，账号用 <code>HomeTenantId</code> 记注册地</small></div>
          <div class="xd-node"><strong>Field 租户的业务数据</strong><small>部门、岗位、文件、消息、聊天、流程……</small><small>与其他 Field 租户同表，按 <code>tenant_id</code> 隔离</small></div>
        </div>
      </div>
      <div class="xd-group">
        <div class="xd-group-title">租户独立库（每个 Database 租户一个）</div>
        <div class="xd-col">
          <div class="xd-node is-purple"><strong>该租户的业务数据</strong><small>与平台库里同一组租户库实体的表</small><small>同样带 <code>tenant_id</code> 并照常过滤</small></div>
          <div class="xd-node is-muted"><strong>连接串</strong><small>加密存在平台库的租户记录里，用时解密</small><small>库类型：postgresql、mysql、sqlserver、sqlite</small></div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.xd-row > .xd-group {
  flex: 1 1 0;
  min-width: 0;
}
</style>
