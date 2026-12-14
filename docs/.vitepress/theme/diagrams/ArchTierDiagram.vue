<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="能力包按 Tier 分层，只能向下依赖；同层之间经 Contracts 里的接口协作，宿主 Host 负责装配（架构测试 TierDependencyTests 守护）" :min-width="600">
    <div class="xd-layer">
      <div class="xd-layer-label">宿主<small>装配</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>Host</strong><small>配置、表结构升级、普通端点、按开关 UseFeature</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">Tier 3<small>可选模块</small></div>
      <div class="xd-row">
        <div class="xd-node is-muted">Workbench</div>
        <div class="xd-node is-muted">Workflow</div>
        <div class="xd-node is-muted">Forms</div>
        <div class="xd-node is-muted">Printing</div>
        <div class="xd-node is-muted">Reporting</div>
        <div class="xd-node is-muted">CodeGeneration</div>
        <div class="xd-node is-muted">Chat</div>
        <div class="xd-node is-muted">AI</div>
        <div class="xd-node is-muted">Plugins</div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">Tier 2<small>平台能力</small></div>
      <div class="xd-row">
        <div class="xd-node">Settings</div>
        <div class="xd-node">Notification</div>
        <div class="xd-node">Files</div>
        <div class="xd-node">Auditing</div>
        <div class="xd-node">Maintenance</div>
        <div class="xd-node">OpenPlatform</div>
        <div class="xd-node">Realtime</div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">Tier 1<small>身份与权限，自左向右后者可依赖前者</small></div>
      <div class="xd-row">
        <div class="xd-node">Identity</div>
        <div class="xd-node">Tenancy</div>
        <div class="xd-node">Organization</div>
        <div class="xd-node">Access</div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">Tier 0<small>基座，Runtime 依赖 Contracts</small></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>Contracts</strong><small>跨包接口、实体基类、分页与批量结果</small></div>
        <div class="xd-node is-green"><strong>Runtime</strong><small>持久化接线、租户查询、数据范围、缓存失效</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
/* 模块名按内容定宽，一行放不下就折到下一行，不在词中间断开 */
.xd-row {
  flex-wrap: wrap;
}

.xd-row > .xd-node {
  flex: 1 1 auto;
}
</style>
